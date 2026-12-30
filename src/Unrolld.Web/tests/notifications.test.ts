import assert from 'node:assert/strict'
import { test } from 'node:test'
import { markAllSeen } from '../src/notifications.ts'

test('mark all resumes from the first unread batch after a partial failure', async () => {
  const unread = Array.from({ length: 215 }, (_, i) => ({ id: 9007199254740993n + BigInt(i) }))
  const read = async () => ({ items: unread.slice(0, 100), totalCount: unread.length })
  const sizes: number[] = []
  const mark = async (ids: bigint[]) => {
    sizes.push(ids.length)
    if (sizes.length === 2) throw new Error('offline')
    assert.deepEqual(ids, unread.splice(0, ids.length).map(item => item.id))
  }
  await assert.rejects(markAllSeen(read, mark), /offline/)
  assert.equal(unread.length, 115)
  await markAllSeen(read, mark)
  await markAllSeen(read, mark)
  assert.deepEqual(sizes, [100, 100, 100, 15])
  assert.equal(unread.length, 0)
})
