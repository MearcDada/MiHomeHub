// SPDX-License-Identifier: GPL-3.0-only
// 仅做画面传输、键鼠和输入法适配。页面、状态及所有操作均由同一个 Avalonia 窗口处理。
'use strict'
const form = document.querySelector('#access')
const secret = document.querySelector('#key')
const statusText = document.querySelector('#status')
const screenView = document.querySelector('#screen')
const ime = document.querySelector('#ime')
const context = screenView.getContext('2d', {alpha:false})
let auth = '', version = 0, activeUntil = 0, queue = Promise.resolve(), stream = 0

function disconnect(message) {
  auth = ''
  ime.value = ''
  held = null
  version = 0
  stream++
  screenView.hidden = true
  screenView.width = 1
  form.hidden = false
  form.querySelector('button').disabled = false
  statusText.textContent = message
  secret.focus()
}

async function poll(id) {
  if (stream !== id) return
  if (!document.hidden) {
    try {
      const r = await fetch('/api/frame?after=' + version, {headers:{Authorization:auth}, cache:'no-store'})
      if (stream !== id) return
      if (r.status === 401) return disconnect('访问密钥不正确')
      if (!r.ok) throw Error()
      if (r.status === 200) {
        const pixels = await createImageBitmap(await r.blob())
        if (stream !== id) { pixels.close(); return }
        if (screenView.width !== pixels.width || screenView.height !== pixels.height) {
          screenView.width = pixels.width
          screenView.height = pixels.height
        }
        context.drawImage(pixels, 0, 0)
        pixels.close()
        version = Number(r.headers.get('X-Frame'))
        if (screenView.hidden) {
          form.hidden = true
          screenView.hidden = false
          screenView.focus()
        }
      }
    } catch {
      if (stream === id) disconnect('连接已中断，请检查 NAS 后重试')
      return
    }
  }
  setTimeout(() => poll(id), document.hidden ? 500 : performance.now() < activeUntil ? 48 : 350)
}

form.onsubmit = e => {
  e.preventDefault()
  auth = 'Bearer ' + secret.value.trim()
  secret.value = ''
  statusText.textContent = '正在连接…'
  form.querySelector('button').disabled = true
  poll(++stream)
}

function send(kind, fields = {}) {
  const id = stream
  activeUntil = performance.now() + 1100
  queue = queue.then(async () => {
    if (!auth || id !== stream) return
    const r = await fetch('/api/input', {method:'POST',
      headers:{Authorization:auth, 'Content-Type':'application/json'},
      body:JSON.stringify({kind, ...fields})})
    if (!r.ok) throw Error()
    const result = await r.json()
    if ((kind === 'up' || kind === 'key') && id === stream) {
      if (result.typing) ime.focus({preventScroll:true})
      else screenView.focus({preventScroll:true})
    }
  }).catch(() => { if (stream === id) disconnect('操作未确认，请重新连接') })
}

function point(e) {
  const box = screenView.getBoundingClientRect()
  return {x:(e.clientX-box.left)*screenView.width/box.width,
    y:(e.clientY-box.top)*screenView.height/box.height,
    right:e.button===2, ctrl:e.ctrlKey || e.metaKey, shift:e.shiftKey, alt:e.altKey}
}

let held, lastMove = 0
const longPress = 550
screenView.oncontextmenu = e => e.preventDefault()
screenView.onpointerdown = e => {
  if (!e.isPrimary || held) {
    if (held?.touch && !held.dragging) held = null
    return
  }
  screenView.setPointerCapture(e.pointerId)
  const at = point(e)
  held = {at, touch:e.pointerType==='touch', time:performance.now(), id:e.pointerId,
    x:e.clientX, y:e.clientY, scrolling:false, dragging:false}
  lastMove = 0
  if (!held.touch) send('down', at)
}
screenView.onpointermove = e => {
  if (!e.isPrimary || (e.pointerType === 'touch' && !held) || performance.now() - lastMove < 32) return
  lastMove = performance.now()
  const at = point(e)
  if (!held?.touch) { send('move', at); return }
  if (!held.scrolling && !held.dragging) {
    const dx = Math.abs(e.clientX - held.x), dy = Math.abs(e.clientY - held.y)
    if (Math.max(dx,dy) < 6) return
    const holdMilliseconds = Math.floor(performance.now() - held.time)
    held.scrolling = dy > dx && holdMilliseconds < longPress
    if (!held.scrolling) {
      held.dragging = true
      send('down', {...held.at,holdMilliseconds})
    }
  }
  if (held.scrolling) {
    send('wheel', {...at,delta:(at.y - held.at.y)/55})
    held.at = at
  } else send('move', at)
}
screenView.onpointerup = screenView.onpointercancel = e => {
  if (!held || held.id !== e.pointerId) return
  const at = point(e)
  if (e.type === 'pointercancel') {
    if (!held.touch || held.dragging) send('up',{x:-1,y:-1})
  } else if (!held.scrolling) {
    if (held.touch && !held.dragging) send('down', {...held.at,right:performance.now()-held.time >= longPress})
    if (held.dragging || (!held.touch && (at.x !== held.at.x || at.y !== held.at.y))) send('move', at)
    send('up', at)
  }
  held = null
}
screenView.onwheel = e => {
  if (e.ctrlKey || e.metaKey) return
  e.preventDefault()
  send('wheel',{...point(e),delta:-e.deltaY/(e.deltaMode === 0 ? 95 : 3)})
}
const keys = {Backspace:'Back',Enter:'Return',ArrowLeft:'Left',ArrowRight:'Right',ArrowUp:'Up',
  ArrowDown:'Down',Escape:'Escape',Tab:'Tab',Delete:'Delete',Home:'Home',End:'End',
  PageUp:'PageUp',PageDown:'PageDown',' ':'Space'}
document.addEventListener('keydown', e => {
  if (screenView.hidden || e.isComposing || e.keyCode === 229) return
  const ctrl = e.ctrlKey || e.metaKey
  if (ctrl && !e.altKey && /^(v|r|\+|-|0)$/i.test(e.key)) return
  if (e.target === ime && !ctrl && !e.altKey && e.key.length === 1) return
  const value = keys[e.key] || (/^[a-z]$/i.test(e.key) ? e.key.toUpperCase() :
    /^\d$/.test(e.key) ? 'D'+e.key : /^F([1-9]|1\d|2[0-4])$/.test(e.key) ? e.key : '')
  if (value) send('key',{value,ctrl,shift:e.shiftKey,alt:e.altKey,repeat:e.repeat})
  else if (!ctrl && e.key.length === 1) send('text',{value:e.key})
  else return
  e.preventDefault()
})
ime.oninput = e => {
  if (e.isComposing) return
  if (ime.value) send('text',{value:ime.value})
  ime.value = ''
}
ime.onbeforeinput = e => {
  if (e.isComposing) return
  if (e.inputType === 'deleteContentBackward' || e.inputType === 'insertLineBreak') {
    e.preventDefault()
    send('key',{value:e.inputType === 'deleteContentBackward' ? 'Back' : 'Return'})
  }
}
document.addEventListener('paste', e => {
  if (screenView.hidden) return
  e.preventDefault()
  const value = e.clipboardData.getData('text/plain')
  if (value.length <= 4096) send('text',{value})
})
window.addEventListener('pagehide', () => disconnect(''))
