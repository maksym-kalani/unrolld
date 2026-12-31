import assert from 'node:assert/strict'
import test from 'node:test'
import { missingPasswordRequirements } from '../src/registrationPassword.ts'

test('registration reports exactly the missing requirements as the password changes', () => {
  assert.deepEqual(missingPasswordRequirements(''), ['passwordLength', 'passwordUppercase', 'passwordLowercase', 'passwordDigit', 'passwordNonAlphanumeric'])
  assert.deepEqual(missingPasswordRequirements('abcdefg'), ['passwordLength', 'passwordUppercase', 'passwordDigit', 'passwordNonAlphanumeric'])
  assert.deepEqual(missingPasswordRequirements('abcdefgh'), ['passwordUppercase', 'passwordDigit', 'passwordNonAlphanumeric'])
  assert.deepEqual(missingPasswordRequirements('Abcdefg1'), ['passwordNonAlphanumeric'])
  assert.deepEqual(missingPasswordRequirements('ABCDEF1!'), ['passwordLowercase'])
  assert.deepEqual(missingPasswordRequirements('Abcdef1!'), [])
})

test('registration hints honor the inclusive length bounds', () => {
  assert.deepEqual(missingPasswordRequirements('Aa1!' + 'x'.repeat(3)), ['passwordLength'])
  assert.deepEqual(missingPasswordRequirements('Aa1!' + 'x'.repeat(4)), [])
  assert.deepEqual(missingPasswordRequirements('Aa1!' + 'x'.repeat(124)), [])
  assert.deepEqual(missingPasswordRequirements('Aa1!' + 'x'.repeat(125)), ['passwordLength'])
})

test('registration hints use the server character classes', () => {
  assert.deepEqual(missingPasswordRequirements('Її١абвгд'), ['passwordUppercase', 'passwordLowercase', 'passwordDigit'])
  assert.deepEqual(missingPasswordRequirements('Abcdefg1ї'), [])
})

test('registration reports a null character even when every other requirement is met', () => {
  assert.deepEqual(missingPasswordRequirements('Abcdef1!\u0000'), ['passwordNullCharacter'])
  assert.deepEqual(missingPasswordRequirements('Abcdefg1\u0000'), ['passwordNullCharacter', 'passwordNonAlphanumeric'])
})
