<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed } from 'vue'
import { apiPath, wireId } from '../api/client.ts'
import type { Campaign, Link, Profile, Review, Statistics } from '../api/model.ts'
import { openCommand } from '../commands.ts'
import CatalogPage from './CatalogPage.vue'
import GameName from '../components/GameName.vue'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import ReviewCard from '../components/ReviewCard.vue'
import RecapList from '../components/RecapList.vue'
import { linkFields, mediaTypes, readLinks, selectedFile } from '../forms.ts'
import { client, notice, profilePictureVersion, requireSignIn, signOut, signoutPending, viewer } from '../session.ts'
import { asId, dateTime, encodeId, label, safeExternal, same, useDirectAction, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

const query = useQuery()
const account = computed(() => query.route.path === '/account')
const userId = () => account.value ? asId(viewer.value?.id) : asId(query.route.params.id)
const section = computed(() => account.value ? 'account' : String(query.route.params.section || 'profile'))
const back = computed(() => {
  const from = query.read('from')
  if (/^\/(users|staff\/users)(\?(?!.*[\\#\r\n]).*|\/[1-9]\d{0,18})?$/.test(from)) return from
  return '/users'
})
const { value, loading, error, reload } = useLoad(async signal => {
  const endpoint = `/api/users/${userId()}`
  const profile = await client.request<Profile>(endpoint, { signal })
  const statistics = section.value === 'statistics' ? await client.request<Statistics>(`${endpoint}/statistics`, { signal }) : undefined
  const reviews = section.value === 'reviews' ? await client.request<Page<Review>>(query.list('/api/reviews', { authorId: userId() }), { signal }) : undefined
  const campaigns = section.value === 'profile' ? await client.request<Page<Campaign>>(apiPath('/api/campaigns', { memberUserId: userId(), pageSize: 5 }), { signal }) : undefined
  return { profile, statistics, reviews, campaigns }
}, () => section.value === 'reviews' ? query.route.fullPath : query.route.path)
const own = computed(() => value.value && same(value.value.profile.id, viewer.value?.id))
const tabLink = (tab: string) => ({ path: tab === 'account' ? '/account' : `/users/${userId()}${tab === 'profile' ? '' : `/${tab}`}`, query: { from: query.read('from') || undefined } })
const done = () => reload(true)
const refreshAvatar = () => { profilePictureVersion.value++; return done() }
const { run, busy } = useDirectAction(done)
function follow() {
  if (!value.value) return
  const following = value.value.profile.isFollowing
  return run(`/api/users/me/following${following ? `/${userId()}` : ''}`, following ? 'DELETE' : 'POST', following ? undefined : { userId: wireId(userId()) })
}
function links(items: Link[]) {
  openCommand({ title: t('editLinks'), submit: t('saveLinks'), path: `/api/users/${userId()}/links`, method: 'PUT', fields: linkFields(items.map(item => ({ name: item.label, url: item.url })), 10), body: values => ({ links: readLinks(values).map(link => ({ label: link.name, url: link.url })) }), refreshed: done, reconcile: done })
}
function avatar(remove = false) {
  const title = remove ? t('removeAvatar') : t('uploadAvatar')
  openCommand({ title: remove ? t('removeAvatarQuestion') : title, description: remove ? t('avatarEffect') : undefined, submit: title, cancel: remove ? t('keepAvatar') : undefined, path: '/api/users/me/profile-picture', method: remove ? 'DELETE' : 'POST', fields: remove ? [] : [{ name: 'file', label: t('avatar'), type: 'file', accept: mediaTypes, required: true }], body: values => remove ? undefined : selectedFile(values, 5, 'image'), refreshed: refreshAvatar, reconcile: refreshAvatar })
}
function changePassword() {
  openCommand({ title: t('changePassword'), submit: t('changePassword'), path: '/api/auth/change-password', method: 'POST', fields: [{ name: 'currentPassword', label: t('currentPassword'), type: 'password', required: true, max: 128 }, { name: 'newPassword', label: t('newPassword'), type: 'password', required: true, max: 128 }, { name: 'confirmation', label: t('confirmNewPassword'), type: 'password', required: true, max: 128 }], body: values => {
    if (values.newPassword !== values.confirmation) throw new RangeError(t('thePasswordsMustMatch'))
    return { currentPassword: values.currentPassword, newPassword: values.newPassword }
  }, refreshed: () => { requireSignIn(); notice.value = t('passwordChangedSignInWithYour') }, reconcile: () => { requireSignIn(); notice.value = t('verifyAccessBySigningInWith'); return true } })
}
</script>

<template>
  <LoadState :loading="loading" :error="error" @retry="reload()">
    <template v-if="value">
      <header class="page-heading">
        <nav class="breadcrumb" :aria-label="t('breadcrumb')"><RouterLink :to="back">{{ back.startsWith('/staff') ? t('accounts') : t('users') }}</RouterLink></nav>
        <div class="heading-row"><div class="identity"><ProtectedImage :file="value.profile.profilePictureId" :version="own ? profilePictureVersion : undefined" variant="avatar" :fallback="value.profile.userName.slice(0, 1)"/><h1>{{ value.profile.userName }}</h1></div><button v-if="!own" type="button" class="primary" :disabled="busy" :aria-pressed="value.profile.isFollowing" @click="follow">{{ value.profile.isFollowing ? t('unfollow') : t('follow') }}</button></div>
      </header>
      <nav class="local-tabs" :aria-label="t('profileSections')"><RouterLink :to="tabLink('profile')" :aria-current="section === 'profile' ? 'page' : undefined">{{ t('profile') }}</RouterLink><RouterLink :to="tabLink('statistics')" :aria-current="section === 'statistics' ? 'page' : undefined">{{ t('statistics') }}</RouterLink><RouterLink :to="tabLink('reviews')" :aria-current="section === 'reviews' ? 'page' : undefined">{{ t('reviews') }}</RouterLink><RouterLink :to="tabLink('favorites')" :aria-current="section === 'favorites' ? 'page' : undefined">{{ t('favorites') }}</RouterLink><RouterLink :to="tabLink('wishlist')" :aria-current="section === 'wishlist' ? 'page' : undefined">{{ t('wishlist') }}</RouterLink><RouterLink v-if="own" :to="tabLink('account')" :aria-current="account ? 'page' : undefined">{{ t('account') }}</RouterLink></nav>
      <CatalogPage v-if="section === 'favorites' || section === 'wishlist'" :key="section" :collection="section" />
      <section v-else-if="account" class="task-section">
        <div class="section-heading"><h2>{{ t('account') }}</h2><button type="button" :disabled="signoutPending" @click="signOut">{{ t('signOutOnAllDevices') }}</button></div>
        <div class="actions"><button type="button" @click="avatar()">{{ value.profile.profilePictureId ? t('replaceAvatar') : t('uploadAvatar') }}</button><button v-if="value.profile.profilePictureId" type="button" @click="avatar(true)">{{ t('removeAvatar') }}</button><button type="button" @click="links(value.profile.links)">{{ t('editLinks') }}</button><button type="button" @click="changePassword">{{ t('changePassword') }}</button></div></section>
      <div v-else-if="value.statistics" :class="{ 'profile-statistics': own }">
        <section class="task-section"><h2>{{ t('statistics') }}</h2><dl class="facts"><dt>{{ t('sessionsAsGameMaster') }}</dt><dd>{{ value.statistics.masterSessionCount }}</dd><dt>{{ t('sessionsAsPlayer') }}</dt><dd>{{ value.statistics.playerSessionCount }}</dd><dt>{{ t('gameSystems') }}</dt><dd>{{ value.statistics.gameCount }}</dd><dt>{{ t('campaigns') }}</dt><dd>{{ value.statistics.campaignCount }}</dd></dl></section>
        <RecapList v-if="own" />
      </div>
      <section v-else-if="value.reviews" class="task-section"><h2>{{ t('reviews') }}</h2><p v-if="!value.reviews.items.length" class="empty">{{ t('noReviewsYet') }}</p><ul v-else class="record-list clean-list"><ReviewCard v-for="review in value.reviews.items" :key="String(review.id)" :review="review" show-game /></ul><Pager :page="value.reviews.page" :total-pages="value.reviews.totalPages" @change="query.toPage" /></section>
      <template v-else>
        <section class="task-section"><h2>{{ t('profile') }}</h2><dl class="facts"><dt>ID</dt><dd>{{ value.profile.id }}</dd><dt>{{ t('roles') }}</dt><dd>{{ value.profile.roles.map(label).join(', ') }}</dd><dt>{{ t('joined') }}</dt><dd>{{ dateTime(value.profile.createdAt) }}</dd></dl><ul v-if="value.profile.links.length" class="clean-list external-links"><template v-for="(item, index) in value.profile.links" :key="index"><li v-if="safeExternal(item.url)"><a :href="safeExternal(item.url)" target="_blank" rel="noopener noreferrer">{{ item.label }}</a></li></template></ul></section>
        <section v-if="value.campaigns?.items.length" class="task-section"><div class="section-heading"><h2>{{ t('campaigns') }}</h2></div><ul class="record-list clean-list"><li v-for="item in value.campaigns.items" :key="String(item.id)" class="record"><RouterLink :to="`/campaigns/${encodeId(item.id)}/sessions`"><GameName :name="item.name" :logo="item.gameLogoId" /></RouterLink></li></ul></section>
      </template>
    </template>
  </LoadState>
</template>
