export function createWriteGate() {
  const locks = new Map<string, object>()
  const active = new Map<string, object>()
  return {
    begin(key: string) {
      if (active.has(key) || locks.has(key)) return undefined
      const owner = {}
      active.set(key, owner)
      return () => { if (active.get(key) === owner) active.delete(key) }
    },
    pending: (key: string) => active.has(key),
    hold: (key: string) => { locks.set(key, {}) },
    blocked: (key: string) => locks.has(key),
    clear: () => { locks.clear(); active.clear() },
    async reconcile(key: string, refresh: () => boolean | Promise<boolean>) {
      const lock = locks.get(key)
      if (!await refresh()) return false
      if (locks.get(key) !== lock) return false
      locks.delete(key)
      return true
    },
  }
}
