<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ApiError } from '../api/client.ts'
import { allowedReturn } from '../router.ts'
import { authenticate, client, notice, signoutPending, takeReturn } from '../session.ts'
import { errorText } from '../state.ts'

const route = useRoute()
const router = useRouter()
const pending = ref(false)
const message = ref('')
const fieldErrors = ref<Record<string, string[]>>({})
const acknowledged = ref(false)
const values = reactive({ userName: '', email: '', password: '', token: '', newPassword: '', confirmation: '' })
const visible = reactive<Record<string, boolean>>({})
const errorHeading = ref<HTMLElement>()
let operation: AbortController | undefined
const kind = computed(() => route.path === '/register' ? 'register' : route.path === '/password/forgot' ? 'forgot' : route.path === '/password/reset' ? 'reset' : 'login')
const title = computed(() => ({ login: 'Увійти', register: 'Створити обліковий запис', forgot: 'Отримати код', reset: 'Змінити пароль' })[kind.value])
const caption = computed(() => ({ login: 'Кампанії, ігри та люди за столом.', register: 'Зберігайте історію ваших ігор.', forgot: 'Відновлення доступу', reset: 'Новий пароль' })[kind.value])
const fields = computed(() => {
  const userName = { key: 'userName', text: 'Ім’я користувача', type: 'text', autocomplete: 'username', max: 256 } as const
  const email = { key: 'email', text: 'Електронна пошта', type: 'email', autocomplete: 'email', max: 256 } as const
  const password = { key: 'password', text: 'Пароль', type: 'password', autocomplete: kind.value === 'login' ? 'current-password' : 'new-password', max: 128 } as const
  const newPassword = { ...password, key: 'newPassword', text: 'Новий пароль' } as const
  if (kind.value === 'login') return [userName, password]
  if (kind.value === 'register') return [userName, email, password]
  if (kind.value === 'forgot') return [email]
  return [email, { key: 'token', text: 'Код відновлення', type: 'text', autocomplete: 'one-time-code', max: undefined } as const, newPassword, { ...newPassword, key: 'confirmation', text: 'Повторіть пароль' } as const]
})
function clean() {
  operation?.abort()
  pending.value = false
  message.value = ''
  fieldErrors.value = {}
  acknowledged.value = false
  Object.assign(values, { userName: '', email: '', password: '', token: '', newPassword: '', confirmation: '' })
  Object.keys(visible).forEach(key => { delete visible[key] })
}
watch(kind, clean)
onBeforeUnmount(clean)
const errorsFor = (key: string) => Object.entries(fieldErrors.value).filter(([field]) => field.toLowerCase() === key.toLowerCase()).flatMap(([, messages]) => messages)
async function submit() {
  if (pending.value || signoutPending.value) return
  message.value = ''
  fieldErrors.value = {}
  if (kind.value === 'reset' && values.newPassword !== values.confirmation) {
    fieldErrors.value = { confirmation: ['Паролі мають збігатися.'] }
    await nextTick()
    document.getElementById('auth-confirmation')?.focus()
    return
  }
  const current = kind.value
  const request = new AbortController()
  operation = request
  pending.value = true
  try {
    if (current === 'login' || current === 'register') {
      await authenticate(current, { userName: values.userName, password: values.password, ...(current === 'register' ? { email: values.email } : {}) }, request.signal)
      await router.replace(takeReturn(allowedReturn))
    } else if (current === 'forgot') {
      await client.request('/api/auth/forgot-password', { method: 'POST', anonymous: true, body: { email: values.email }, signal: request.signal })
      if (!request.signal.aborted) acknowledged.value = true
    } else {
      await client.request('/api/auth/reset-password', { method: 'POST', anonymous: true, body: { email: values.email, token: values.token, newPassword: values.newPassword }, signal: request.signal })
      if (!request.signal.aborted) {
        notice.value = 'Пароль змінено. Увійдіть із новим паролем.'
        await router.replace('/login')
      }
    }
  } catch (error) {
    if (!request.signal.aborted) {
      if (error instanceof ApiError) fieldErrors.value = error.problem.errors ?? {}
      message.value = errorText(error)
      await nextTick()
      errorHeading.value?.focus()
    }
  } finally {
    if (operation === request) pending.value = false
  }
}
</script>

<template>
  <section class="auth-page">
    <header class="auth-intro">
      <RouterLink class="wordmark auth-wordmark" to="/login"><img src="/unrolld.svg" width="32" height="32" alt="">Unrolld</RouterLink>
      <h1>{{ caption }}</h1>
    </header>
    <div class="auth-card">
      <h2>{{ title }}</h2>
      <div v-if="acknowledged" class="auth-ack">
        <p role="status">Якщо обліковий запис може відновити доступ, ми надішлемо код на вказану адресу.</p>
        <RouterLink class="button primary" to="/password/reset">Ввести код</RouterLink>
      </div>
      <form v-else :aria-busy="pending" @submit.prevent="submit">
        <div v-if="message" ref="errorHeading" class="error-panel auth-error" role="alert" tabindex="-1">{{ message }}</div>
        <div v-for="field in fields" :key="field.key" class="auth-field">
          <label :for="`auth-${field.key}`">{{ field.text }}</label>
          <div class="auth-input-row">
            <input :id="`auth-${field.key}`" v-model="values[field.key]" :name="field.key" :type="visible[field.key] ? 'text' : field.type" :autocomplete="field.autocomplete" :maxlength="field.max" :minlength="field.type === 'password' ? 8 : undefined" :aria-invalid="errorsFor(field.key).length > 0 || undefined" :aria-describedby="errorsFor(field.key).length ? `error-${field.key}` : undefined" required>
            <button v-if="field.type === 'password'" class="password-toggle" type="button" :aria-label="`${visible[field.key] ? 'Приховати' : 'Показати'}: ${field.text}`" :aria-pressed="visible[field.key] ?? false" @click="visible[field.key] = !visible[field.key]">{{ visible[field.key] ? 'Приховати' : 'Показати' }}</button>
          </div>
          <small v-if="errorsFor(field.key).length" :id="`error-${field.key}`" role="alert">{{ errorsFor(field.key).join(' ') }}</small>
        </div>
        <p v-if="signoutPending" class="auth-pending" role="status">Завершуємо вихід на всіх пристроях…</p>
        <button class="primary auth-submit" type="submit" :disabled="pending || signoutPending">{{ pending ? 'Надсилання…' : title }}</button>
      </form>
      <nav class="auth-links" aria-label="Доступ до облікового запису">
        <template v-if="kind === 'login'"><RouterLink to="/password/forgot">Забули пароль?</RouterLink><RouterLink to="/register">Створити обліковий запис</RouterLink></template>
        <template v-else><RouterLink v-if="kind === 'reset'" to="/password/forgot">Отримати новий код</RouterLink><RouterLink v-if="kind === 'forgot' && !acknowledged" to="/password/reset">У мене вже є код</RouterLink><RouterLink to="/login">Повернутися до входу</RouterLink></template>
      </nav>
    </div>
  </section>
</template>
