import assert from 'node:assert/strict'
import { test } from 'node:test'
import type { Recap } from '../src/api/model.ts'
import { recapCards, recapPeriod, recapYear } from '../src/recaps.ts'

const issue: Recap = {
  id: 42, year: 2029, periodStartDate: '2028-12-01', periodEndDateExclusive: '2029-12-07', generatedAt: '2029-12-07T10:00:00Z',
  metrics: {
    playActivity: { sessionCount: 8, gameCount: 4, campaignCount: 4, topGames: [1, 2, 3, 4].map(gameId => ({ gameId, position: 1, count: 2 })), topCampaigns: [], topTags: [] },
    sessionRoles: { masterSessionCount: 0, playerSessionCount: 8, topMasters: [] },
    sharedPlay: { coPlayerCount: 0, topCoPlayers: [] },
    calendarActivity: { monthlySessions: [{ year: 2028, month: 12, sessionCount: 4 }, { year: 2029, month: 12, sessionCount: 4 }], mostActiveMonths: [{ year: 2028, month: 12 }, { year: 2029, month: 12 }], activeMonthCount: 2, averageSessionsPerWeek: 0.15, longestWeekStreak: 1 },
    catalogInterests: { favoriteAdditionCount: 0, wishlistAdditionCount: 0 }, reviews: { reviewCount: 0 },
  },
}

test('keeps all metrics, rank ties, zero counts and both Decembers', () => {
  const cards = recapCards(issue)
  assert.deepEqual([...new Set(cards.map(card => card.art))], Array.from({ length: 19 }, (_, i) => i + 1))
  const games = cards.filter(card => card.kind === 'rank' && card.art === 3)
  assert.deepEqual(games.flatMap(card => card.rows.map(row => row.gameId)), [1, 2, 3, 4])
  assert.deepEqual(games.map(card => [card.page, card.pages, card.leader]), [[1, 2, false], [2, 2, false]])
  const peak = cards.find(card => card.kind === 'peak')
  assert.deepEqual(peak?.rows, issue.metrics.calendarActivity.mostActiveMonths)
  assert.equal(peak?.value, 4)
  assert.deepEqual(cards.at(-1), { art: 19, kind: 'count', value: 0, page: 1, pages: 1 })
})

test('displays the last included date and accepts only calendar years', () => {
  assert.match(recapPeriod(issue, 'en'), /December 6, 2029/)
  assert.equal(recapYear('2029'), 2029)
  for (const invalid of ['', '0', 10000, '2029/1', '20.29', ['2029']]) assert.equal(recapYear(invalid), undefined)
})
