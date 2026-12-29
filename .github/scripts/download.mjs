// A maintainer supplies only a repository release ID and the *local* manifest digest.
// Check both digests before running any code. The app step never receives GH_TOKEN.
import { createHash } from 'node:crypto'
import { writeFile } from 'node:fs/promises'
import assert from 'node:assert/strict'
const { RELEASE_ID, EXPECTED_HASH, PLATFORM, GITHUB_REPOSITORY, GH_TOKEN } = process.env
assert.match(RELEASE_ID, /^[1-9][0-9]{0,16}$/)
assert.match(EXPECTED_HASH, /^[a-f0-9]{64}$/i)
const endpoint = 'https://api.github.com/repos/' + GITHUB_REPOSITORY + '/releases/'
const digest = data => createHash('sha256').update(data).digest('hex')

async function fetchFile(path, limit) {
  const headers = { Authorization: 'Bearer ' + GH_TOKEN,
    Accept: path.startsWith('assets/') ? 'application/octet-stream' : 'application/vnd.github+json' }
  const response = await fetch(endpoint + path, { headers, signal: AbortSignal.timeout(120000) })
  if (!response.ok) throw Error('GitHub ' + (path.startsWith('assets/') ? 'asset' : 'release') + ' fetch returned HTTP ' + response.status)
  assert.ok(Number(response.headers.get('content-length')) <= limit)
  const data = Buffer.from(await response.arrayBuffer())
  assert.ok(data.length > 0 && data.length <= limit)
  return data
}

// GitHub only lists draft releases for accounts with push access. A maintainer can
// supply numeric IDs instead. This job only requests read access to release assets.
const ids = Object.create(null)
if (process.env.ASSETS) {
  Object.assign(ids, JSON.parse(process.env.ASSETS))
} else {
  const release = JSON.parse((await fetchFile(RELEASE_ID, 2 ** 20)).toString())
  assert.equal(String(release.id), RELEASE_ID)
  for (const entry of release.assets) if (entry.state === 'uploaded') ids[entry.name] = entry.id
}
async function asset(name, limit) {
  assert.ok(Number.isSafeInteger(ids[name]) && ids[name] > 0)
  return fetchFile('assets/' + ids[name], limit)
}

const manifest = await asset('SHA256SUMS.txt', 65536)
assert.equal(digest(manifest), EXPECTED_HASH.toLowerCase(), 'Manifest mismatch')
const filename = Object.keys(ids).find(name => /^Lumen-\d+\.\d+\.\d+-/.test(name) && name.endsWith('-' + PLATFORM))
assert.ok(filename)
const rows = manifest.toString('utf8').trimEnd().split(/\r?\n/).filter(line => line.slice(64) === '  ' + filename)
assert.equal(rows.length, 1)
const bytes = await asset(filename, 256 * 1024 * 1024)
assert.equal(digest(bytes), rows[0].slice(0, 64))
const ext = PLATFORM.endsWith('.exe') ? '.exe' : PLATFORM.endsWith('.zip') ? '.zip' : '.tar.gz'
await writeFile('Lumen' + ext, bytes, { flag: 'wx' })
console.log('Verified', filename, bytes.length, 'bytes', digest(bytes))
