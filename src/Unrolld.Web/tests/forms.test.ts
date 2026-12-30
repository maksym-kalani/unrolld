import assert from 'node:assert/strict'
import { test } from 'node:test'
import { action } from '../src/commands.ts'
import { createCampaign, editGame } from '../src/forms.ts'

const game = { id: 1, name: 'Islands', createdAt: '', tags: [], links: [] }

test('initial tags use comma separators and do not replace tags on edit', () => {
  const fields = { name: game.name, tags: ' Story, co-op , , Драма ' }
  editGame(undefined, () => {}, () => true)
  assert.deepEqual(action.value?.body?.(fields), {
    name: game.name, description: null, links: [], tags: ['Story', 'co-op', 'Драма'],
  })
  editGame(game, () => {}, () => true)
  assert.deepEqual(action.value?.body?.(fields), { name: game.name, description: null, links: [] })
})

test('game creation checks both images before saving and keeps separate uploads', async () => {
  const logo = new File(['logo'], 'sign.png', { type: 'image/png' })
  const artwork = new File(['cover'], 'cover.webp', { type: 'image/webp' })
  const invalid = new File(['text'], 'note.txt', { type: 'text/plain' })
  editGame(undefined, (saved, images) => {
    assert.equal(saved.id, game.id)
    assert.deepEqual(images.map(image => image.slot), ['logo', 'artwork'])
    assert.equal(images[0].body.get('file'), logo)
    assert.equal(images[1].body.get('file'), artwork)
  }, () => true)
  const form = action.value!
  assert.throws(() => form.body!({ logo, artwork: invalid }), RangeError)
  assert.throws(() => form.body!({ logo: invalid, artwork }), RangeError)
  assert.deepEqual(form.body!({ name: game.name, logo, artwork }), { name: game.name, description: null, links: [], tags: [] })
  await form.refreshed!(game)
})

test('switching campaign format submits only its own dates and checks the picture before creation', async () => {
  const file = new File(['image'], 'image.webp', { type: 'image/webp' })
  let upload: FormData | undefined
  createCampaign(game, async (_, picture) => { upload = picture }, async () => true)
  const form = action.value!
  const values = { name: 'Island', isOneshot: false, weekdays: ['Monday'], trackingStartDate: '2027-01-04', oneshotSessionDate: '2027-01-09' }
  assert.throws(() => form.body!({ ...values, weekdays: [] }), RangeError)
  assert.throws(() => form.body!({ ...values, file: new File(['bad'], 'note.txt', { type: 'text/plain' }) }), RangeError)
  assert.deepEqual(form.body!(values), {
    name: 'Island', gameId: 1n, isOneshot: false, schedule: { weekdays: ['Monday'], trackingStartDate: '2027-01-04' },
  })
  assert.deepEqual(form.body!({ ...values, file, weekdays: [], isOneshot: true }), {
    name: 'Island', gameId: 1n, isOneshot: true, oneshotSessionDate: '2027-01-09',
  })
  await form.refreshed!({ id: 2 })
  assert.equal(upload?.get('file'), file)
})
