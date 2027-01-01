import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute } from 'vue-router'
import { useAuthStore } from '../stores/auth'
import { navigationItemId, type NavigationItem, type NavigationGroup, type NavigationCategory } from './navigationItems'
import { useNavigationGroups } from './useNavigationGroups'

export function useAdminNavigation() {
  const route = useRoute()
  const auth = useAuthStore()
  const { t } = useI18n()
  const { availableNavigationGroups, allNavigationItems, defaultFavoriteIds, primaryRoleLabel, roles } = useNavigationGroups()

  const configuredFavoriteIds = computed(() => {
    const preference = auth.user?.navigationPreference
    return preference?.isCustomized
      ? preference.favoriteItemIds
      : defaultFavoriteIds.value
  })

  const favoriteItems = computed(() => {
    const byId = new Map(
      allNavigationItems.value.map((item) => [navigationItemId(item), item]),
    )
    return configuredFavoriteIds.value
      .map((id) => byId.get(id))
      .filter((item): item is NavigationItem => Boolean(item))
  })

  const navigationCategoryBlueprints = [
    { key: 'workspace', labelKey: 'navigation.workspace', groupKeys: ['overview', 'statistics'] },
    {
      key: 'curriculum',
      labelKey: 'navigation.coursesAndCurriculum',
      groupKeys: ['teaching-construction'],
    },
    {
      key: 'teaching',
      labelKey: 'navigation.teachingOperations',
      groupKeys: ['teaching-operation', 'experiments'],
    },
    {
      key: 'assessment',
      labelKey: 'navigation.examsAndGrades',
      groupKeys: ['teaching-assessment', 'examinations'],
    },
    {
      key: 'students',
      labelKey: 'navigation.studentAffairs',
      groupKeys: [
        'student-status',
        'student-development',
        'physical-health',
        'dormitory-management',
        'graduation',
      ],
    },
    { key: 'campus-services', labelKey: 'navigation.campusServices', groupKeys: ['campus-services'] },
    { key: 'system', labelKey: 'navigation.system', groupKeys: ['organization'] },
  ] as const

  const systemNavigationCategories = computed<NavigationCategory[]>(() => {
    const groupsByKey = new Map(
      availableNavigationGroups.value.map((group) => [group.key, group]),
    )
    return navigationCategoryBlueprints
      .map((category) => ({
        key: category.key,
        label: t(category.labelKey),
        groups: category.groupKeys
          .map((key) => groupsByKey.get(key))
          .filter((group): group is NavigationGroup => Boolean(group)),
      }))
      .filter((category) => category.groups.length > 0)
  })

  const navigationCategories = computed<NavigationCategory[]>(() => [
    ...(favoriteItems.value.length
      ? [{
          key: 'favorites',
          label: t('navigation.favorites'),
          groups: [{ key: 'favorites', label: t('navigation.favoriteFeatures'), items: favoriteItems.value }],
        }]
      : []),
    ...systemNavigationCategories.value,
  ])

  const activeCategoryKey = computed(
    () => systemNavigationCategories.value.find((category) =>
      category.groups.some((group) =>
        group.items.some((item) => item.path === route.path),
      ),
    )?.key ?? '',
  )

  const currentNavigationItem = computed(() =>
    allNavigationItems.value.find((item) => item.path === route.path),
  )

  const isCurrentFavorite = computed(() => {
    const item = currentNavigationItem.value
    return Boolean(item && configuredFavoriteIds.value.includes(navigationItemId(item)))
  })

  const workspaceLabel = computed(() => {
    if (roles.value.includes('SuperAdmin')) return t('navigation.systemWideAdministration')
    if (roles.value.includes('AcademicAdmin')) return t('navigation.universityAcademicAdministration')
    if (roles.value.includes('CollegeAdmin')) return t('navigation.collegeAcademicAdministration')
    if (roles.value.includes('DormitoryAdmin')) return t('navigation.dormitoryAdministration')
    if (roles.value.includes('StudentAffairsAdmin')) return t('navigation.studentAffairsAdministration')
    if (roles.value.includes('Counselor')) return t('navigation.counselorWorkspace')
    if (roles.value.includes('Teacher')) return t('navigation.teacherWorkspace')
    if (roles.value.includes('Student')) return t('navigation.studentWorkspace')
    return t('navigation.academicWorkspace')
  })

  const pageTitle = computed(() => {
    if (route.path === '/account') return t('shell.account')
    const matchedItem = allNavigationItems.value.find((item) => item.path === route.path)
    return matchedItem?.label ?? t('navigation.academicAdministration')
  })

  return {
    availableNavigationGroups, allNavigationItems, favoriteItems, primaryRoleLabel,
    navigationCategories, activeCategoryKey, currentNavigationItem, isCurrentFavorite,
    workspaceLabel, pageTitle,
  }
}
