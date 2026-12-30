import { wireId } from './api/client.ts'
import type { Id } from './api/client.ts'

type UnreadBatch = { items: { id: Id }[]; totalCount: number }

export async function markAllSeen(read: () => Promise<UnreadBatch>, mark: (ids: bigint[]) => Promise<void>) {
  let remaining = Infinity
  while (remaining > 0) {
    const page = await read()
    remaining = Math.min(remaining, page.totalCount)
    const ids = page.items.slice(0, remaining).map(item => wireId(item.id))
    if (!ids.length) break
    await mark(ids)
    remaining -= ids.length
  }
}
