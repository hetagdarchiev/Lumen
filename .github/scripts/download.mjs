// Download exactly the public files a user gets, including for a pre-release.
// The caller supplies the SHA-256 digest of the local manifest before upload.
import { createHash } from 'node:crypto'
import { writeFile } from 'node:fs/promises'
import { setTimeout as delay } from 'node:timers/promises'
import assert from 'node:assert/strict'
const { VERSION, EXPECTED_HASH, PLATFORM, GITHUB_REPOSITORY } = process.env
assert.match(VERSION, /^\d+\.\d+\.\d+$/)
assert.match(EXPECTED_HASH, /^[a-f0-9]{64}$/i)
assert.match(PLATFORM, /^(Windows-(x64|arm64)\.exe|Linux-(x64|arm64)\.tar\.gz|macOS-(Apple-Silicon|Intel)\.zip)$/)
const url = 'https://github.com/' + GITHUB_REPOSITORY + '/releases/download/v' + VERSION + '/'
const digest = data => createHash('sha256').update(data).digest('hex')

async function fetchFile(name, limit) {
  for (let attempt = 1; attempt <= 3; attempt++) {
    const response = await fetch(url + name, { signal: AbortSignal.timeout(120000) })
    if (!response.ok) {
      if (attempt === 3 || (response.status < 500 && response.status !== 404))
        throw Error(name + ' returned HTTP ' + response.status)
      await delay(5000 * attempt)
      continue
    }
    assert.ok(Number(response.headers.get('content-length')) <= limit)
    const data = Buffer.from(await response.arrayBuffer())
    assert.ok(data.length > 0 && data.length <= limit)
    return data
  }
}

const manifest = await fetchFile('SHA256SUMS.txt', 65536)
assert.equal(digest(manifest), EXPECTED_HASH.toLowerCase(), 'Manifest mismatch')
const filename = 'Lumen-' + VERSION + '-' + PLATFORM
const rows = manifest.toString('utf8').trimEnd().split(/\r?\n/).filter(line => line.slice(64) === '  ' + filename)
assert.equal(rows.length, 1)
const bytes = await fetchFile(filename, 256 * 1024 * 1024)
assert.equal(digest(bytes), rows[0].slice(0, 64))
const ext = PLATFORM.endsWith('.exe') ? '.exe' : PLATFORM.endsWith('.zip') ? '.zip' : '.tar.gz'
await writeFile('Lumen' + ext, bytes, { flag: 'wx' })
console.log('Verified', filename, bytes.length, 'bytes', digest(bytes))
