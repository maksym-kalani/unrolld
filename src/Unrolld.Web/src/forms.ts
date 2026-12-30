import { t } from './i18n/index.ts'
import { openCommand, options, text } from './commands.ts'
import type { Field, Values } from './commands.ts'
import type { Campaign, Game, GameLink } from './api/model.ts'
import { fileBody, label, weekdays } from './state.ts'
import { wireId } from './api/client.ts'

export const mediaTypes = 'image/jpeg,image/png,image/webp'
export function selectedFile(values: Values, max: number, kind: 'image' | 'pdf') {
  const file = values.file
  if (!(file instanceof File) || !file.size || file.size > max * 1048576) throw new RangeError(t('theFileMustBeBetween1', { p1: max }))
  const types = kind === 'pdf' ? ['application/pdf'] : mediaTypes.split(',')
  if (!types.includes(file.type)) throw new RangeError(kind === 'pdf' ? t('selectAPdf') : t('selectAJpegPngOrWebp'))
  return fileBody(file)
}

export function linkFields(links: { name: string; url: string }[], limit = Infinity): Field[] {
  return [{ name: 'links', label: t('links'), type: 'links', value: links.map(link => ({ ...link })), max: limit }]
}

export function readLinks(values: Values): GameLink[] {
  const items = (Array.isArray(values.links) ? values.links : []).filter((item): item is GameLink => typeof item === 'object' && !!(item.name || item.url))
  if (items.some(item => !item.name || !item.url)) throw new RangeError(t('eachLinkNeedsANameAnd'))
  return items
}

export function editGame(game: Game | undefined, refreshed: (result?: unknown) => unknown, reconcile: () => boolean | Promise<boolean>) {
  const title = game ? t('editGame') : t('addGame')
  openCommand({ title, submit: game ? t('saveGame') : t('addGame'), method: game ? 'PUT' : 'POST', path: game ? `/api/games/${wireId(game.id)}` : '/api/games',
    fields: [{ name: 'name', label: t('gameName'), required: true, max: 200, value: game?.name }, { name: 'description', label: t('description'), type: 'textarea', max: 5000, value: game?.description }, ...linkFields(game?.links ?? [])],
    body: values => ({ name: values.name, description: values.description || null, links: readLinks(values) }), refreshed, reconcile,
  })
}

export function createCampaign(game: Game, open: (campaign: Campaign) => void, reconcile: (name: string) => Promise<boolean>, oneshot: boolean) {
  openCommand({ title: oneshot ? t('newOneShot') : t('newCampaign'), description: game.name, submit: oneshot ? t('createOneShot') : t('createCampaign'), method: 'POST', path: '/api/campaigns',
    fields: [{ name: 'name', label: t('name'), required: true, max: 200 }, ...(oneshot ? [{ name: 'date', label: t('oneShotDate'), type: 'date' as const }] : [{ name: 'weekdays', label: t('scheduledWeekdays'), type: 'multi' as const, value: ['Monday'], options: options(weekdays, label) }, { name: 'date', label: t('trackingStartDate'), type: 'date' as const }])],
    body: values => {
      if (!oneshot && (!Array.isArray(values.weekdays) || !values.weekdays.length)) throw new RangeError(t('selectTheScheduledWeekdays'))
      return { name: values.name, gameId: wireId(game.id), isOneshot: oneshot, ...(oneshot ? { oneshotSessionDate: values.date || null } : { schedule: { weekdays: values.weekdays, trackingStartDate: values.date || null } }) }
    },
    refreshed: result => { if (result && typeof result === 'object' && 'id' in result) open(result as Campaign) },
    reconcileFor: values => { const name = text(values, 'name'); return () => reconcile(name) },
  })
}
