// Node 22.2+ and the local sharp package. Run after self-contained dotnet publish.
// node package-desktop.mjs [win-x64 linux-x64 linux-arm64 osx-x64 osx-arm64]
// --fixture as the first argument confines all paths to work/packtest.
import {mkdir, open, readFile, readdir, rename, unlink} from 'node:fs/promises'
import {createWriteStream} from 'node:fs'
import {dirname, join, resolve} from 'node:path'
import {fileURLToPath} from 'node:url'
import {randomUUID} from 'node:crypto'
import {pipeline} from 'node:stream/promises'
import {crc32, createGzip, deflateRawSync} from 'node:zlib'
import sharp from 'sharp'

const here = dirname(fileURLToPath(import.meta.url))
const args = process.argv.slice(2)
const fixture = args[0] === '--fixture'
if (fixture) args.shift()
const root = fixture ? join(here, 'packtest') : here
const outputs = fixture ? join(root, 'outputs') : resolve(root, 'packages')
const names = new Map([
  ['win-x64', 'Люмен-Windows-x64.zip'],
  ['linux-x64', 'Люмен-Linux-x64.tar.gz'],
  ['linux-arm64', 'Люмен-Linux-arm64.tar.gz'],
  ['osx-x64', 'Люмен-macOS-Intel.zip'],
  ['osx-arm64', 'Люмен-macOS-Apple.zip']
])
const targets = new Set(args.length ? args : names.keys())
for (const rid of targets) if (!names.has(rid)) throw Error('Unknown RID: ' + rid)
const now = new Date()
const unixTime = Math.floor(now.getTime() / 1000)
const dosDate = ((now.getUTCFullYear()-1980) << 9) | ((now.getUTCMonth()+1) << 5) | now.getUTCDate()
const dosTime = (now.getUTCHours() << 11) | (now.getUTCMinutes() << 5) | (now.getUTCSeconds() >> 1)

const plist = `<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key><string>ru</string>
  <key>CFBundleDisplayName</key><string>Люмен</string>
  <key>CFBundleName</key><string>Люмен</string>
  <key>CFBundleExecutable</key><string>Lumen.Desktop</string>
  <key>CFBundleIconFile</key><string>Lumen.icns</string>
  <key>CFBundleIdentifier</key><string>app.lumen.desktop</string>
  <key>CFBundleInfoDictionaryVersion</key><string>6.0</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>2.1.0</string>
  <key>CFBundleVersion</key><string>7</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSLocalNetworkUsageDescription</key>
  <string>Люмен использует локальную сеть для сопряжения и синхронизации ваших записей с другим устройством.</string>
</dict>
</plist>
`

function chunk(type, payload) {
  const header = Buffer.alloc(8)
  header.write(type, 0, 'ascii')
  header.writeUInt32BE(payload.length + 8, 4)
  return Buffer.concat([header, payload])
}
async function icns() {
  const source = await readFile(join(root, 'Lumen', 'Assets', 'icon.png'))
  const icons = new Map()
  for (const size of [16, 32, 64, 128, 256, 512]) {
    const png = await sharp(source).resize(size,size).ensureAlpha().png({compressionLevel:9}).toBuffer()
    icons.set(size,png)
  }
  const sizes = {icp4:16, icp5:32, icp6:64, ic07:128, ic08:256, ic09:512,
    ic11:32, ic12:64, ic13:256, ic14:512}
  return chunk('icns', Buffer.concat(Object.entries(sizes).map(([key,n])=>chunk(key,icons.get(n)))))
}

async function* list(folder, prefix='') {
  const items = await readdir(folder,{withFileTypes:true})
  for (const entry of items.sort((a,b)=>a.name < b.name ? -1 : a.name > b.name ? 1 : 0)) {
    const rel = prefix + entry.name
    if (/\.pdb$/i.test(rel) || entry.name === '.DS_Store') continue
    const path = join(folder,entry.name)
    if (entry.isDirectory()) yield* list(path, rel + '/')
    else if (entry.isFile()) yield {rel,path}
    else throw Error('Unsupported file type: ' + path)
  }
}

async function buildEntries(rid) {
  const mac = rid.startsWith('osx-')
  const win = rid.startsWith('win-')
  const exe = win ? 'Lumen.Desktop.exe' : 'Lumen.Desktop'
  const prefix = mac ? 'Lumen.app/Contents/MacOS/' : win ? 'Lumen/app/' : 'Lumen/'
  const entries = new Map()
  function add(name, fields, mode=0o644) {
    const parts = name.split('/')
    for (let i=1;i<parts.length;i++) {
      const dir = parts.slice(0,i).join('/') + '/'
      if (!entries.has(dir)) entries.set(dir,{name:dir,dir:true,mode:0o755,data:Buffer.alloc(0)})
    }
    if (entries.has(name)) throw Error('Duplicate archive entry: ' + name)
    entries.set(name,{name,mode,...fields})
  }
  if (win) {
    // All paths are relative to the extracted folder and can contain spaces or Cyrillic.
    add('Lumen/Люмен.cmd',{data:Buffer.from('@echo off\r\nstart "" /D "%~dp0app" "%~dp0app\\Lumen.Desktop.exe"\r\n','ascii')},0o755)
  }
  if (mac) {
    add('Lumen.app/Contents/Info.plist',{data:Buffer.from(plist)})
    add('Lumen.app/Contents/Resources/Lumen.icns',{data:await icns()})
  }
  let found = false
  for await (const {rel,path} of list(join(root,'published',rid))) {
    if (rel === exe) found = true
    const name = !mac && !win && rel === exe ? 'Lumen' : rel
    const executable = rel === exe || /(^|\/)createdump$|\.exe$|\.dylib$|\.so(\.\d+)*$/i.test(rel)
    add(prefix + name,{path},executable ? 0o755 : 0o644)
  }
  if (!found) throw Error(rid + ': missing executable ' + exe)
  return Array.from(entries.values())
}

const content = entry => entry.data ?? readFile(entry.path)

// ZIP32, one file in memory at a time. Store Unix file-type and mode in external attributes.
async function zip(path, entries) {
  if (entries.length >= 0xffff) throw Error('Too many files for ZIP32')
  const out = await open(path, 'wx')
  const central = []
  let offset = 0
  try {
    for (const entry of entries) {
      const name = Buffer.from(entry.name)
      const raw = await content(entry)
      const compressed = raw.length ? deflateRawSync(raw,{level:6}) : raw
      const deflate = compressed.length < raw.length
      const packed = deflate ? compressed : raw
      if (name.length > 65535 || raw.length >= 0xffffffff || offset + packed.length + 30 + name.length >= 0xffffffff)
        throw Error('Entry exceeds ZIP32 limits: ' + entry.name)
      const header = Buffer.alloc(30)
      header.writeUInt32LE(0x04034b50,0)
      header.writeUInt16LE(20,4)
      header.writeUInt16LE(0x800,6)
      header.writeUInt16LE(deflate ? 8 : 0,8)
      header.writeUInt16LE(dosTime,10)
      header.writeUInt16LE(dosDate,12)
      header.writeUInt32LE(crc32(raw),14)
      header.writeUInt32LE(packed.length,18)
      header.writeUInt32LE(raw.length,22)
      header.writeUInt16LE(name.length,26)
      await out.writeFile(Buffer.concat([header,name]))
      if (packed.length) await out.writeFile(packed)
      const item = Buffer.alloc(46)
      item.writeUInt32LE(0x02014b50,0)
      item.writeUInt16LE((3<<8)|20,4)
      header.copy(item,6,4,30)
      const mode = (entry.dir ? 0o040000 : 0o100000) | entry.mode
      item.writeUInt32LE(mode * 65536 + (entry.dir ? 0x10 : 0),38)
      item.writeUInt32LE(offset,42)
      central.push(item,name)
      offset += header.length + name.length + packed.length
    }
    const index = Buffer.concat(central)
    const end = Buffer.alloc(22)
    end.writeUInt32LE(0x06054b50,0)
    end.writeUInt16LE(entries.length,8)
    end.writeUInt16LE(entries.length,10)
    end.writeUInt32LE(index.length,12)
    end.writeUInt32LE(offset,16)
    await out.writeFile(index)
    await out.writeFile(end)
  } finally { await out.close() }
}

function tarHeader(entry, length) {
  const h = Buffer.alloc(512)
  let name = entry.name
  if (Buffer.byteLength(name) > 100) {
    const split = [...name.matchAll(/\//g)].map(m=>m.index).find(i=>i>0 && i<name.length-1 &&
      Buffer.byteLength(name.slice(0,i)) <= 155 && Buffer.byteLength(name.slice(i+1)) <= 100)
    if (!split) throw Error('Filename exceeds ustar limits: ' + name)
    h.write(name.slice(0,split),345)
    name = name.slice(split+1)
  }
  const octal = (offset,width,n) => h.write(n.toString(8).padStart(width-1,'0')+'\0',offset,width,'ascii')
  h.write(name,0)
  octal(100,8,entry.mode)
  octal(108,8,0)
  octal(116,8,0)
  octal(124,12,length)
  octal(136,12,unixTime)
  h.fill(32,148,156)
  h[156] = entry.dir ? 53 : 48
  h.write('ustar\0'+'00',257,'ascii')
  h.write('root',265)
  h.write('root',297)
  octal(148,7,h.reduce((a,b)=>a+b,0))
  return h
}

async function* tar(entries) {
  for (const entry of entries) {
    const data = await content(entry)
    yield tarHeader(entry,data.length)
    if (data.length) yield data
    const padding = (512-data.length%512)%512
    if (padding) yield Buffer.alloc(padding)
  }
  yield Buffer.alloc(1024)
}

await mkdir(outputs,{recursive:true})
for (const rid of targets) {
  const name = names.get(rid)
  const target = join(outputs,name)
  const temp = join(outputs,'.' + name + '.' + randomUUID() + '.tmp')
  const entries = await buildEntries(rid)
  try {
    if (name.endsWith('.zip')) await zip(temp,entries)
    else await pipeline(tar(entries),createGzip({level:6}),createWriteStream(temp,{flags:'wx'}))
    await rename(temp,target)
    console.log(rid, '→', target, '(' + entries.length + ' entries)')
  } catch (error) {
    await unlink(temp).catch(()=>{})
    throw error
  }
}
