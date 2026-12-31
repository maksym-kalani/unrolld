<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import { apiPath } from '../api/client.ts'
import type { Id } from '../api/client.ts'
import type { User } from '../api/model.ts'
import { t } from '../i18n/index.ts'
import { client } from '../session.ts'
import { encodeId, errorText, same, useLoad } from '../state.ts'
import type { Page } from '../state.ts'
import ProtectedImage from './ProtectedImage.vue'

const props = defineProps<{ id: string; excluded?: Id[] }>()
const emit = defineEmits<{ select: [id: string] }>()
const input = ref<HTMLInputElement>()
const search = ref('')
const open = ref(false)
const page = ref(1)
const active = ref(-1)
const { value, loading, error, reload } = useLoad(signal => client.request<Page<User>>(
  apiPath('/api/users', { search: search.value, page: page.value }), { signal }), () => `${page.value}:${search.value}`)
const users = computed(() => value.value?.items.filter(user => !props.excluded?.some(id => same(id, user.id))) ?? [])
watch(users, () => { active.value = -1 })
function change(event: Event) {
  search.value = (event.target as HTMLInputElement).value
  emit('select', '')
  page.value = 1
  open.value = true
}
function select(user: User) {
  search.value = user.userName
  emit('select', encodeId(user.id))
  input.value?.focus()
  open.value = false
  active.value = -1
}
function move(step: number) {
  open.value = true
  if (!users.value.length) return
  active.value = active.value < 0 && step < 0 ? users.value.length - 1 : (active.value + step + users.value.length) % users.value.length
  void nextTick(() => document.getElementById(`${props.id}-${active.value}`)?.scrollIntoView({ block: 'nearest' }))
}
function key(event: KeyboardEvent) {
  if (event.key === 'ArrowDown' || event.key === 'ArrowUp') move(event.key === 'ArrowDown' ? 1 : -1)
  else if (event.key === 'Escape' && open.value) open.value = false
  else if (event.key === 'Enter' && open.value) {
    const user = users.value[active.value]
    if (user) select(user)
  } else return
  event.preventDefault()
}
function turn(step: number) {
  input.value?.focus()
  page.value += step
}
function leave(event: FocusEvent) {
  if (!(event.currentTarget as HTMLElement).contains(event.relatedTarget as Node | null)) open.value = false
}
</script>

<template>
  <div class="user-picker" @focusout="leave">
    <input :id="id" ref="input" :value="search" role="combobox" aria-autocomplete="list" autocomplete="off" maxlength="256" required
      :aria-expanded="open" :aria-controls="`${id}-options`" :aria-activedescendant="open && active >= 0 ? `${id}-${active}` : undefined"
      @input="change" @focus="open = true" @click="open = true" @keydown="key">
    <div v-show="open" class="user-options">
      <p v-if="loading" role="status">{{ t('loading') }}</p>
      <p v-else-if="error" role="alert">{{ errorText(error) }} <button type="button" @click="reload()">{{ t('tryAgain') }}</button></p>
      <p v-else-if="!users.length" role="status">{{ t('noEligibleUsers') }}</p>
      <ul :id="`${id}-options`" class="clean-list" role="listbox" :aria-label="t('users')">
        <li v-for="(user, index) in users" :id="`${id}-${index}`" :key="String(user.id)" role="option" class="identity"
          :aria-selected="active === index" @mousedown.prevent @click="select(user)">
          <ProtectedImage :file="user.profilePictureId" variant="avatar" :fallback="user.userName.slice(0, 1)" />{{ user.userName }}
        </li>
      </ul>
      <div v-if="value && value.totalPages > 1" class="actions">
        <button type="button" :disabled="page === 1" @click="turn(-1)">{{ t('previous') }}</button>
        <button type="button" :disabled="page >= value.totalPages" @click="turn(1)">{{ t('next') }}</button>
      </div>
    </div>
  </div>
</template>
