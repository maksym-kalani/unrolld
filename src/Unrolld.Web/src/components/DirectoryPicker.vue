<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import { apiPath } from '../api/client.ts'
import type { Id } from '../api/client.ts'
import type { Game, User } from '../api/model.ts'
import type { PickerChoice } from '../commands.ts'
import { t } from '../i18n/index.ts'
import { client } from '../session.ts'
import { encodeId, errorText, same, useLoad } from '../state.ts'
import type { Page } from '../state.ts'
import ProtectedImage from './ProtectedImage.vue'

const props = defineProps<{ id: string; kind: 'game' | 'user' | 'users'; excluded?: Id[] }>()
const emit = defineEmits<{ select: [value: string | PickerChoice[]] }>()
const input = ref<HTMLInputElement>()
const search = ref('')
const open = ref(false)
const page = ref(1)
const active = ref(-1)
const selected = ref<PickerChoice[]>([])
const { value, loading, error, reload } = useLoad(signal => client.request<Page<Game | User>>(props.kind === 'game'
  ? apiPath('/api/games', { name: search.value, page: page.value })
  : apiPath('/api/users', { search: search.value, page: page.value }), { signal }), () => `${page.value}:${search.value}`)
const choices = computed(() => value.value?.items.filter(item => !props.excluded?.some(id => same(id, item.id))
  && !selected.value.some(choice => same(choice.id, item.id))) ?? [])
watch(choices, () => { active.value = -1 })
function change(event: Event) {
  search.value = (event.target as HTMLInputElement).value
  if (props.kind !== 'users') emit('select', '')
  page.value = 1
  open.value = true
}
function select(item: Game | User) {
  const choice = { id: encodeId(item.id), label: 'name' in item ? item.name : item.userName }
  if (props.kind === 'users') {
    if (selected.value.some(row => row.id === choice.id)) return
    selected.value = [...selected.value, choice]
    emit('select', selected.value)
    search.value = ''
  } else {
    search.value = choice.label
    emit('select', choice.id)
  }
  page.value = 1
  input.value?.focus()
  open.value = false
  active.value = -1
}
function remove(id: string) {
  selected.value = selected.value.filter(choice => choice.id !== id)
  emit('select', selected.value)
  input.value?.focus()
  open.value = false
}
function move(step: number) {
  open.value = true
  if (!choices.value.length) return
  active.value = active.value < 0 && step < 0 ? choices.value.length - 1 : (active.value + step + choices.value.length) % choices.value.length
  void nextTick(() => document.getElementById(`${props.id}-${active.value}`)?.scrollIntoView({ block: 'nearest' }))
}
function key(event: KeyboardEvent) {
  if (event.key === 'ArrowDown' || event.key === 'ArrowUp') move(event.key === 'ArrowDown' ? 1 : -1)
  else if (event.key === 'Escape' && open.value) open.value = false
  else if (event.key === 'Enter' && open.value) {
    const choice = choices.value[active.value]
    if (choice) select(choice)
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
    <input :id="id" ref="input" :value="search" role="combobox" aria-autocomplete="list" autocomplete="off" :maxlength="kind === 'game' ? 200 : 256" :required="kind !== 'users'"
      :aria-expanded="open" :aria-controls="`${id}-options`" :aria-activedescendant="open && active >= 0 ? `${id}-${active}` : undefined"
      @input="change" @focus="open = true" @click="open = true" @keydown="key">
    <div v-show="open" class="user-options">
      <p v-if="loading" role="status">{{ t('loading') }}</p>
      <p v-else-if="error" role="alert">{{ errorText(error) }} <button type="button" @click="reload()">{{ t('tryAgain') }}</button></p>
      <p v-else-if="!choices.length" role="status">{{ t(kind === 'game' ? 'noGamesMatchTheseFilters' : 'noEligibleUsers') }}</p>
      <ul :id="`${id}-options`" class="clean-list" role="listbox" :aria-labelledby="`${id}-label`">
        <li v-for="(item, index) in choices" :id="`${id}-${index}`" :key="String(item.id)" role="option" class="identity"
          :aria-selected="active === index" @mousedown.prevent @click="select(item)">
          <template v-if="'name' in item">{{ item.name }}</template>
          <template v-else><ProtectedImage :file="item.profilePictureId" variant="avatar" :fallback="item.userName.slice(0, 1)" />{{ item.userName }}</template>
        </li>
      </ul>
      <div v-if="value && value.totalPages > 1" class="actions">
        <button type="button" :disabled="page === 1" @click="turn(-1)">{{ t('previous') }}</button>
        <button type="button" :disabled="page >= value.totalPages" @click="turn(1)">{{ t('next') }}</button>
      </div>
    </div>
    <ul v-if="selected.length" class="clean-list selected-users" :aria-label="t('selectedInvitees')">
      <li v-for="choice in selected" :key="choice.id">
        <button type="button" :aria-label="t('removeInvitee', { p1: choice.label })" @click="remove(choice.id)">{{ choice.label }} <span aria-hidden="true">×</span></button>
      </li>
    </ul>
  </div>
</template>

<style scoped>
.selected-users {display:flex;flex-wrap:wrap;gap:.4rem;margin-top:.5rem}
.selected-users li {min-width:0;max-width:100%}
.selected-users button {max-width:100%;white-space:normal;overflow-wrap:anywhere}
</style>
