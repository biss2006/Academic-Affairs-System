import { ref } from 'vue'
import { createI18n } from 'vue-i18n'
import enComponents from 'element-plus/es/locale/lang/en'
import zhComponents from 'element-plus/es/locale/lang/zh-cn'
import enUS from './messages/en-US'
import zhCN from './messages/zh-CN'

const defaultLocale = 'zh-CN'
export const localeSettings = {
  'zh-CN': { labelKey: 'locale.zhCN', messages: zhCN, components: zhComponents },
  'en-US': { labelKey: 'locale.enUS', messages: enUS, components: enComponents },
}
export type AppLocale = keyof typeof localeSettings
export const supportedLocales: readonly AppLocale[] = Object.keys(localeSettings) as AppLocale[]

const localeStorageKey = 'mingxu.locale'

function normalizeLocale(value?: string | null): AppLocale | undefined {
  if (!value) return undefined
  const normalized = value.trim().replaceAll('_', '-').toLowerCase()
  const exact = supportedLocales.find(locale => locale.toLowerCase() === normalized)
  if (exact) return exact
  const language = normalized.split('-')[0]
  return supportedLocales.find(locale => locale.toLowerCase().split('-')[0] === language)
}

function detectLocale(): AppLocale {
  const stored = normalizeLocale(localStorage.getItem(localeStorageKey))
  if (stored) return stored
  for (const language of navigator.languages ?? [navigator.language]) {
    const detected = normalizeLocale(language)
    if (detected) return detected
  }
  return defaultLocale
}

export const currentLocale = ref<AppLocale>(detectLocale())

export function getDisplayLocale(): AppLocale {
  return currentLocale.value
}

export const i18n = createI18n({
  legacy: false,
  locale: currentLocale.value,
  fallbackLocale: defaultLocale,
  missingWarn: import.meta.env.DEV,
  fallbackWarn: import.meta.env.DEV,
  messages: Object.fromEntries(supportedLocales.map(locale => [locale, localeSettings[locale].messages])),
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
