import assert from 'node:assert/strict'
import { test } from 'node:test'
import { createWriteGate } from '../src/api/writeGate.ts'

test('an uncertain write remains locked until a successful reconciliation', async () => {
  const gate = createWriteGate()
  const action = 'POST /api/campaigns'
  gate.hold(action)
  assert.equal(gate.blocked(action), true)
  assert.equal(gate.blocked('POST /api/bans'), false)
  assert.equal(await gate.reconcile(action, async () => false), false)
  assert.equal(gate.blocked(action), true)
  assert.equal(await gate.reconcile(action, async () => true), true)
  assert.equal(gate.blocked(action), false)
})

test('a write stays pending across dialog instances until its owner finishes', () => {
  const gate = createWriteGate()
  const action = 'POST /api/campaigns'
  const finish = gate.begin(action)
  assert.ok(finish)
  assert.equal(gate.begin(action), undefined)
  finish()
  assert.ok(gate.begin(action))
})
