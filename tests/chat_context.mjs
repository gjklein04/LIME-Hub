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
  let enabled = false, denied = false
  const calls = []
  const tools = {
    get(name) {
      if (enabled && name === 'research') return { parameters: { properties: {
        question: { type: 'string' }, depth: { type: 'number' }
      } } }
    },
    async execute(batch) {
      calls.push(batch)
      return { results: [{ result: { isError: denied, value: {
        documents: [{ url: 'https://example.org/test', kind: 'body', content: 'Retrieved evidence' }]
      } } }] }
    }
  }
  const enhanced = []
  const llm = {
    async *stream(options) {
      assert.equal(options.model, 'local-model')
      if (options.purpose === 'lime-enhance') {
        enhanced.push(options.messages[0].content[0].text)
        yield { type:'text-delta', text:'Check keyboard and touch controls.' }
        return
      }
      assert.equal(options.messages[0].content[0].text, 'Public question')
      assert.ok(!JSON.stringify(options).includes('Private project notes'))
      yield { type:'reasoning-delta', text:'ignore this' }
      yield { type:'text-delta', text:'["Aircraft lift equation SI units", "Gear limits for representative aircraft", "AIRCRAFT LIFT EQUATION SI UNITS?", "password 12345", "Common training aircraft types"]' }
      yield { type:'finish', reason:{ kind:'stop' } }
    }
  }
  apply({ tools, llm, on: (event, fn) => { handlers[event] = fn }, logger: console })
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
    return handlers['agent/pre-step']({ agent: { session: { header: { id } } }, modelSelection:{provider:'strata',model:'local-model'}, messages }, async () => ({ kind, messages }))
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

  assert.deepEqual(enhanced, [])
  await stage({ ...message, context:'', enhance:true })
  await turn('one', undefined, 'reject')
  assert.deepEqual(enhanced, [])
  await stage({ ...message, context:'', enhance:true })
  const refined = await turn('one')
  assert.match(refined.messages[1].content[0].text, /keyboard and touch/)
  assert.deepEqual(enhanced, ['Hello 🌍\nworld'])
  await turn('one')
  assert.equal(enhanced.length, 1)

  const request = { ...message, topic: 'Public question', context: 'Private project notes' }
  assert.equal(await stage({probe:true}), 'invalid')
  await stage(request)
  assert.equal((await turn('one')).messages[1].content[0].text, request.context)
  assert.equal(calls.length, 0)
  enabled = true
  assert.equal(await stage({probe:true}), 'ok')
  await stage(request)
  await turn('one', undefined, 'reject')
  assert.equal(calls.length, 0)
  await stage({ ...request, enhance:true })
  const researched = await turn('one')
  assert.equal(calls.length, 3)
  assert.equal(calls[0].agent.session.header.id,'one')
  assert.equal(calls[0].calls[0].name,'research')
  assert.deepEqual(calls.map(batch=>JSON.parse(batch.calls[0].arguments)), [
    { question:'Aircraft lift equation SI units', depth:5 },
    { question:'Gear limits for representative aircraft', depth:5 },
    { question:'Common training aircraft types', depth:5 }
  ])
  assert.match(researched.messages[1].content[0].text,/Retrieved evidence/)
  assert.match(researched.messages[1].content[0].text,/keyboard and touch/)
  assert.match(researched.messages[1].content[0].text,/Private project notes/)
  await turn('one')
  assert.equal(calls.length, 3)
  denied = true
  await stage(request)
  assert.match((await turn('one')).messages[1].content[0].text,/no usable evidence/)
  assert.equal(calls.length, 4)
})
