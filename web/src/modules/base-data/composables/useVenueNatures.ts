import { computed } from 'vue'
import { useI18n } from 'vue-i18n'

export const venueNatureValue = (value: unknown) => {
  if (typeof value === 'number') return value
  if (typeof value !== 'string') return 0
  const names: Record<string, number> = {
    GeneralClassroom: 1, Laboratory: 2, TrainingRoom: 4, ComputerLab: 8,
    LanguageLab: 16, SportsVenue: 32, ArtsVenue: 64,
  }
  return value.split(',').reduce((sum, name) => sum | (names[name.trim()] ?? 0), 0)
}

export function useVenueNatures() {
  const { t } = useI18n()
  const venueNatureOptions = computed(() => [
    { value: 1, label: t('baseData.generalRoom') },
    { value: 2, label: t('baseData.laboratory') },
    { value: 4, label: t('baseData.training') },
    { value: 8, label: t('baseData.computerLab') },
    { value: 16, label: t('baseData.languageLab') },
    { value: 32, label: t('baseData.sports') },
    { value: 64, label: t('baseData.arts') },
  ])

  function venueNatureLabel(value: unknown) {
    const mask = venueNatureValue(value)
    return venueNatureOptions.value
      .filter(item => (mask & item.value) !== 0)
      .map(item => item.label)
      .join(t('baseData.listSeparator')) || t('baseData.unset')
  }

  return { venueNatureOptions, venueNatureLabel }
}
