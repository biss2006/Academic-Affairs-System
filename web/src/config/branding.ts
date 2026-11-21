import { reactive } from 'vue'

export interface AppBranding {
  brandName: string
  institutionName: string
  productName: string
  shortName: string
  tagline: string
  description: string
}

export const branding: AppBranding = reactive({ ...__APP_BRANDING__ })

export async function refreshBranding() {
  const base = import.meta.env.VITE_API_BASE_URL ?? '/api'
  const response = await fetch(`${base.replace(/\/$/, '')}/business-settings/branding`, { cache: 'no-store' })
  if (!response.ok) throw new Error('Unable to load branding')
  Object.assign(branding, await response.json() as AppBranding)
  document.title = branding.productName
  document.querySelector('meta[name="description"]')?.setAttribute('content', branding.description)
}
