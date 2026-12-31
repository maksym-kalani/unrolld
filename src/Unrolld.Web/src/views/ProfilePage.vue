<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed } from 'vue'
import { apiPath, wireId } from '../api/client.ts'
import { accountCommands, lower, profileCompletion } from '../accountCommands.ts'
import type { Campaign, Link, Profile, Review, Statistics } from '../api/model.ts'
import { openCommand } from '../commands.ts'
import CatalogPage from './CatalogPage.vue'
import ExternalLinkChip from '../components/ExternalLinkChip.vue'
import GameName from '../components/GameName.vue'
import LoadState from '../components/LoadState.vue'
import Pager from '../components/Pager.vue'
import ProtectedImage from '../components/ProtectedImage.vue'
import ReviewCard from '../components/ReviewCard.vue'
import RecapList from '../components/RecapList.vue'
import { mediaTypes, selectedFile } from '../forms.ts'
import { admin, client, notice, profilePictureVersion, requireSignIn, signOut, signoutPending, staff, viewer } from '../session.ts'
import { asId, dateTime, encodeId, label, safeExternal, same, useDirectAction, useLoad, useQuery } from '../state.ts'
import type { Page } from '../state.ts'

const query = useQuery()
const userId = () => asId(query.route.params.id)
const section = computed(() => String(query.route.params.section || 'profile'))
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
  return { profile, statistics, reviews }
}, () => section.value === 'reviews' ? query.route.fullPath : query.route.path)
const { value: campaigns, loading: campaignsLoading, error: campaignsError, reload: reloadCampaigns } = useLoad(async signal => {
  const id = value.value?.profile.id
  if (id == null || section.value !== 'profile') return null
  return client.request<Page<Campaign>>(apiPath('/api/campaigns', { memberUserId: id, pageSize: 5 }), { signal })
}, () => section.value === 'profile' ? String(value.value?.profile.id ?? '') : '')
const own = computed(() => value.value && same(value.value.profile.id, viewer.value?.id))
const editAvatar = computed(() => own.value && section.value === 'profile')
const tabLink = (tab: string) => ({ path: `/users/${userId()}${tab === 'profile' ? '' : `/${tab}`}`, query: { from: query.read('from') || undefined } })
const done = () => reload(true)
const refreshAvatar = () => { profilePictureVersion.value++; return done() }
const { run, busy } = useDirectAction(done)
function follow() {
  if (!value.value) return
  const following = value.value.profile.isFollowing
  return run(`/api/users/me/following${following ? `/${userId()}` : ''}`, following ? 'DELETE' : 'POST', following ? undefined : { userId: wireId(userId()) })
}
const { saveLinks, grant, ban, remove } = accountCommands((record, hidden) => profileCompletion(record, hidden, {
  profile: () => value.value?.profile,
  route: query.route,
  reload: done,
  leave: () => query.router.push('/users'),
}))
function links(items: Link[]) {
  const profile = value.value?.profile
  if (profile) saveLinks({ ...profile, links: items })
}
function avatar(remove = false) {
  const title = remove ? t('removeAvatar') : value.value?.profile.profilePictureId ? t('replaceAvatar') : t('uploadAvatar')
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
  <LoadState :loading="loading && !value" :error="error" @retry="reload()">
    <template v-if="value">
      <header class="page-heading">
        <nav class="breadcrumb" :aria-label="t('breadcrumb')"><RouterLink :to="back">{{ back.startsWith('/staff') ? t('accounts') : t('users') }}</RouterLink></nav>
        <div class="heading-row">
          <div class="identity">
            <div class="profile-portrait">
              <ProtectedImage :file="value.profile.profilePictureId" :version="own ? profilePictureVersion : undefined" variant="avatar" :class="{ 'profile-avatar': editAvatar }" :fallback="value.profile.userName.slice(0, 1)"/>
              <button v-if="editAvatar" class="avatar-edit" type="button" :aria-label="t(value.profile.profilePictureId ? 'replaceAvatar' : 'uploadAvatar')" @click="avatar()">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m4 16-1 5 5-1L20 8a2.8 2.8 0 0 0-4-4L4 16Zm9-9 4 4"/></svg>
              </button>
            </div>
            <h1>{{ value.profile.userName }}</h1>
          </div>
          <button v-if="!own" type="button" class="primary" :disabled="busy" :aria-pressed="value.profile.isFollowing" @click="follow">{{ value.profile.isFollowing ? t('unfollow') : t('follow') }}</button>
        </div>
      </header>
      <nav class="local-tabs" :aria-label="t('profileSections')"><RouterLink :to="tabLink('profile')" :aria-current="section === 'profile' ? 'page' : undefined">{{ t('profile') }}</RouterLink><RouterLink :to="tabLink('statistics')" :aria-current="section === 'statistics' ? 'page' : undefined">{{ t('statistics') }}</RouterLink><RouterLink :to="tabLink('reviews')" :aria-current="section === 'reviews' ? 'page' : undefined">{{ t('reviews') }}</RouterLink><RouterLink :to="tabLink('favorites')" :aria-current="section === 'favorites' ? 'page' : undefined">{{ t('favorites') }}</RouterLink><RouterLink :to="tabLink('wishlist')" :aria-current="section === 'wishlist' ? 'page' : undefined">{{ t('wishlist') }}</RouterLink></nav>
      <CatalogPage v-if="section === 'favorites' || section === 'wishlist'" :key="section" :collection="section" />
      <div v-else-if="value.statistics" :class="{ 'profile-statistics': own }">
        <section class="task-section"><h2>{{ t('statistics') }}</h2><dl class="facts"><dt>{{ t('sessionsAsGameMaster') }}</dt><dd>{{ value.statistics.masterSessionCount }}</dd><dt>{{ t('sessionsAsPlayer') }}</dt><dd>{{ value.statistics.playerSessionCount }}</dd><dt>{{ t('gameSystems') }}</dt><dd>{{ value.statistics.gameCount }}</dd><dt>{{ t('campaigns') }}</dt><dd>{{ value.statistics.campaignCount }}</dd></dl></section>
        <RecapList v-if="own" />
      </div>
      <section v-else-if="value.reviews" class="task-section"><h2>{{ t('reviews') }}</h2><p v-if="!value.reviews.items.length" class="empty">{{ t('noReviewsYet') }}</p><ul v-else class="record-list clean-list"><ReviewCard v-for="review in value.reviews.items" :key="String(review.id)" :review="review" show-game /></ul><Pager :page="value.reviews.page" :total-pages="value.reviews.totalPages" @change="query.toPage" /></section>
      <template v-else>
        <section class="task-section"><h2>{{ t('profile') }}</h2><dl class="facts"><dt>ID</dt><dd>{{ value.profile.id }}</dd><dt>{{ t('roles') }}</dt><dd>{{ value.profile.roles.map(label).join(', ') }}</dd><dt>{{ t('joined') }}</dt><dd>{{ dateTime(value.profile.createdAt) }}</dd></dl></section>
        <section class="task-section profile-links">
          <div class="section-heading"><h2>{{ t('links') }}</h2></div>
          <p v-if="!value.profile.links.length" class="empty">{{ t('noLinksYet') }}</p>
          <ul v-else class="clean-list external-links">
            <li v-for="(item, index) in value.profile.links" :key="index">
              <ExternalLinkChip :href="safeExternal(item.url)">{{ item.label }}<span v-if="!safeExternal(item.url)" class="saved-link-address">{{ item.url }}</span></ExternalLinkChip>
            </li>
          </ul>
          <button v-if="own" class="profile-links-edit" type="button" :aria-label="t(value.profile.links.length ? 'editLinks' : 'addLink')" :title="t(value.profile.links.length ? 'editLinks' : 'addLink')" @click="links(value.profile.links)">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m4 16-1 5 5-1L20 8a2.8 2.8 0 0 0-4-4L4 16Zm9-9 4 4"/></svg>
            {{ value.profile.links.length ? t('editLinks') : t('addLink') }}
          </button>
        </section>
        <section v-if="campaignsLoading || campaignsError || campaigns?.items.length" class="task-section">
          <div class="section-heading"><h2>{{ t('campaigns') }}</h2></div>
          <LoadState :loading="campaignsLoading" :error="campaignsError" @retry="reloadCampaigns()">
            <ul class="record-list clean-list"><li v-for="item in campaigns?.items" :key="String(item.id)" class="record"><RouterLink :to="`/campaigns/${encodeId(item.id)}/sessions`"><GameName :name="item.name" :logo="item.gameLogoId" /></RouterLink></li></ul>
          </LoadState>
        </section>
        <section v-if="own" class="task-section account-actions" :aria-label="t('account')">
          <button v-if="value.profile.profilePictureId" type="button" @click="avatar(true)">{{ t('removeAvatar') }}</button>
          <button type="button" @click="changePassword">{{ t('changePassword') }}</button>
          <button class="account-signout" type="button" :disabled="signoutPending" @click="signOut">{{ t('signOutOnAllDevices') }}</button>
        </section>
        <section v-if="staff()" class="task-section account-actions" :aria-label="t('moderation')">
          <h2>{{ t('moderation') }}</h2>
          <RouterLink class="button" :to="`/staff/bans?userId=${encodeId(value.profile.id)}`">{{ t('restrictionHistory') }}</RouterLink>
          <button v-if="admin() && !own" type="button" @click="grant(value.profile)">{{ t('addRole') }}</button>
          <button v-if="admin() && !own" type="button" @click="saveLinks(value.profile)">{{ t('editLinks') }}</button>
          <button v-if="lower(value.profile)" type="button" @click="ban(value.profile)">{{ t('restrictAccess') }}</button>
          <button v-if="admin() && !own && !value.profile.roles.includes('Admin') && value.profile.roles.some(role => role === 'User' || role === 'Moderator')" class="primary" type="button" @click="remove(value.profile)">{{ t('deleteAccount') }}</button>
        </section>
      </template>
    </template>
  </LoadState>
</template>
