export interface AppBranding {
  brandName: string
  institutionName: string
  productName: string
  shortName: string
  tagline: string
  description: string
}

export const branding: Readonly<AppBranding> = __APP_BRANDING__
