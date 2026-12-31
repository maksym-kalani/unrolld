import { shallowRef } from 'vue'
import type { Id, RequestOptions } from './api/client.ts'

export type LinkDraft = { name: string; url: string }
export type PickerChoice = { id: string; label: string }
export type FieldValue = string | boolean | string[] | LinkDraft[] | PickerChoice[] | File | null
export type Values = Record<string, FieldValue>
export type Field = { name: string; label: string; type?: 'text' | 'password' | 'textarea' | 'select' | 'checkbox' | 'multi' | 'number' | 'date' | 'datetime-local' | 'url' | 'file' | 'links' | 'stars' | 'user' | 'users' | 'game'; excluded?: Id[]; visible?: (values: Values) => boolean; value?: FieldValue; required?: boolean; max?: number; min?: number; accept?: string; options?: { value: string; label: string }[] }
export type Command = {
  title: string; submit: string; cancel?: string; description?: string; logoId?: Id | null; fields?: Field[]; path: string | ((values: Values) => string);
  method: NonNullable<RequestOptions['method']>; body?: (values: Values) => unknown;
  refreshed?: (result?: unknown) => unknown; refreshedAfterClose?: (result: unknown) => unknown;
  reconcile?: () => boolean | Promise<boolean>; reconcileFor?: (values: Values) => () => boolean | Promise<boolean>;
}
export const action = shallowRef<Command>()
export const openCommand = (command: Command) => { action.value = command }
export const text = (values: Values, key: string) => String(values[key] ?? '')
export const options = (rows: string[], label: (text: string) => string = text => text) => rows.map(value => ({ value, label: label(value) }))
