import { branding } from '../config/branding'
import { getDisplayLocale, translate } from '../i18n'

export interface SmartGreeting {
  title: string
  subtitle: string
  label: string
}

const dailySubtitleKeys = [
  'greeting.daily.clearPlans',
  'greeting.daily.organizedStart',
  'greeting.daily.visibleProgress',
] as const

function lunarFestival(date: Date) {
  try {
    const parts = new Intl.DateTimeFormat('zh-CN-u-ca-chinese', {
      month: 'long',
      day: 'numeric',
    }).formatToParts(date)
    const month = parts.find((part) => part.type === 'month')?.value ?? ''
    const day = parts.find((part) => part.type === 'day')?.value ?? ''

    if (month === '正月' && ['1', '2', '3'].includes(day)) return 'greeting.festivals.springFestival'
    if (month === '正月' && day === '15') return 'greeting.festivals.lanternFestival'
    if (month === '五月' && day === '5') return 'greeting.festivals.dragonBoatFestival'
    if (month === '八月' && day === '15') return 'greeting.festivals.midAutumnFestival'
  } catch {
    // 少数精简 WebView 不支持中国农历日历，继续使用公历与时段问候。
  }
  return ''
}

function festivalGreeting(date: Date) {
  const month = date.getMonth() + 1
  const day = date.getDate()
  const lunar = lunarFestival(date)
  if (lunar) return lunar
  if (month === 1 && day === 1) return 'greeting.festivals.newYear'
  if (month === 5 && day >= 1 && day <= 5) return 'greeting.festivals.labourDay'
  if (month === 9 && day === 10) return 'greeting.festivals.teachersDay'
  if (month === 10 && day >= 1 && day <= 7) return 'greeting.festivals.nationalDay'
  return ''
}

function timeGreeting(date: Date) {
  const hour = date.getHours()
  if (hour < 5) return 'greeting.times.night'
  if (hour < 11) return 'greeting.times.morning'
  if (hour < 14) return 'greeting.times.noon'
  if (hour < 18) return 'greeting.times.afternoon'
  return 'greeting.times.evening'
}

export function getSmartGreeting(
  date = new Date(),
  displayName?: string | null,
): SmartGreeting {
  const locale = getDisplayLocale()
  const greeting = translate(festivalGreeting(date) || timeGreeting(date))
  const name = displayName?.trim()
  const index = Math.abs(date.getFullYear() * 372 + date.getMonth() * 31 + date.getDate())
    % dailySubtitleKeys.length
  const weekday = new Intl.DateTimeFormat(locale, { weekday: 'long' }).format(date)
  const formattedDate = new Intl.DateTimeFormat(locale, { month: 'long', day: 'numeric' }).format(date)

  return {
    title: name
      ? translate('greeting.named', { name, greeting })
      : translate('greeting.welcome', { greeting, brand: branding.shortName }),
    subtitle: date.getDay() === 0 || date.getDay() === 6
      ? translate('greeting.weekend')
      : translate(dailySubtitleKeys[index]!),
    label: translate('greeting.dateLabel', { date: formattedDate, weekday }),
  }
}
