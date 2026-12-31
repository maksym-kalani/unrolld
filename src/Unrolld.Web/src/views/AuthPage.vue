<script setup lang="ts">
import { t } from '../i18n/index.ts'
import { computed, nextTick, onBeforeUnmount, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ApiError } from '../api/client.ts'
import { missingPasswordRequirements, registrationPasswordLength } from '../registrationPassword.ts'
import { allowedReturn } from '../router.ts'
import { authenticate, client, notice, sessionExpired, signoutPending, takeReturn } from '../session.ts'
import { errorText } from '../state.ts'

const route = useRoute()
const router = useRouter()
const pending = ref(false)
const message = ref('')
const fieldErrors = ref<Record<string, string[]>>({})
const acknowledged = ref(false)
const passwordAttempted = ref(false)
const values = reactive({ userName: '', email: '', password: '', token: '', newPassword: '', confirmation: '' })
const visible = reactive<Record<string, boolean>>({})
const errorHeading = ref<HTMLElement>()
let operation: AbortController | undefined
const kind = computed(() => route.path === '/register' ? 'register' : route.path === '/password/forgot' ? 'forgot' : route.path === '/password/reset' ? 'reset' : 'login')
const passwordRequirements = computed(() => kind.value === 'register' ? missingPasswordRequirements(values.password) : [])
const passwordRequirementLabels = computed(() => passwordRequirements.value.map(key => ({ key, text: t(key, registrationPasswordLength) })))
const passwordRequirementStatus = computed(() => passwordRequirementLabels.value.length
  ? `${t('missingPasswordRequirements')} ${passwordRequirementLabels.value.map(({ text }) => text).join('; ')}.`
  : t('passwordRequirementsMet'))
const showsPasswordRequirements = (key: string) => key === 'password' && passwordRequirements.value.length > 0
const title = computed(() => ({ login: t('signIn'), register: t('createAnAccount'), forgot: t('getACode'), reset: t('changePassword') })[kind.value])
const fields = computed(() => {
  const userName = { key: 'userName', text: t('username'), type: 'text', autocomplete: 'username', max: 256 } as const
  const email = { key: 'email', text: t('emailAddress'), type: 'email', autocomplete: 'email', max: 256 } as const
  const password = { key: 'password', text: t('password'), type: 'password', autocomplete: kind.value === 'login' ? 'current-password' : 'new-password', max: 128 } as const
  const newPassword = { ...password, key: 'newPassword', text: t('newPassword') } as const
  if (kind.value === 'login') return [userName, password]
  if (kind.value === 'register') return [userName, email, password]
  if (kind.value === 'forgot') return [email]
  return [email, { key: 'token', text: t('recoveryCode'), type: 'text', autocomplete: 'one-time-code', max: undefined } as const, newPassword, { ...newPassword, key: 'confirmation', text: t('confirmPassword') } as const]
})
function clean() {
  operation?.abort()
  pending.value = false
  message.value = ''
  fieldErrors.value = {}
  acknowledged.value = false
  passwordAttempted.value = false
  Object.assign(values, { userName: '', email: '', password: '', token: '', newPassword: '', confirmation: '' })
  Object.keys(visible).forEach(key => { delete visible[key] })
}
watch(kind, clean)
onBeforeUnmount(clean)
const errorsFor = (key: string) => Object.entries(fieldErrors.value).filter(([field]) => field.toLowerCase() === key.toLowerCase()).flatMap(([, messages]) => messages)
const descriptionsFor = (key: string) => [
  showsPasswordRequirements(key) ? 'registration-password-requirements' : '',
  errorsFor(key).length ? `error-${key}` : '',
].filter(Boolean).join(' ') || undefined
async function submit() {
  if (pending.value || signoutPending.value) return
  message.value = ''
  fieldErrors.value = {}
  if (passwordRequirements.value.length) {
    passwordAttempted.value = true
    await nextTick()
    document.getElementById('auth-password')?.focus()
    return
  }
  if (kind.value === 'reset' && values.newPassword !== values.confirmation) {
    fieldErrors.value = { confirmation: [t('thePasswordsMustMatch')] }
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
        notice.value = t('passwordChangedSignInWithYour')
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
    <RouterLink class="wordmark auth-wordmark" to="/login"><img src="/unrolld.svg" width="288" height="68" alt="Unrolld"></RouterLink>
    <div class="auth-card">
      <h1>{{ title }}</h1>
      <p v-if="kind === 'login' && sessionExpired" class="session-prompt" role="status">{{ t('signInAgain') }}</p>
      <div v-if="acknowledged" class="auth-ack">
        <p role="status">{{ t('recoveryCodeSent') }}</p>
        <RouterLink class="button primary" to="/password/reset">{{ t('enterCode') }}</RouterLink>
      </div>
      <form v-else :aria-busy="pending" @submit.prevent="submit">
        <div v-if="message" ref="errorHeading" class="error-panel auth-error" role="alert" tabindex="-1">{{ message }}</div>
        <div v-for="field in fields" :key="field.key" class="auth-field">
          <label :for="`auth-${field.key}`">{{ field.text }}</label>
          <div class="auth-input-row">
            <input :id="`auth-${field.key}`" v-model="values[field.key]" :name="field.key" :type="visible[field.key] ? 'text' : field.type" :autocomplete="field.autocomplete"
              :maxlength="kind === 'register' && field.key === 'password' ? undefined : field.max"
              :minlength="kind !== 'register' && field.type === 'password' ? registrationPasswordLength.min : undefined"
              :aria-invalid="errorsFor(field.key).length > 0 || (passwordAttempted && showsPasswordRequirements(field.key)) || undefined"
              :aria-controls="kind === 'register' && field.key === 'password' ? 'registration-password-status' : undefined"
              :aria-describedby="descriptionsFor(field.key)" required>
            <button v-if="field.type === 'password'" class="password-toggle" type="button" :aria-label="`${visible[field.key] ? t('hide') : t('show')}: ${field.text}`" :aria-pressed="visible[field.key] ?? false" @click="visible[field.key] = !visible[field.key]">{{ visible[field.key] ? t('hide') : t('show') }}</button>
          </div>
          <template v-if="kind === 'register' && field.key === 'password'">
            <div v-if="passwordRequirementLabels.length" id="registration-password-requirements" class="small">
              <p>{{ t('missingPasswordRequirements') }}</p>
              <ul><li v-for="{ key, text } in passwordRequirementLabels" :key="key">{{ text }}</li></ul>
            </div>
            <p id="registration-password-status" class="sr-only" role="status" aria-atomic="true">{{ passwordRequirementStatus }}</p>
          </template>
          <small v-if="errorsFor(field.key).length" :id="`error-${field.key}`" role="alert">{{ errorsFor(field.key).join(' ') }}</small>
        </div>
        <p v-if="signoutPending" class="auth-pending" role="status">{{ t('signingOutOnAllDevices') }}</p>
        <button class="primary auth-submit" type="submit" :disabled="pending || signoutPending">{{ pending ? t('sending') : title }}</button>
      </form>
      <nav class="auth-links" :aria-label="t('accountAccess')">
        <template v-if="kind === 'login'"><RouterLink to="/password/forgot">{{ t('forgotYourPassword') }}</RouterLink><RouterLink to="/register">{{ t('createAnAccount') }}</RouterLink></template>
        <template v-else><RouterLink v-if="kind === 'reset'" to="/password/forgot">{{ t('getANewCode') }}</RouterLink><RouterLink v-if="kind === 'forgot' && !acknowledged" to="/password/reset">{{ t('iAlreadyHaveACode') }}</RouterLink><RouterLink to="/login">{{ t('backToSignIn') }}</RouterLink></template>
      </nav>
    </div>
  </section>
</template>

<style scoped>
#registration-password-requirements {margin-top:.4rem}
#registration-password-requirements ul {margin:.2rem 0 0;padding-inline-start:1.25rem}
</style>
