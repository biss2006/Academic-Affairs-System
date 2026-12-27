import identityValues from './studentIdentityValues.json'
import { translate } from '../i18n'

type IdentityOptionGroup = keyof typeof identityValues

function options(group: IdentityOptionGroup) {
  return Object.entries(identityValues[group]).map(([code, value]) => ({
    value,
    labelKey: `identityOptions.${group}.${code}`,
  }))
}

export const defaultNationality = identityValues.nationality.CN
export const nationalityOptions = options('nationality')
export const ethnicityOptions = options('ethnicity')
export const politicalStatusOptions = options('politicalStatus')
export const specialTagOptions = options('specialTags')

export function isChineseNationality(nationality: unknown) {
  return nationality === defaultNationality
}

export function identityOptionLabel(group: IdentityOptionGroup, value: string) {
  const option = Object.entries(identityValues[group]).find(([, stored]) => stored === value)
  return option ? translate(`identityOptions.${group}.${option[0]}`) : value
}

export function splitSpecialTags(value: unknown) {
  return typeof value === 'string'
    ? value.split(/[,，;；、]/).map((item) => item.trim()).filter(Boolean)
    : []
}
