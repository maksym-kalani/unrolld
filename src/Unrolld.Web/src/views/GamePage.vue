<script setup lang="ts">
import { computed, onScopeDispose, ref } from 'vue'
import { ApiError, apiPath, wireId } from '../api/client.ts'
import type { Campaign, GameDetail, Profile, Review } from '../api/model.ts'
import { openCommand } from '../commands.ts'
import type { Command } from '../commands.ts'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import { createCampaign, editGame, mediaTypes, selectedFile } from '../forms.ts'
import { client, notice, staff, viewer } from '../session.ts'
import { asId, dateTime, encodeId, errorText, safeExternal, same, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

const query = useQuery()
const managed = computed(() => query.route.meta.staff === true)
const id = () => asId(query.route.params.id)
const path = () => `/api/games/${id()}`
const mediaVersion = ref(0)
const downloadError = ref('')
const downloadBusy = ref(false)
const objectUrls = new Set<string>()
let download: AbortController | undefined
function resetDownloads() { download?.abort(); objectUrls.forEach(url => URL.revokeObjectURL(url)); objectUrls.clear(); downloadError.value = ''; downloadBusy.value = false }
onScopeDispose(resetDownloads)
const { value, loading, error, reload } = useLoad(async signal => {
  resetDownloads()
  const game = await client.request<GameDetail>(path(), { signal })
  const detail = query.route.params.review ? asId(query.route.params.review) : null
  const [profile, reviews] = await Promise.all([
    viewer.value ? client.request<Profile>(`/api/users/${viewer.value.id}`, { signal }) : undefined,
    client.request<Page<Review>>(query.list('/api/reviews', { gameId: id(), authorId: query.read('authorId') }), { signal }),
  ])
  if (detail) {
    while (!reviews.items.some(item => same(item.id, detail)) && reviews.page < reviews.totalPages) {
      const page = await client.request<Page<Review>>(apiPath('/api/reviews', { gameId: id(), authorId: query.read('authorId'), page: reviews.page + 1 }), { signal })
      Object.assign(reviews, page)
    }
    reviews.items = reviews.items.filter(item => same(item.id, detail))
  }
  return { game, profile, reviews }
}, () => query.route.fullPath)
const returnPath = computed(() => {
  const home = managed.value ? '/staff/catalog' : '/catalog'
  const from = query.read('from')
  return from === home || from.startsWith(home + '?') && !/[\\#\r\n]/.test(from) ? from : home
})
const refresh = () => { mediaVersion.value++; return reload(true) }
const command = (title: string, method: Command['method'], address: string, extras: Partial<Command> = {}) => openCommand({ title, submit: title, method, path: address, refreshed: refresh, reconcile: () => reload(), ...extras })
const inCollection = (which: 'favorites' | 'wishlist') => value.value?.profile?.[which].some(item => same(item.gameId, id())) ?? false
function selection(which: 'favorites' | 'wishlist') {
  const present = inCollection(which)
  const text = which === 'favorites' ? 'улюблених' : 'бажаних'
  const endpoint = `/api/users/me/${which}`
  command(present ? `Прибрати з ${text}` : `Додати до ${text}`, present ? 'DELETE' : 'POST', present ? `${endpoint}/${id()}` : endpoint, { body: () => present ? undefined : { gameId: wireId(id()) } })
}
function editReview(item?: Review) {
  command(item ? 'Редагувати відгук' : 'Написати відгук', item ? 'PUT' : 'POST', item ? `/api/reviews/${encodeId(item.id)}` : '/api/reviews', {
    fields: [{ name: 'rating', label: 'Оцінка від 1 до 5', type: 'number', min: 1, max: 5, required: true, value: String(item?.rating ?? 5) }, { name: 'text', label: 'Текст відгуку', type: 'textarea', max: 2000, required: true, value: item?.text }],
    body: values => ({ ...(item ? {} : { gameId: wireId(id()) }), rating: Number(values.rating), text: values.text }),
  })
}
function upload(slot: 'logo' | 'artwork' | 'attachments', fileId?: string) {
  const isPdf = slot === 'attachments'
  const label = slot === 'logo' ? 'логотип' : slot === 'artwork' ? 'ілюстрацію' : 'PDF'
  command(fileId ? `Замінити ${label}` : `Завантажити ${label}`, fileId ? 'PUT' : 'POST', `${path()}/${slot}${fileId ? `/${fileId}` : ''}`, {
    fields: [{ name: 'file', label: isPdf ? 'PDF-файл' : 'Зображення', type: 'file', accept: isPdf ? 'application/pdf,.pdf' : mediaTypes, required: true }],
    body: fields => selectedFile(fields, isPdf ? 32 : 10, isPdf ? 'pdf' : 'image'),
  })
}
async function fetchPdf(fileId: string, filename: string) {
  if (downloadBusy.value) return
  const request = new AbortController()
  download = request
  downloadBusy.value = true
  downloadError.value = ''
  try {
    const blob = await client.request<Blob>(`/api/files/${fileId}`, { binary: true, signal: request.signal })
    if (request.signal.aborted) return
    if (blob.type !== 'application/pdf') throw new ApiError(0, { detail: 'PDF недоступний.' })
    const url = URL.createObjectURL(blob)
    objectUrls.add(url)
    const link = document.createElement('a')
    link.href = url; link.download = filename; link.click()
    window.setTimeout(() => { URL.revokeObjectURL(url); objectUrls.delete(url) }, 1500)
  } catch (error) { if (!request.signal.aborted) downloadError.value = errorText(error) }
  finally { if (!request.signal.aborted) downloadBusy.value = false }
}
function startGame(game: GameDetail, oneshot: boolean) {
  createCampaign(game, record => { void query.router.push(`/campaigns/${encodeId(record.id)}/sessions`) }, async name => {
    const gameId = encodeId(game.id)
    const actor = viewer.value?.id
    if (!actor) return false
    try { await client.request<Page<Campaign>>(apiPath('/api/campaigns', { gameId, memberUserId: actor, sortBy: 'CreatedAt', sortDirection: 'Desc' })) }
    catch { return false }
    if (viewer.value?.id !== actor) return false
    const failure = await query.router.push({ path: '/campaigns', query: { gameId, mine: 'true' } })
    if (!failure) notice.value = `Перевірте, чи є в списку «${name}», перш ніж створювати ще одну кампанію.`
    return !failure
  }, oneshot)
}
</script>

<template>
  <LoadState :loading="loading" :error="error" @retry="reload()">
    <article v-if="value">
      <header class="page-heading"><nav class="breadcrumb" aria-label="Шлях"><RouterLink :to="returnPath">{{ managed ? 'Керування каталогом' : 'Каталог ігор' }}</RouterLink></nav><div class="heading-row"><h1>{{ value.game.name }}</h1><ProtectedImage v-if="value.game.logoId" :file="value.game.logoId" :version="mediaVersion" variant="game-logo" :alt="`Логотип: ${value.game.name}`" /></div></header>
      <div v-if="!query.route.params.review" class="task-section">
        <ProtectedImage v-if="value.game.artworkId" :file="value.game.artworkId" :version="mediaVersion" variant="game-artwork" :alt="`Ілюстрація: ${value.game.name}`"/>
        <p v-if="value.game.description" class="lede pre-line">{{ value.game.description }}</p>
        <p v-if="value.game.tags.length" class="small">{{ value.game.tags.join(', ') }}</p>
        <ul v-if="value.game.links.length" class="external-links clean-list"><template v-for="(item, index) in value.game.links" :key="index"><li v-if="safeExternal(item.url)"><a :href="safeExternal(item.url)" rel="noopener noreferrer" target="_blank">{{ item.name }}</a></li></template></ul>
        <dl v-if="value.game.ratingSummary?.averageRating != null || value.game.favoriteCount != null || value.game.wishlistCount != null" class="facts"><template v-if="value.game.ratingSummary?.averageRating != null"><dt>Середня оцінка</dt><dd>{{ value.game.ratingSummary.averageRating }} / 5</dd></template><template v-if="value.game.favoriteCount != null"><dt>В улюблених</dt><dd>{{ value.game.favoriteCount }}</dd></template><template v-if="value.game.wishlistCount != null"><dt>У бажаних</dt><dd>{{ value.game.wishlistCount }}</dd></template></dl>
        <div v-if="!managed" class="actions"><button type="button" class="primary" @click="startGame(value.game, false)">Створити кампанію</button><button type="button" @click="startGame(value.game, true)">Створити ваншот</button><button type="button" :aria-pressed="inCollection('favorites')" @click="selection('favorites')">{{ inCollection('favorites') ? 'Прибрати з улюблених' : 'Додати до улюблених' }}</button><button type="button" :aria-pressed="inCollection('wishlist')" @click="selection('wishlist')">{{ inCollection('wishlist') ? 'Прибрати з бажаних' : 'Додати до бажаних' }}</button></div>
        <div v-else class="task-group"><h2>Керування грою</h2><div class="actions"><button class="primary" type="button" @click="editGame(value.game, refresh, () => reload())">Редагувати гру</button><button type="button" @click="command('Видалити гру', 'DELETE', path(), { refreshed: async () => { await query.router.push(returnPath) }, description: 'Гра стане недоступною в каталозі до відновлення.' })">Видалити гру</button><button type="button" @click="command('Додати тег', 'POST', `${path()}/tags`, { fields: [{name:'value',label:'Тег',required:true,max:64}], body: fields => ({value: fields.value}) })">Додати тег</button></div>
          <ul v-if="value.game.tags.length" class="record-list clean-list"><li v-for="tag in value.game.tags" :key="tag" class="record">{{ tag }} <button type="button" :aria-label="`Прибрати тег ${tag}`" @click="command('Прибрати тег', 'DELETE', apiPath(`${path()}/tags`, { value: tag }), { description: tag })">Прибрати</button></li></ul>
          <div class="actions"><button type="button" @click="upload('logo')">{{ value.game.logoId ? 'Замінити логотип' : 'Завантажити логотип' }}</button><button v-if="value.game.logoId" type="button" @click="command('Видалити логотип', 'DELETE', `${path()}/logo`)">Видалити логотип</button><button type="button" @click="upload('artwork')">{{ value.game.artworkId ? 'Замінити ілюстрацію' : 'Завантажити ілюстрацію' }}</button><button v-if="value.game.artworkId" type="button" @click="command('Видалити ілюстрацію', 'DELETE', `${path()}/artwork`)">Видалити ілюстрацію</button></div>
        </div>
      </div>
      <section v-if="!query.route.params.review && (value.game.attachments.length || managed)" class="task-section">
        <div class="section-heading"><h2>Файли</h2><button v-if="managed && value.game.attachments.length < 10" type="button" @click="upload('attachments')">Додати PDF</button></div>
        <p v-if="downloadError" class="error-panel" role="alert">{{ downloadError }}</p>
        <ul class="record-list clean-list"><li v-for="file in value.game.attachments" :key="String(file.id)" class="record"><button type="button" :disabled="downloadBusy" @click="fetchPdf(encodeId(file.id), file.fileName)">{{ file.fileName }}</button><span v-if="managed" class="actions"><button type="button" @click="upload('attachments', encodeId(file.id))">Замінити</button><button type="button" @click="command('Видалити PDF', 'DELETE', `${path()}/attachments/${encodeId(file.id)}`, { description: file.fileName })">Видалити</button></span></li></ul>
      </section>
      <section class="task-section">
        <div class="section-heading"><h2>{{ query.route.params.review ? 'Відгук' : 'Відгуки' }}</h2><button v-if="!managed && !query.route.params.review" type="button" @click="editReview()">Написати відгук</button></div>
        <div v-if="!query.route.params.review && !managed" class="actions"><button type="button" :aria-pressed="query.read('authorId') === viewer?.id" @click="query.set({ from: query.read('from') || undefined, authorId: query.read('authorId') === viewer?.id ? undefined : viewer?.id })">Мої відгуки</button></div>
        <p v-if="!value.reviews.items.length" class="empty">{{ query.route.params.review ? 'Відгук недоступний.' : 'Відгуків тут ще немає.' }}</p>
        <ul v-else class="record-list clean-list"><li v-for="item in value.reviews.items" :key="String(item.id)" class="record review-record"><div><h3>{{ item.rating }} / 5</h3><RouterLink :to="`/users/${encodeId(item.authorId)}`">Профіль автора</RouterLink><small>{{ dateTime(item.createdAt) }}</small><p class="pre-line">{{ item.text }}</p></div><div class="actions"><button v-if="same(item.authorId, viewer?.id)" type="button" @click="editReview(item)">Редагувати</button><button v-if="same(item.authorId, viewer?.id) || staff()" type="button" @click="command('Видалити відгук', 'DELETE', `/api/reviews/${encodeId(item.id)}`)">Видалити</button></div></li></ul>
        <Pager v-if="!query.route.params.review" :page="value.reviews.page" :total-pages="value.reviews.totalPages" @change="query.toPage" />
      </section>
    </article>
  </LoadState>
</template>
