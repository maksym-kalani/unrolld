import type { Id } from './api/client.ts'
import type { Recap, RecapMonth, RecapMonthlySessions, RecapRank } from './api/model.ts'

export const recapYear = (value: unknown) => (typeof value === 'number' || typeof value === 'string') && /^[1-9]\d{0,3}$/.test(String(value)) ? Number(value) : undefined
export const recapUrl = (year: number) => `/recaps/${year}`

export function recapPeriod(issue: Pick<Recap, 'periodStartDate' | 'periodEndDateExclusive'>, language: string) {
  const format = new Intl.DateTimeFormat(language, { dateStyle: 'long', timeZone: 'UTC' })
  return format.formatRange(new Date(issue.periodStartDate), new Date(Date.parse(issue.periodEndDateExclusive) - 86400000))
}

type Card = { art: number; page: number; pages: number }
type Slide =
  | { kind: 'count'; value: Id }
  | { kind: 'rank'; rows: RecapRank[]; leader: boolean; max: number }
  | { kind: 'monthly'; rows: RecapMonthlySessions[] }
  | { kind: 'peak'; rows: RecapMonth[]; value: Id }
export type RecapCard = Card & Slide

function parts<T>(items: T[], limit: number) {
  const pages = Math.max(1, Math.ceil(items.length / limit))
  return Array.from({ length: pages }, (_, page) => ({ page: page + 1, pages, rows: items.slice(page * limit, (page + 1) * limit) }))
}

export function recapCards({ metrics: { playActivity: play, sessionRoles: roles, sharedPlay: shared, calendarActivity: calendar, catalogInterests: catalog, reviews } }: Recap): RecapCard[] {
  const count = (art: number, value: Id): RecapCard => ({ art, kind: 'count', value, page: 1, pages: 1 })
  const rank = (art: number, items: RecapRank[], limit = 3): RecapCard[] => parts(items, limit).map(part => ({
    ...part, art, kind: 'rank', leader: art !== 6 && part.page === 1 && items[0]?.position === 1 && items[1]?.position !== 1,
    max: Math.max(1, Number(items[0]?.count ?? 0)),
  }))
  const peak = calendar.mostActiveMonths[0]
  const peakCount = peak ? calendar.monthlySessions.find(row => row.year === peak.year && row.month === peak.month)?.sessionCount ?? 0 : 0
  return [
    count(1, play.sessionCount), count(2, play.gameCount), ...rank(3, play.topGames),
    count(4, play.campaignCount), ...rank(5, play.topCampaigns), ...rank(6, play.topTags, 5),
    count(7, roles.playerSessionCount), count(8, roles.masterSessionCount), ...rank(9, roles.topMasters),
    count(10, shared.coPlayerCount), ...rank(11, shared.topCoPlayers),
    { art: 12, kind: 'monthly', rows: calendar.monthlySessions, page: 1, pages: 1 },
    ...parts(calendar.mostActiveMonths, 8).map((part): RecapCard => ({ ...part, art: 13, kind: 'peak', value: peakCount })),
    count(14, calendar.activeMonthCount), count(15, calendar.averageSessionsPerWeek), count(16, calendar.longestWeekStreak),
    count(17, catalog.favoriteAdditionCount), count(18, catalog.wishlistAdditionCount), count(19, reviews.reviewCount),
  ]
}
