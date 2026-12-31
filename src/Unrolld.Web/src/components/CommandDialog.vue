<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed, nextTick, onScopeDispose, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { ApiError } from '../api/client.ts'
import { createWriteGate } from '../api/writeGate.ts'
import { action } from '../commands.ts'
import GameName from './GameName.vue'
import DirectoryPicker from './DirectoryPicker.vue'
import type { LinkDraft, Values } from '../commands.ts'
import { client, identity } from '../session.ts'
import { errorText } from '../state.ts'

const route = useRoute()
const dialog = ref<HTMLDialogElement>()
const summary = ref<HTMLElement>()
const values = ref<Values>({})
const fields = computed(() => action.value?.fields?.filter(field => !field.visible || field.visible(values.value)))
const missingSelection = computed(() => fields.value?.some(field => (field.type === 'user' || field.type === 'game') && !values.value[field.name]))
const pending = ref(false)
const unknown = ref(false)
const lockedKey = ref('')
const gate = createWriteGate()
const revision = ref(0)
const recovery = new Map<string, () => boolean | Promise<boolean>>()
const busyElsewhere = computed(() => { void revision.value; return gate.pending(lockedKey.value) })
const error = ref('')
const errors = ref<Record<string, string[]>>({})
const previews = ref<Record<string, string>>({})
let invoker: HTMLElement | null = null
function fieldError(name: string) { return Object.entries(errors.value).filter(([key]) => key.toLowerCase() === name.toLowerCase()).flatMap(([, messages]) => messages).join(' ') }
function close() { dialog.value?.close(); action.value = undefined }
function onClose() { if (!action.value && invoker?.isConnected) invoker.focus(); invoker = null }
function cancel(event: Event) { event.preventDefault(); if (!pending.value) close() }
function clearPreview(name: string) {
  if (previews.value[name]) URL.revokeObjectURL(previews.value[name])
  delete previews.value[name]
}
function clearPreviews() { Object.keys(previews.value).forEach(clearPreview) }
onScopeDispose(clearPreviews)
function file(event: Event, name: string) {
  clearPreview(name)
  const chosen = (event.target as HTMLInputElement).files?.item(0) ?? null
  values.value[name] = chosen
  if (chosen && chosen.size <= 10485760 && ['image/jpeg', 'image/png', 'image/webp'].includes(chosen.type)) previews.value[name] = URL.createObjectURL(chosen)
}
function links(name: string) { return values.value[name] as LinkDraft[] }
function moveLink(name: string, index: number, next: number) {
  const rows = links(name)
  if (next >= 0 && next < rows.length) {
    const row = rows.splice(index, 1)[0]
    rows.splice(next, 0, row)
  }
}
watch(action, async next => {
  clearPreviews()
  if (!next) { dialog.value?.close(); values.value = {}; errors.value = {}; error.value = ''; return }
  invoker = document.activeElement instanceof HTMLElement ? document.activeElement : null
  pending.value = false
  lockedKey.value = typeof next.path === 'string' ? `${next.method} ${next.path}` : ''
  unknown.value = gate.blocked(lockedKey.value)
  error.value = ''
  errors.value = {}
  values.value = Object.fromEntries((next.fields ?? []).map(field => [field.name, field.value ?? (field.type === 'checkbox' ? false : field.type === 'multi' ? [] : '')]))
  await nextTick()
  if (action.value === next && dialog.value && !dialog.value.open) dialog.value.showModal()
})
watch(identity, () => { gate.clear(); recovery.clear(); revision.value++; close() })
watch(() => route.path, close)
async function submit() {
  const current = action.value
  if (!current || pending.value || unknown.value || missingSelection.value) return
  pending.value = true
  error.value = ''
  errors.value = {}
  const epoch = identity.value
  let key = ''
  let finish: (() => void) | undefined
  let reconcileWrite: (() => boolean | Promise<boolean>) | undefined
  try {
    const path = typeof current.path === 'string' ? current.path : current.path(values.value)
    key = `${current.method} ${path}`
    lockedKey.value = key
    if (gate.blocked(key)) { unknown.value = true; return }
    const body = current.body?.(values.value)
    reconcileWrite = current.reconcileFor?.(values.value) ?? current.reconcile
    finish = gate.begin(key)
    if (!finish) return
    revision.value++
    const result = await client.request<unknown>(path, { method: current.method, body })
    if (epoch !== identity.value) return
    if (action.value === current) {
      close()
      await current.refreshed?.(result)
    } else if (current.refreshedAfterClose) {
      await current.refreshedAfterClose(result)
    } else if (reconcileWrite) {
      gate.hold(key)
      recovery.set(key, reconcileWrite)
      if (lockedKey.value === key) unknown.value = true
    }
  } catch (failure) {
    const uncertain = failure instanceof ApiError && (failure.unknownOutcome || failure.status === 409)
    if (key && uncertain && epoch === identity.value) {
      gate.hold(key)
      if (reconcileWrite) recovery.set(key, reconcileWrite)
      if (lockedKey.value === key) unknown.value = true
    }
    if (action.value !== current) return
    error.value = errorText(failure)
    if (failure instanceof ApiError) {
      errors.value = failure.problem.errors ?? {}
      lockedKey.value = key
      unknown.value = uncertain
    }
    await nextTick()
    summary.value?.focus()
  } finally {
    if (finish) { finish(); revision.value++ }
    if (action.value === current) pending.value = false
  }
}
async function reconcile() {
  const current = action.value
  const key = lockedKey.value
  const confirm = recovery.get(key) ?? current?.reconcile
  if (!confirm || pending.value) return
  pending.value = true
  try {
    if (await gate.reconcile(key, confirm)) {
      recovery.delete(key)
      if (action.value === current) close()
    } else if (action.value === current) error.value = t('couldNotVerifyTheChangesRefresh')
  } finally { if (action.value === current) pending.value = false }
}
</script>

<template>
  <dialog ref="dialog" class="task-dialog" aria-labelledby="command-title" @cancel="cancel" @close="onClose">
    <form v-if="action" class="dialog-body" :aria-busy="pending" @submit.prevent="submit">
      <h2 id="command-title">{{ action.title }}</h2>
      <p v-if="action.description"><GameName v-if="action.logoId" :name="action.description" :logo="action.logoId" /><template v-else>{{ action.description }}</template></p>
      <div v-if="error || unknown" ref="summary" class="error-panel" role="alert" tabindex="-1">{{ error }} <p v-if="unknown">{{ t('checkTheCurrentStateBeforeYou') }}</p></div>
      <div v-for="field in fields" :key="field.name" class="auth-field">
        <fieldset v-if="field.type === 'stars'" class="star-picker">
          <legend>{{ field.label }}</legend>
          <label v-for="star in 5" :key="star">
            <input v-model="values[field.name]" type="radio" class="sr-only" :name="field.name" :value="String(star)" :aria-label="`${star} / 5`" required>
            <span aria-hidden="true">{{ star <= Number(values[field.name]) ? '★' : '☆' }}</span>
          </label>
        </fieldset>
        <label v-else-if="field.type === 'checkbox'" class="switch-line"><input v-model="values[field.name]" type="checkbox" role="switch"> {{ field.label }}</label>
        <fieldset v-else-if="field.type === 'links'" class="link-editor">
          <legend>{{ field.label }}</legend>
          <div v-for="(item, index) in links(field.name)" :key="index" class="link-row">
            <label>{{ t('linkName') }} {{ index + 1 }}<input v-model="item.name" maxlength="200"></label>
            <label>{{ t('linkAddress') }} {{ index + 1 }}<input v-model="item.url" type="text" inputmode="url" maxlength="2000"></label>
            <div class="actions task-actions"><button type="button" :aria-label="t('moveLinkUp', { p1: index + 1 })" :disabled="index === 0" @click="moveLink(field.name,index,index - 1)">{{ t('up') }}</button><button type="button" :aria-label="t('moveLinkDown', { p1: index + 1 })" :disabled="index === links(field.name).length - 1" @click="moveLink(field.name,index,index + 1)">{{ t('down') }}</button><button type="button" :aria-label="t('removeLink', { p1: index + 1 })" @click="links(field.name).splice(index,1)">{{ t('remove') }}</button></div>
          </div>
          <button v-if="links(field.name).length < (field.max ?? Infinity)" type="button" @click="links(field.name).push({ name: '', url: '' })">{{ t('addLink') }}</button>
        </fieldset>
        <fieldset v-else-if="field.type === 'multi'" class="weekday-options">
          <legend>{{ field.label }}</legend>
          <label v-for="option in field.options" :key="option.value"><input v-model="values[field.name]" type="checkbox" :value="option.value"><span>{{ option.label }}</span></label>
        </fieldset>
        <template v-else>
          <label :id="`command-${field.name}-label`" :for="`command-${field.name}`">{{ field.label }}</label>
          <DirectoryPicker v-if="field.type === 'user' || field.type === 'users' || field.type === 'game'" :id="`command-${field.name}`" :kind="field.type" :excluded="field.excluded" @select="values[field.name] = $event" />
          <textarea v-else-if="field.type === 'textarea'" :id="`command-${field.name}`" :value="String(values[field.name] ?? '')" @input="values[field.name] = ($event.target as HTMLTextAreaElement).value" :required="field.required" :maxlength="field.max" :aria-invalid="!!fieldError(field.name) || undefined" :aria-describedby="fieldError(field.name) ? `command-error-${field.name}` : undefined" />
          <select v-else-if="field.type === 'select'" :id="`command-${field.name}`" :value="String(values[field.name] ?? '')" :required="field.required" @change="values[field.name] = ($event.target as HTMLSelectElement).value"><option v-for="option in field.options" :key="option.value" :value="option.value">{{ option.label }}</option></select>
          <input v-else-if="field.type === 'file'" :id="`command-${field.name}`" type="file" :accept="field.accept" :required="field.required" @change="file($event, field.name)">
          <input v-else :id="`command-${field.name}`" v-model="values[field.name]" :type="field.type ?? 'text'" :required="field.required" :maxlength="field.type === 'number' ? undefined : field.max" :min="field.min" :max="field.type === 'number' ? field.max : undefined" :aria-invalid="!!fieldError(field.name) || undefined" :aria-describedby="fieldError(field.name) ? `command-error-${field.name}` : undefined">
          <img v-if="field.type === 'file' && previews[field.name]" class="file-preview" :src="previews[field.name]" :alt="`${field.label}: ${t('previewOfTheSelectedImage')}`" @error="clearPreview(field.name)">
        </template>
        <small v-if="fieldError(field.name)" :id="`command-error-${field.name}`" role="alert">{{ fieldError(field.name) }}</small>
      </div>
      <div class="dialog-actions">
        <button v-if="action.cancel" type="button" autofocus :disabled="pending" @click="close">{{ action.cancel }}</button>
        <button v-if="unknown" class="primary" type="button" :disabled="pending" @click="reconcile">{{ t('refreshData') }}</button>
        <button v-else class="primary" type="submit" :disabled="pending || busyElsewhere || missingSelection">{{ pending || busyElsewhere ? t('sending') : action.submit }}</button>
        <button v-if="!action.cancel" type="button" :disabled="pending" @click="close">{{ t('close') }}</button>
      </div>
    </form>
  </dialog>
</template>
