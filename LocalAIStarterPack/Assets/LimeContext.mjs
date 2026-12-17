// Loaded only by the embedded DSH profile. Match one pending submission in
// memory. Ordinary DSH turns never wait on LIME or read project references.
import { createServer } from 'node:net'
import { randomUUID } from 'node:crypto'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

export const name = 'lime-message-context'
const normalize = text => text.replaceAll('\u200b', '').replace(/\r\n?/g, '\n').trim()

export function apply(ctx) {
  const pipe = process.env.LIME_CONTEXT_PIPE
  if (!/^lime-chat-[a-f0-9]{32}$/.test(pipe)) return
  const endpoint = process.platform === 'win32' ? '\\\\.\\pipe\\' + pipe : join(tmpdir(), pipe + '.sock')
  let pending, timer
  function clear() {
    clearTimeout(timer)
    pending = undefined
  }
  function stage(request) {
    const { ticket, session, text, context, cancel } = request
    if (typeof ticket !== 'string' || !ticket) return false
    if (cancel) {
      if (pending?.ticket === ticket) clear()
      return true
    }
    if (![session, text, context].every(value => typeof value === 'string' && value.trim())) return false
    clear()
    pending = { ticket, session, text: normalize(text), context }
    timer = setTimeout(clear, 15000)
    return true
  }
  const server = createServer(socket => {
    let buffer = ''
    socket.setTimeout(2500, () => socket.destroy())
    socket.on('error', () => socket.destroy())
    socket.setEncoding('utf8')
    socket.on('data', chunk => {
      buffer += chunk
      if (buffer.length > 512000) return socket.destroy()
      if (!buffer.includes('\n')) return
      socket.removeAllListeners('data')
      try { socket.end(stage(JSON.parse(buffer)) ? 'ok\n' : 'invalid\n') }
      catch { socket.destroy() }
    })
  })
  server.on('error', err => ctx.logger.warn('LIME context unavailable: ' + err.code))
  server.listen(endpoint)
  ctx.on('dispose', () => { clear(); server.close() })
  ctx.on('agent/pre-step', async ({ agent, messages }, next) => {
    const entry = pending
    const user = messages.findLast(message => message.source?.kind === 'user')
    if (!entry || !user || agent.session.header.id !== entry.session) return next()
    clear()
    const text = user.content.filter(block => block.type === 'text').map(block => block.text).join('')
    const result = await next()
    if (normalize(text) !== entry.text || result.kind !== 'enter') return result
    return { ...result, messages: [...result.messages, {
      id: randomUUID(), role: 'user', source: { kind: 'LIME context' },
      content: [{ type: 'text', text: entry.context }],
    }] }
  })
}
