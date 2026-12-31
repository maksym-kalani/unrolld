export const registrationPasswordLength = { min: 8, max: 128 } as const

export function missingPasswordRequirements(password: string) {
  const requirements = [
    ['passwordNullCharacter', !password.includes('\0')],
    ['passwordLength', password.length >= registrationPasswordLength.min && password.length <= registrationPasswordLength.max],
    ['passwordUppercase', /[A-Z]/.test(password)],
    ['passwordLowercase', /[a-z]/.test(password)],
    ['passwordDigit', /[0-9]/.test(password)],
    ['passwordNonAlphanumeric', /[^A-Za-z0-9\u0000]/.test(password)],
  ] as const
  return requirements.filter(([, met]) => !met).map(([label]) => label)
}