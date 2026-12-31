<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed, onScopeDispose, ref } from 'vue'
import { ApiError, apiPath, wireId } from '../api/client.ts'
import type { Campaign, GameDetail, Profile, Review } from '../api/model.ts'
import { openCommand } from '../commands.ts'
import type { Command } from '../commands.ts'
import GameName from '../components/GameName.vue'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import StaffTabs from '../components/StaffTabs.vue'
import ReviewCard from '../components/ReviewCard.vue'
import { createCampaign, editGame, mediaTypes, selectedFile } from '../forms.ts'
import { client, identity, notice, staff, viewer } from '../session.ts'
import { asId, encodeId, errorText, safeExternal, same, useLoad, useQuery } from '../state.ts'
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
  if (!managed.value && /^\/users\/[1-9]\d{0,18}\/(favorites|wishlist)(?:\?[^\\#\r\n]*)?$/.test(from)) return from
  return from === home || from.startsWith(home + '?') && !/[\\#\r\n]/.test(from) ? from : home
})
const returnLabel = computed(() => {
  if (managed.value) return t('catalogManagement')
  if (returnPath.value.startsWith('/users/')) return t(returnPath.value.split('?')[0].endsWith('/favorites') ? 'favorites' : 'wishlist')
  return t('gameCatalog')
})
const refresh = () => { mediaVersion.value++; return reload(true) }
const command = (title: string, method: Command['method'], address: string, extras: Partial<Command> = {}) => openCommand({ title, submit: title, method, path: address, refreshed: refresh, reconcile: refresh, ...extras })
const inCollection = (which: 'favorites' | 'wishlist') => value.value?.profile?.[which].some(item => same(item.gameId, id())) ?? false
const selecting = ref(false)
async function selection(which: 'favorites' | 'wishlist') {
  if (selecting.value || loading.value) return
  const current = value.value
  const epoch = identity.value
  const present = inCollection(which)
  const endpoint = `/api/users/me/${which}`
  selecting.value = true
  try {
    if (present) await client.request(`${endpoint}/${id()}`, { method: 'DELETE' })
    else await client.request(endpoint, { method: 'POST', body: { gameId: wireId(id()) } })
  } catch (failure) {
    if (epoch === identity.value && current === value.value) notice.value = errorText(failure)
  } finally {
    if (epoch === identity.value && current === value.value) await reload(true)
    selecting.value = false
  }
}
function editReview(item?: Review) {
  command(item ? t('editReview') : t('writeAReview'), item ? 'PUT' : 'POST', item ? `/api/reviews/${encodeId(item.id)}` : '/api/reviews', {
    fields: [{ name: 'rating', label: t('ratingFrom1To5'), type: 'stars', required: true, value: String(item?.rating ?? 5) }, { name: 'text', label: t('reviewText'), type: 'textarea', max: 2000, required: true, value: item?.text }],
    body: values => ({ ...(item ? {} : { gameId: wireId(id()) }), rating: Number(values.rating), text: values.text }),
  })
}
function upload(slot: 'logo' | 'artwork' | 'attachments', fileId?: string) {
  const isPdf = slot === 'attachments'
  const label = slot === 'logo' ? t('logo') : slot === 'artwork' ? t('artwork') : 'PDF'
  command(fileId ? t('replace', { p1: label }) : t('upload', { p1: label }), fileId ? 'PUT' : 'POST', `${path()}/${slot}${fileId ? `/${fileId}` : ''}`, {
    fields: [{ name: 'file', label: isPdf ? t('pdfFile') : t('image'), type: 'file', accept: isPdf ? 'application/pdf,.pdf' : mediaTypes, required: true }],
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
    if (blob.type !== 'application/pdf') throw new ApiError(0, { detail: t('thePdfIsUnavailable') })
    const url = URL.createObjectURL(blob)
    objectUrls.add(url)
    const link = document.createElement('a')
    link.href = url; link.download = filename; link.click()
    window.setTimeout(() => { URL.revokeObjectURL(url); objectUrls.delete(url) }, 1500)
  } catch (error) { if (!request.signal.aborted) downloadError.value = errorText(error) }
  finally { if (!request.signal.aborted) downloadBusy.value = false }
}
const uploading = ref(false)
function startGame(game: GameDetail) {
  const epoch = identity.value
  const source = query.route.fullPath
  createCampaign(game, async (record, picture) => {
    const campaign = `/campaigns/${encodeId(record.id)}`
    if (picture) {
      uploading.value = true
      try { await client.request(`/api${campaign}/picture`, { method: 'POST', body: picture }) }
      catch { if (epoch === identity.value) notice.value = t('imageUploadFailed') }
      finally { uploading.value = false }
    }
    if (epoch === identity.value && source === query.route.fullPath) await query.router.push(`${campaign}/sessions`)
  }, async name => {
    const gameId = encodeId(game.id)
    const actor = viewer.value?.id
    if (!actor) return false
    try { await client.request<Page<Campaign>>(apiPath('/api/campaigns', { gameId, memberUserId: actor, sortBy: 'CreatedAt', sortDirection: 'Desc' })) }
    catch { return false }
    if (viewer.value?.id !== actor) return false
    const failure = await query.router.push({ path: '/campaigns', query: { gameId } })
    if (!failure) notice.value = t('checkWhetherIsInTheList', { p1: name })
    return !failure
  })
}
</script>

<template>
  <LoadState :loading="loading && !value" :error="error" @retry="reload()">
    <article v-if="value">
      <header class="page-heading"><nav class="breadcrumb" :aria-label="t('breadcrumb')"><RouterLink :to="returnPath">{{ returnLabel }}</RouterLink></nav><h1><GameName :name="value.game.name" :logo="value.game.logoId" :version="mediaVersion" /></h1></header>
      <StaffTabs v-if="managed" />
      <div v-if="!query.route.params.review" class="task-section game-overview">
        <ProtectedImage v-if="value.game.artworkId" :file="value.game.artworkId" :version="mediaVersion" variant="game-artwork" :alt="t('artwork2', { p1: value.game.name })"/>
        <div class="game-info">
        <div v-if="value.game.tags.length && !managed" class="tags"><span v-for="tag in value.game.tags" :key="tag">{{ tag }}</span></div>
        <p v-if="value.game.description" class="lede pre-line">{{ value.game.description }}</p>
        <ul v-if="value.game.links.length" class="external-links clean-list"><template v-for="(item, index) in value.game.links" :key="index"><li v-if="safeExternal(item.url)"><a :href="safeExternal(item.url)" rel="noopener noreferrer" target="_blank">{{ item.name }}</a></li></template></ul>
        <dl v-if="value.game.ratingSummary?.averageRating != null || value.game.favoriteCount != null || value.game.wishlistCount != null" class="facts"><template v-if="value.game.ratingSummary?.averageRating != null"><dt>{{ t('averageRating') }}</dt><dd>{{ value.game.ratingSummary.averageRating }} / 5</dd></template><template v-if="value.game.favoriteCount != null"><dt>{{ t('inFavorites') }}</dt><dd>{{ value.game.favoriteCount }}</dd></template><template v-if="value.game.wishlistCount != null"><dt>{{ t('onWishlist') }}</dt><dd>{{ value.game.wishlistCount }}</dd></template></dl>
        <div v-if="!managed" class="actions">
          <button type="button" class="primary" :disabled="uploading" @click="startGame(value.game)">{{ uploading ? t('sending') : t('createCampaign') }}</button>
          <button type="button" class="collection-toggle favorite" :disabled="selecting" :aria-label="t('favorites')" :title="inCollection('favorites') ? t('removeFromFavorites') : t('addToFavorites')" :aria-pressed="inCollection('favorites')" @click="selection('favorites')">
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 21 3.7 12.7C-1.6 6.9 5.9-.9 12 5.5c6.1-6.4 13.6 1.4 8.3 7.2Z"/></svg>
          </button>
          <button type="button" class="collection-toggle" :disabled="selecting" :aria-label="t('wishlist')" :title="inCollection('wishlist') ? t('removeFromWishlist') : t('addToWishlist')" :aria-pressed="inCollection('wishlist')" @click="selection('wishlist')">
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 21V5a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2v16l-7-5Z"/></svg>
          </button>
        </div>
        </div>
        <div v-if="managed" class="task-group"><h2>{{ t('gameManagement') }}</h2><div class="actions task-actions"><button class="primary" type="button" @click="editGame(value.game, refresh, () => reload())">{{ t('editGame') }}</button><button type="button" @click="command(t('deleteGame'), 'DELETE', path(), { refreshed: async () => { await query.router.push(returnPath) }, title: t('deleteGameQuestion', { p1: value.game.name }), description: t('theGameWillBeUnavailableIn'), cancel: t('keepGame') })">{{ t('deleteGame') }}</button><button type="button" @click="command(t('addTag'), 'POST', `${path()}/tags`, { fields: [{name:'value',label:t('tag'),required:true,max:64}], body: fields => ({value: fields.value}) })">{{ t('addTag') }}</button></div>
          <ul v-if="value.game.tags.length" class="record-list clean-list"><li v-for="tag in value.game.tags" :key="tag" class="record">{{ tag }} <button type="button" :aria-label="t('removeTag', { p1: tag })" @click="command(t('removeTag2'), 'DELETE', apiPath(`${path()}/tags`, { value: tag }), { title: t('removeTagQuestion', { p1: tag }), description: t('tagEffect', { p1: value.game.name }), cancel: t('keepTag') })">{{ t('remove') }}</button></li></ul>
          <div class="actions task-actions"><button type="button" @click="upload('logo')">{{ value.game.logoId ? t('replaceLogo') : t('uploadLogo') }}</button><button v-if="value.game.logoId" type="button" @click="command(t('deleteLogo'), 'DELETE', `${path()}/logo`, { title: t('deleteLogoQuestion', { p1: value.game.name }), description: t('gameImageEffect'), cancel: t('keepImage') })">{{ t('deleteLogo') }}</button><button type="button" @click="upload('artwork')">{{ value.game.artworkId ? t('replaceArtwork') : t('uploadArtwork') }}</button><button v-if="value.game.artworkId" type="button" @click="command(t('deleteArtwork'), 'DELETE', `${path()}/artwork`, { title: t('deleteCoverQuestion', { p1: value.game.name }), description: t('gameImageEffect'), cancel: t('keepImage') })">{{ t('deleteArtwork') }}</button></div>
        </div>
      </div>
      <section v-if="!query.route.params.review && (value.game.attachments.length || managed)" class="task-section">
        <div class="section-heading"><h2>{{ t('files') }}</h2><button v-if="managed && value.game.attachments.length < 10" type="button" @click="upload('attachments')">{{ t('addPdf') }}</button></div>
        <p v-if="downloadError" class="error-panel" role="alert">{{ downloadError }}</p>
        <ul class="record-list clean-list"><li v-for="file in value.game.attachments" :key="String(file.id)" class="record"><button type="button" :disabled="downloadBusy" @click="fetchPdf(encodeId(file.id), file.fileName)">{{ file.fileName }}</button><span v-if="managed" class="actions task-actions"><button type="button" @click="upload('attachments', encodeId(file.id))">{{ t('replace2') }}</button><button type="button" @click="command(t('deletePdf'), 'DELETE', `${path()}/attachments/${encodeId(file.id)}`, { title: t('deleteFileQuestion', { p1: file.fileName }), description: t('fileEffect'), cancel: t('keepFile') })">{{ t('delete') }}</button></span></li></ul>
      </section>
      <section class="task-section">
        <div class="section-heading"><h2>{{ query.route.params.review ? t('review') : t('reviews') }}</h2><button v-if="!managed && !query.route.params.review" type="button" @click="editReview()">{{ t('writeAReview') }}</button></div>
        <p v-if="!value.reviews.items.length" class="empty">{{ query.route.params.review ? t('theReviewIsUnavailable') : t('noReviewsHereYet') }}</p>
        <ul v-else class="record-list clean-list">
          <ReviewCard v-for="item in value.reviews.items" :key="String(item.id)" :review="item">
            <div v-if="same(item.authorId, viewer?.id) || staff()" class="actions task-actions">
              <button v-if="same(item.authorId, viewer?.id)" type="button" @click="editReview(item)">{{ t('edit') }}</button>
              <button type="button" @click="command(t('deleteReview'), 'DELETE', `/api/reviews/${encodeId(item.id)}`, { title: item.author ? t('authorReviewQuestion', { p1: item.author.userName, p2: item.gameName }) : t('deleteReviewQuestion', { p1: item.gameName }), description: t('reviewEffect'), cancel: t('keepReview') })">{{ t('delete') }}</button>
            </div>
          </ReviewCard>
        </ul>
        <Pager v-if="!query.route.params.review" :page="value.reviews.page" :total-pages="value.reviews.totalPages" @change="query.toPage" />
      </section>
    </article>
  </LoadState>
</template>
