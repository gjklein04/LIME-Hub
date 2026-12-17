import test from 'node:test'
import assert from 'node:assert/strict'
import { connect } from 'node:net'
import { once } from 'node:events'
import { randomUUID } from 'node:crypto'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { apply } from '../LocalAIStarterPack/Assets/LimeContext.mjs'

test('only an approved, matching DSH turn receives pending context, once', async t => {
  const pipe = 'lime-chat-' + randomUUID().replaceAll('-', '')
  process.env.LIME_CONTEXT_PIPE = pipe
  const handlers = {}
  apply({ on: (event, fn) => { handlers[event] = fn }, logger: console })
  t.after(() => { handlers.dispose(); delete process.env.LIME_CONTEXT_PIPE })
  const ticket = randomUUID()
  const message = { ticket, session: 'one', text: 'Hello 🌍\r\nworld', context: 'Selected guide' }
  async function stage(data = message) {
    const socket = connect(process.platform === 'win32' ? '\\\\.\\pipe\\' + pipe : join(tmpdir(), pipe + '.sock'))
    await once(socket, 'connect')
    socket.write(JSON.stringify(data) + '\n')
    const [reply] = await once(socket, 'data')
    socket.end()
    return reply.toString().trim()
  }
  function turn(id, text = 'Hello 🌍\nworld', kind = 'enter') {
    const messages = [{ source: { kind: 'user' }, content: [{ type: 'text', text }] }]
    return handlers['agent/pre-step']({ agent: { session: { header: { id } } }, messages }, async () => ({ kind, messages }))
  }
  assert.equal(await stage({ ...message, session: '' }), 'invalid')
  assert.equal(await stage(), 'ok')
  assert.equal((await turn('two')).messages.length, 1)
  const result = await turn('one')
  assert.equal(result.messages.length, 2)
  assert.equal(result.messages[1].role, 'user')
  assert.equal(result.messages[1].source.kind, 'LIME context')
  assert.equal(result.messages[1].content[0].text, message.context)
  assert.equal((await turn('one')).messages.length, 1)
  await stage()
  assert.equal((await turn('one', 'edited')).messages.length, 1)
  assert.equal((await turn('one')).messages.length, 1)
  await stage()
  assert.equal((await turn('one', undefined, 'reject')).messages.length, 1)
  assert.equal((await turn('one')).messages.length, 1)
  await stage()
  await stage({ ticket, cancel: true })
  assert.equal((await turn('one')).messages.length, 1)
})
