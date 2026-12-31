<script setup lang="ts">
import { computed } from 'vue'
import { apiPath } from '../api/client.ts'
import type { Id } from '../api/client.ts'
import type { Campaign, GameDetail, RecapMonth, RecapRank, User } from '../api/model.ts'
import { locale, t } from '../i18n/index.ts'
import type { RecapCard } from '../recaps.ts'
import { dataUrl } from '../recapImage.ts'
import { client } from '../session.ts'
import { encodeId, useLoad } from '../state.ts'
import type { Page } from '../state.ts'

const props = defineProps<{ card: RecapCard; title: string; year: number }>()
const base = '/recap-art'
const cream = '#FFF1CB'
const gold = '#FFBE55'
const tones: Record<number, string> = { 2: '#13413A', 4: '#501E32', 5: '#392239', 6: '#342032', 12: '#133E40', 15: '#11384D', 16: '#17304C', 17: '#501E32' }
const ink = computed(() => tones[props.card.art] ?? cream)
const accent = computed(() => tones[props.card.art] ? '#873428' : gold)
const positions: Record<number, [number, number, number, string?]> = {
  1: [224, 246, 288], 2: [190, 205, 254], 4: [199, 222, 263], 7: [608, 162, 670, '#92D6BB'],
  8: [608, 162, 670, '#C0ADFA'], 10: [204, 216, 273, gold], 14: [151, 159, 203], 15: [230, 161, 296],
  16: [209, 155, 264], 17: [553, 175, 612, '#8C2036'], 18: [163, 170, 223, gold], 19: [187, 199, 251],
}
const position = computed(() => positions[props.card.art] ?? positions[1]!)
const number = computed(() => new Intl.NumberFormat(locale.value, { maximumFractionDigits: 2 }))
const amount = (value: Id) => number.value.format(value)
const unit = (value: Id, tags = false) => `${amount(value)} ${t(tags ? 'recapGameUnit' : 'recapSessionUnit')}`
const month = (row: RecapMonth, short = false) => new Intl.DateTimeFormat(locale.value, { month: short ? 'short' : 'long', year: short ? undefined : 'numeric', timeZone: 'UTC' }).format(new Date(`${String(row.year).padStart(4, '0')}-${String(row.month).padStart(2, '0')}-01`))
const season = ({ month: m }: RecapMonth) => m === 12 ? 1 : Math.floor(m / 3) * 3 + 1
const article = (row: RecapRank, index: number) => row.tag ?? resources.value?.[index]?.name ?? t('recapRankUnavailable')
const width = (value: string, size: number, available: number) => Math.min(size, Math.floor(available / Math.max(1, Array.from(value).length * .57)))

async function resource(row: RecapRank, signal: AbortSignal) {
  let name: string | undefined
  let file: Id | null | undefined
  try {
    if (row.gameId != null) {
      const game = await client.request<GameDetail>(`/api/games/${encodeId(row.gameId)}`, { signal })
      name = game.name; file = game.logoId
    } else if (row.campaignId != null) {
      const result = await client.request<Page<Campaign>>(apiPath('/api/campaigns', { id: row.campaignId }), { signal })
      const campaign = result.items[0]
      name = campaign?.name; file = campaign?.pictureId
    } else if (row.userId != null) {
      const user = await client.request<User>(`/api/users/${encodeId(row.userId)}`, { signal })
      name = user.userName; file = user.profilePictureId
    }
    if (file != null) {
      const blob = await client.request<Blob>(`/api/files/${encodeId(file)}`, { signal, binary: true, cache: 'default' })
      if (['image/png', 'image/jpeg', 'image/webp'].includes(blob.type)) return { name, image: await dataUrl(blob) }
    }
  } catch { }
  return { name, image: undefined }
}

const { value: resources } = useLoad(signal => props.card.kind === 'rank' && props.card.art !== 6
  ? Promise.all(props.card.rows.map(row => resource(row, signal))) : Promise.resolve([]),
() => `${props.year}:${props.card.art}:${props.card.page}`)
const info = computed(() => {
  const card = props.card
  if (card.kind === 'count') return amount(card.value)
  if (!card.rows.length) return t(card.kind === 'rank' ? 'recapNoEntries' : 'recapNoSessions')
  if (card.kind === 'rank') return card.rows.map((row, index) => `${row.position}. ${article(row, index)}: ${unit(row.count, card.art === 6)}`).join('; ')
  if (card.kind === 'monthly') return card.rows.map(row => `${month(row)}: ${amount(row.sessionCount)}`).join('; ')
  return `${card.rows.map(row => month(row)).join(', ')}: ${unit(card.value)}`
})
const monthMax = computed(() => props.card.kind === 'monthly' ? props.card.rows.reduce((max, row) => Math.max(max, Number(row.sessionCount)), 1) : 1)
const rankY = (index: number) => props.card.kind === 'rank' && props.card.leader ? (index === 0 ? 430 : 552 + (index - 1) * 110) : 238 + index * 170
</script>

<template>
  <svg xmlns="http://www.w3.org/2000/svg" class="recap-artwork" viewBox="0 0 480 800" role="img" :aria-label="`${title}: ${info}`">
    <image :href="`${base}/${card.art}.svg`" width="480" height="800" />
    <g :fill="ink" font-family="Reading, sans-serif" text-anchor="middle" font-weight="700">
      <template v-if="card.kind === 'count'">
        <text x="240" :y="position[0]" :font-size="width(amount(card.value), position[1], 395)" :fill="position[3] ?? ink" font-weight="900">{{ amount(card.value) }}</text>
        <text x="240" :y="position[2]" :font-size="width(title, 46, 418)" font-family="Editorial, serif" font-weight="400">{{ title }}</text>
      </template>
      <template v-else>
        <text x="240" y="93" :font-size="width(title, 49, 415)" font-family="Editorial, serif" font-weight="400">{{ title }}</text>
        <text v-if="!card.rows.length" x="240" y="445" font-size="36" font-family="Editorial, serif" font-weight="400">{{ info }}</text>
        <template v-else-if="card.kind === 'rank'">
          <g v-for="(row, i) in card.rows" :key="i">
            <template v-if="card.art === 6">
              <text x="48" :y="254 + i * 96" font-size="31" :fill="accent">{{ row.position }}</text>
              <text x="88" :y="254 + i * 96" :font-size="width(article(row, i), 33, 235)" text-anchor="start" font-family="Editorial, serif">{{ article(row, i) }}</text>
              <text x="445" :y="254 + i * 96" :font-size="width(unit(row.count, true), 22, 102)" text-anchor="end">{{ unit(row.count, true) }}</text>
              <rect x="88" :y="272 + i * 96" :width="Math.max(8, 355 * Number(row.count) / card.max)" height="12" rx="2" :fill="accent" />
            </template>
            <template v-else-if="card.leader && i === 0">
              <circle cx="240" cy="245" r="112" fill="none" :stroke="accent" stroke-width="2" />
              <image v-if="resources?.[i]?.image" :href="resources[i].image" x="132" y="139" width="216" height="212" />
              <path v-else d="M240 185 289 245 240 305 191 245Z" :fill="accent" opacity=".7" />
              <circle cx="240" cy="353" r="22" :fill="accent" />
              <text x="240" y="362" font-size="25" fill="#111A33">{{ row.position }}</text>
              <text x="240" y="416" :font-size="width(article(row, i), 45, 420)" font-family="Editorial, serif">{{ article(row, i) }}</text>
              <text x="240" y="452" font-size="26" :fill="accent">{{ unit(row.count) }}</text>
            </template>
            <template v-else>
              <path :d="`M30 ${rankY(i) - 57}H450`" :stroke="accent" opacity=".6" />
              <text x="52" :y="rankY(i) + 11" font-size="30" :fill="accent">{{ row.position }}</text>
              <image v-if="resources?.[i]?.image" :href="resources[i].image" x="81" :y="rankY(i) - 43" width="108" height="87" />
              <path v-else :d="`M135 ${rankY(i) - 25}l25 25-25 25-25-25Z`" :fill="accent" opacity=".7" />
              <text x="206" :y="rankY(i) - 4" :font-size="width(article(row, i), 33, 238)" text-anchor="start">{{ article(row, i) }}</text>
              <text x="206" :y="rankY(i) + 30" font-size="23" text-anchor="start" :fill="accent">{{ unit(row.count) }}</text>
            </template>
          </g>
        </template>
        <template v-else-if="card.kind === 'monthly'">
          <g v-for="(row, i) in card.rows" :key="`${row.year}-${row.month}`" :transform="`translate(0 ${213 + i * Math.min(41, 518 / card.rows.length)})`" :fill="Number(row.sessionCount) === monthMax ? '#9C3528' : ink">
            <text x="29" y="8" :font-size="width(month(row, true), 23, 57)" text-anchor="start">{{ month(row, true) }}</text>
            <text x="108" y="8" font-size="17">{{ row.year }}</text>
            <rect x="139" y="-9" :width="238 * Number(row.sessionCount) / monthMax" height="18" rx="2" />
            <text :x="148 + 238 * Number(row.sessionCount) / monthMax" y="8" :font-size="width(amount(row.sessionCount), 22, 82)" text-anchor="start">{{ amount(row.sessionCount) }}</text>
            <path v-if="Number(row.sessionCount) === monthMax" d="M452 -8l2 6 6 2-6 2-2 6-2-6-6-2 6-2Z" />
          </g>
        </template>
        <template v-else>
          <g v-for="(row, i) in card.rows" :key="`${row.year}-${row.month}`">
            <template v-if="card.rows.length <= 2">
              <image :x="card.rows.length === 1 ? 103 : 34 + i * 218" y="174" :width="card.rows.length === 1 ? 274 : 194" height="303" preserveAspectRatio="none" :href="`${base}/season-${season(row)}.svg`" />
              <text :x="card.rows.length === 1 ? 240 : 131 + i * 218" y="531" :font-size="width(month(row), 35, card.rows.length === 1 ? 320 : 203)" font-family="Editorial, serif">{{ month(row) }}</text>
            </template>
            <text v-else x="240" :y="212 + i * 50" font-size="34" font-family="Editorial, serif">{{ month(row) }}</text>
          </g>
          <path d="M125 600H220M260 600H355" :stroke="accent" />
          <text x="240" y="671" font-size="48" :fill="accent">{{ unit(card.value) }}</text>
        </template>
      </template>
      <text v-if="card.pages > 1" x="240" y="717" font-size="19">{{ card.page }} / {{ card.pages }}</text>
      <text x="448" y="762" font-size="30" text-anchor="end" :fill="card.art === 4 || card.art === 15 || card.art === 16 ? cream : ink" font-weight="800">{{ year }}</text>
    </g>
    <defs><pattern id="recap-grain" width="137" height="137" patternUnits="userSpaceOnUse"><image href="/recap-art/grain.png" width="137" height="137" /></pattern></defs>
    <rect width="480" height="800" fill="url(#recap-grain)" pointer-events="none" />
  </svg>
</template>
