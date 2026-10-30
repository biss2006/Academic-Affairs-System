import { currentLocale } from './index'

type DateInput = Date | string | number

function dateValue(value: DateInput) {
  return value instanceof Date ? value : new Date(value)
}

export function formatDate(value: DateInput, options?: Intl.DateTimeFormatOptions) {
  return new Intl.DateTimeFormat(currentLocale.value, options ?? { dateStyle: 'medium' })
    .format(dateValue(value))
}

export function formatDateTime(value: DateInput, options?: Intl.DateTimeFormatOptions) {
  return new Intl.DateTimeFormat(
    currentLocale.value,
    options ?? { dateStyle: 'medium', timeStyle: 'short' },
  ).format(dateValue(value))
}

export function formatNumber(value: number, options?: Intl.NumberFormatOptions) {
  return new Intl.NumberFormat(currentLocale.value, options).format(value)
}

export function formatPercent(value: number, options?: Intl.NumberFormatOptions) {
  return new Intl.NumberFormat(currentLocale.value, {
    style: 'percent',
    maximumFractionDigits: 2,
    ...options,
  }).format(value)
}

export function formatCurrency(
  value: number,
  currency = 'CNY',
  options?: Intl.NumberFormatOptions,
) {
  return new Intl.NumberFormat(currentLocale.value, {
    style: 'currency',
    currency,
    ...options,
  }).format(value)
}
