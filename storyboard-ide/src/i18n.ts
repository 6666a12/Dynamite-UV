import zh from "./locales/zh-CN.json"
import en from "./locales/en.json"

const catalogs = { "zh-CN": zh, en } satisfies Record<string, Record<keyof typeof zh, string>>
export const languages = Object.entries(catalogs).map(([id, catalog]) => ({ id, name: catalog.languageName }))
export type Locale = keyof typeof catalogs
export type MessageKey = keyof typeof zh
export let locale: Locale = "zh-CN"
export function setLocale(next: unknown) {
  locale = typeof next === "string" && Object.hasOwn(catalogs, next) ? (next as Locale) : "zh-CN"
  return locale
}
export function msg(key: MessageKey, values?: Record<string, string | number>) {
  const text = catalogs[locale][key]
  if (!values) return text
  return text.replace(/\{(\w+)\}/g, (token, name) =>
    Object.hasOwn(values, name) ? String(values[name]) : token,
  )
}
