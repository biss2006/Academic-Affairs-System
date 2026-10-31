import { ref } from 'vue'
import { createI18n } from 'vue-i18n'
import enUS from './messages/en-US'
import zhCN from './messages/zh-CN'

export const supportedLocales = ['zh-CN', 'en-US'] as const
export type AppLocale = (typeof supportedLocales)[number]

const localeStorageKey = 'mingxu.locale'

function normalizeLocale(value?: string | null): AppLocale | undefined {
  if (!value) return undefined
  const normalized = value.replace('_', '-').toLowerCase()
  if (normalized === 'zh' || normalized.startsWith('zh-cn') || normalized.startsWith('zh-hans')) {
    return 'zh-CN'
  }
  if (normalized === 'en' || normalized.startsWith('en-')) return 'en-US'
  return undefined
}

function detectLocale(): AppLocale {
  const stored = normalizeLocale(localStorage.getItem(localeStorageKey))
  if (stored) return stored
  for (const language of navigator.languages ?? [navigator.language]) {
    const detected = normalizeLocale(language)
    if (detected) return detected
  }
  return 'zh-CN'
}

export const currentLocale = ref<AppLocale>(detectLocale())

export function getDisplayLocale(): AppLocale {
  return currentLocale.value
}

export const i18n = createI18n({
  legacy: false,
  locale: currentLocale.value,
  fallbackLocale: 'zh-CN',
  missingWarn: import.meta.env.DEV,
  fallbackWarn: import.meta.env.DEV,
  messages: {
    'zh-CN': zhCN,
    'en-US': enUS,
  },
})

export function setLocale(locale: AppLocale) {
  currentLocale.value = locale
  i18n.global.locale.value = locale
  localStorage.setItem(localeStorageKey, locale)
  document.documentElement.lang = locale
  window.dispatchEvent(new CustomEvent('mingxu-locale-changed', { detail: locale }))
}

export function translate(key: string, args?: Record<string, unknown>) {
  return args ? i18n.global.t(key, args) : i18n.global.t(key)
}

export function hasTranslation(key: string) {
  return i18n.global.te(key, currentLocale.value)
}

document.documentElement.lang = currentLocale.value
