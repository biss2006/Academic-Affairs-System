<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import { Bell, Operation } from '@element-plus/icons-vue'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import { branding } from '../config/branding'
import { useAuthStore } from '../stores/auth'
import { usePluginStore } from '../stores/plugins'
import {
  currentLocale,
  setLocale,
  supportedLocales,
  type AppLocale,
} from '../i18n'
import { localizeNavigationLabel } from '../i18n/navigation'

const { t, te } = useI18n()

const localeOptions = computed(() => supportedLocales.map((value) => ({
  value,
  label: value === 'zh-CN' ? t('locale.zhCN') : t('locale.enUS'),
})))

function changeLocale(value: AppLocale) {
  setLocale(value)
}

const unreadNotifCount = ref(0)

async function pollUnread() {
  try {
    const { data } = await http.get('/notifications/unread-count')
    unreadNotifCount.value = data.count
  } catch (_) { /* ignore */ }
}

interface NavigationItem {
  id?: string
  path: string
  label: string
}

interface NavigationGroup {
  key: string
  label: string
  direct?: boolean
  items: NavigationItem[]
}

interface NavigationCategory {
  key: string
  label: string
  groups: NavigationGroup[]
}

const stableNavigationIds: Record<string, string> = {
  '/dashboard': 'dashboard',
  '/academic-calendar': 'academic-calendar',
  '/statistics': 'statistics',
  '/experiments': 'experiments',
  '/experiment-grades': 'experiment-grades',
  '/base-data/organization': 'base-data.organization',
  '/base-data/terms': 'base-data.terms',
  '/base-data/facilities': 'base-data.facilities',
  '/teachers': 'teachers',
  '/students': 'students',
  '/users': 'users',
  '/plugins': 'plugins',
  '/operations': 'operations',
  '/business-settings': 'business-settings',
  '/licenses': 'licenses',
  '/data-quality': 'data-quality',
  '/base-data/course-categories': 'base-data.course-categories',
  '/courses': 'courses',
  '/teaching-preferences': 'teaching-preferences',
  '/curriculum': 'curriculum',
  '/course-equivalency-rules': 'course-equivalency-rules',
  '/my-curriculum': 'my-curriculum',
  '/teaching-tasks': 'teaching-tasks',
  '/schedules': 'schedules',
  '/my-timetable': 'my-timetable',
  '/free-classrooms': 'free-classrooms',
  '/venue-displays': 'venue-displays',
  '/class-timetable': 'class-timetable',
  '/classroom-reservations': 'classroom-reservations',
  '/campus-registrations': 'campus-registrations',
  '/campus-wallets': 'campus-wallets',
  '/tuition': 'tuition',
  '/classroom-repairs': 'classroom-repairs',
  '/dormitory-services': 'dormitory-services',
  '/dormitory-overview': 'dormitory-overview',
  '/dormitory-buildings': 'dormitory-buildings',
  '/dormitory-allocation': 'dormitory-allocation',
  '/dormitory-applications': 'dormitory-applications',
  '/dormitory-hygiene-scores': 'dormitory-hygiene-scores',
  '/course-selections': 'course-selections',
  '/course-enrollments': 'course-enrollments',
  '/teacher-attendance': 'teacher-attendance',
  '/teaching-monitoring': 'teaching-monitoring',
  '/my-attendance': 'my-attendance',
  '/evaluations': 'evaluations',
  '/teacher-roster': 'teacher-roster',
  '/grades': 'grades',
  '/academic-overview': 'academic-overview',
  '/grade-analytics': 'grade-analytics',
  '/event-analytics': 'event-analytics',
  '/other-exams': 'other-exams',
  '/exams': 'exams',
  '/makeup-exams': 'makeup-exams',
  '/physical-fitness': 'physical-fitness',
  '/comprehensive-assessments': 'comprehensive-assessments',
  '/my-profile': 'my-profile',
  '/student-status-changes': 'student-status-changes',
  '/student-disciplines': 'student-disciplines',
  '/official-documents': 'official-documents',
  '/approvals': 'approvals',
  '/warnings': 'warnings',
  '/academic-planning': 'academic-planning',
  '/graduation-audits': 'graduation-audits',
  '/graduation-theses': 'graduation-theses',
  '/degree-awards': 'degree-awards',
  '/graduation-clearance': 'graduation-clearance',
}

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()
const plugins = usePluginStore()
const mobileMenu = ref(false)
const favoritesDialog = ref(false)
const savingFavorites = ref(false)
const draftFavoriteIds = ref<string[]>([])
const draggedFavoriteId = ref('')
const favoriteLimit = 12

const roles = computed(() => auth.user?.roles ?? [])
const primaryRoleLabel = computed(() => {
  const role = roles.value[0]
  if (!role) return t('shell.staffFallback')
  const key = `auth.account.role.${role}`
  return te(key) ? t(key) : role
})
const isStudent = computed(() => roles.value.includes('Student'))
const isTeacher = computed(() => roles.value.includes('Teacher'))
const isTeachingAdmin = computed(() =>
  roles.value.some((role) => ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'].includes(role)),
)
const isTimetableManager = computed(() =>
  roles.value.some((role) =>
    ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader'].includes(role),
  ),
)

const isStatisticsViewer = computed(() =>
  roles.value.some((role) =>
    ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader'].includes(role),
  ),
)

const canUseExperiments = computed(() =>
  hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student']),
)

function hasAnyRole(allowedRoles: string[]) {
  return roles.value.some((role) => allowedRoles.includes(role))
}

function whenVisible(visible: boolean, item: NavigationItem) {
  return visible ? [item] : []
}

function isNavigationItemEnabled(item: NavigationItem) {
  const owner = plugins.items.find((plugin) =>
    plugin.navigationPaths.includes(item.path),
  )
  return !owner || owner.isEnabled
}

function navigationItemId(item: NavigationItem) {
  return item.id ?? stableNavigationIds[item.path]
    ?? item.path.replace(/^\//, '').replaceAll('/', '.')
}

const availableNavigationGroups = computed<NavigationGroup[]>(() => [
  {
    key: 'overview',
    label: '教务总览',
    items: [
      { path: '/dashboard', label: '教务总览' },
      { path: '/academic-calendar', label: '学期校历与日程' },
    ],
  },
  ...(isStatisticsViewer.value
    ? [{
        key: 'statistics',
        label: '统计报表',
        direct: true,
        items: [{ path: '/statistics', label: '统计报表' }],
      } as NavigationGroup]
    : []),
  ...(canUseExperiments.value
    ? [{
        key: 'experiments',
        label: isStudent.value ? '我的实验' : '实验管理',
        items: [
          {
            path: '/experiments',
            label: isStudent.value ? '实验安排' : '项目与场次',
          },
          {
            path: '/experiment-grades',
            label: '实验成绩',
          },
        ],
      } as NavigationGroup]
    : []),
  {
    key: 'organization',
    label: '组织与权限',
    items: [
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin']),
        { path: '/base-data/organization', label: '组织机构' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin']),
        { path: '/base-data/terms', label: '学年学期' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin']),
        { path: '/base-data/facilities', label: '教学场所' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor']),
        { path: '/teachers', label: '教师档案' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor']),
        { path: '/students', label: '学生档案' },
      ),
      ...whenVisible(auth.hasPermission('identity.users.manage'), { path: '/users', label: '用户与权限' }),
      ...whenVisible(auth.hasPermission('system.plugins.manage'), { path: '/plugins', label: '插件中心' }),
      ...whenVisible(auth.hasPermission('system.operations.view'), { path: '/operations', label: '运维与审计' }),
      ...whenVisible(roles.value.includes('SuperAdmin'), { path: '/business-settings', label: '业务设置' }),
      ...whenVisible(roles.value.includes('SuperAdmin'), { path: '/licenses', label: '系统授权' }),
      ...whenVisible(isTeachingAdmin.value, { path: '/data-quality', label: '导入与数据质量' }),
    ],
  },
  {
    key: 'teaching-construction',
    label: '教学建设',
    items: [
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin']),
        { path: '/base-data/course-categories', label: '课程分类' },
      ),
      { path: '/courses', label: '课程库' },
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher']),
        {
          path: '/teaching-preferences',
          label: isTeacher.value ? '授课科目申报' : '授课资格审核',
        },
      ),
      ...whenVisible(isTeachingAdmin.value, { path: '/curriculum', label: '培养方案' }),
      ...whenVisible(isTeachingAdmin.value, { path: '/course-equivalency-rules', label: '等价课程规则' }),
      ...whenVisible(isStudent.value, { path: '/my-curriculum', label: '我的培养方案' }),
      ...whenVisible(isTeachingAdmin.value, { path: '/teaching-tasks', label: '教学任务' }),
    ],
  },
  {
    key: 'teaching-operation',
    label: '教学运行',
    items: [
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin']),
        { path: '/schedules', label: '排课与课表' },
      ),
      ...whenVisible(isStudent.value || isTeacher.value, { path: '/my-timetable', label: isTeacher.value ? '我的授课课表' : '我的课表' }),
      ...whenVisible(isStudent.value, { path: '/free-classrooms', label: '空闲教室' }),
      ...whenVisible(hasAnyRole(['SuperAdmin', 'AcademicAdmin']), { path: '/venue-displays', label: '场地信息展牌' }),
      {
        path: '/class-timetable',
        label: isTimetableManager.value ? '课表查询中心' : '班级课表查询',
      },
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student']),
        {
          path: '/course-selections',
          label: isTeachingAdmin.value ? '选课管理' : '学生选课',
        },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin']),
        { path: '/course-enrollments', label: '修读课程管理' },
      ),
    ],
  },
  {
    key: 'campus-services',
    label: '校园服务',
    items: [
      {
        path: '/classroom-reservations',
        label: hasAnyRole(['CollegeAdmin']) ? '教室借用审核' : '教室借用',
      },
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student']),
        { path: '/campus-registrations', label: isStudent.value ? '校园报名与缴费' : '校园支付与报名' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin']),
        { path: '/campus-wallets', label: '学生余额管理' },
      ),
      ...whenVisible(hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'Student']), { path: '/tuition', label: isStudent.value ? '我的学费' : '学费管理' }),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'MaintenanceAdmin', 'MaintenanceStaff']),
        { path: '/classroom-repairs', label: '教室报修与维修' },
      ),
    ],
  },
  {
    key: 'dormitory-management',
    label: isStudent.value ? '住宿服务' : '宿舍管理',
    items: [
      ...whenVisible(isStudent.value, { path: '/dormitory-services', label: '我的住宿服务' }),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor']),
        { path: '/dormitory-overview', label: '宿舍数据总览' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor']),
        { path: '/dormitory-buildings', label: '楼栋与床位管理' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin']),
        { path: '/dormitory-allocation', label: '宿舍分配与调宿' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor']),
        { path: '/dormitory-applications', label: '住宿申请审批' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor']),
        { path: '/dormitory-hygiene-scores', label: '宿舍卫生成绩' },
      ),
    ],
  },
  {
    key: 'teaching-assessment',
    label: '教学考核',
    items: [
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader']),
        { path: '/teaching-monitoring', label: '教学监测' },
      ),
      ...whenVisible(isTeacher.value || isTeachingAdmin.value || hasAnyRole(['Counselor']), { path: '/teacher-attendance', label: '教学点名' }),
      ...whenVisible(isStudent.value, { path: '/my-attendance', label: '我的考勤' }),
      {
        path: '/evaluations',
        label: isStudent.value ? '学生评教' : isTeacher.value ? '评教结果' : '教学评价',
      },
      ...whenVisible(isTeacher.value || hasAnyRole(['SuperAdmin']), { path: '/teacher-roster', label: '选课名单' }),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student', 'Counselor']),
        { path: '/grades', label: isStudent.value ? '本学期成绩' : isTeacher.value ? '成绩录入' : '成绩管理' },
      ),
      ...whenVisible(
        isStudent.value,
        { path: '/academic-overview', label: '学业成绩总览' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader', 'Teacher']),
        { path: '/grade-analytics', label: isTeacher.value ? '教学班成绩分析' : '成绩分析中心' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader']),
        { path: '/event-analytics', label: '运行数据分析' },
      ),
    ],
  },
  {
    key: 'examinations',
    label: '考试管理',
    items: [
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'Student']),
        { path: '/other-exams', label: '其他考试成绩' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'Teacher', 'Student']),
        {
          path: '/exams',
          label: isStudent.value ? '我的考试' : isTeacher.value ? '我的监考' : '考试管理',
        },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'Teacher', 'Student']),
        {
          path: '/makeup-exams',
          label: isStudent.value ? '我的补考' : isTeacher.value ? '补考监考' : '补考安排',
        },
      ),
    ],
  },
  {
    key: 'physical-health',
    label: '体育健康',
    items: [
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'PhysicalEducationAdmin', 'CollegeAdmin', 'Counselor', 'Student']),
        { path: '/physical-fitness', label: isStudent.value ? '我的体测' : '体测管理' },
      ),
    ],
  },
  {
    key: 'student-development',
    label: '学生发展',
    items: [
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'CollegeAdmin', 'Counselor']),
        { path: '/student-disciplines', label: '处分管理' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'CollegeAdmin', 'Counselor', 'Leader', 'Student']),
        { path: '/comprehensive-assessments', label: isStudent.value ? '我的综合测评' : '综合测评' },
      ),
    ],
  },
  {
    key: 'student-status',
    label: '学籍与服务',
    items: [
      ...whenVisible(
        isStudent.value,
        { path: '/my-profile', label: '个人信息' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor', 'Student']),
        { path: '/student-status-changes', label: isStudent.value ? '学籍异动' : '异动审核' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student']),
        { path: '/official-documents', label: isStudent.value ? '电子成绩单与证明' : '官方凭证签发' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor', 'Teacher', 'Student', 'DormitoryAdmin', 'StudentAffairsAdmin', 'Leader']),
        { path: '/approvals', label: '审批工作台' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'Counselor', 'Student']),
        { path: '/warnings', label: '学业预警' },
      ),
    ],
  },
  {
    key: 'graduation',
    label: '毕业管理',
    items: [
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student']),
        { path: '/graduation-theses', label: '毕业论文／设计' },
      ),
      ...whenVisible(
        isStudent.value,
        { path: '/academic-planning', label: '学业规划与毕业模拟' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student']),
        { path: '/graduation-audits', label: isStudent.value ? '毕业资格' : '毕业审核' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student']),
        { path: '/degree-awards', label: isStudent.value ? '学位结果' : '学位授予' },
      ),
      ...whenVisible(
        hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor', 'Student']),
        { path: '/graduation-clearance', label: isStudent.value ? '毕业离校' : '离校办理' },
      ),
    ],
  },
]
  .map((group) => ({
    ...group,
    label: localizeNavigationLabel(group.label),
    items: group.items.filter(isNavigationItemEnabled).map((item) => ({
      ...item,
      label: localizeNavigationLabel(item.label),
    })),
  }))
  .filter((group) => group.items.length > 0))

const allNavigationItems = computed(() =>
  availableNavigationGroups.value.flatMap((group) => group.items),
)

const defaultFavoriteIds = computed(() => {
  if (isStudent.value) return ['my-timetable', 'grades', 'exams', 'approvals']
  if (isTeacher.value) return ['my-timetable', 'teacher-attendance', 'grades', 'exams']
  if (isTeachingAdmin.value) return ['dashboard', 'teaching-tasks', 'schedules', 'grades']
  return ['dashboard', 'notifications']
})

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
  { key: 'workspace', label: '工作台', groupKeys: ['overview', 'statistics'] },
  {
    key: 'curriculum',
    label: '课程与培养',
    groupKeys: ['teaching-construction'],
  },
  {
    key: 'teaching',
    label: '教学运行',
    groupKeys: ['teaching-operation', 'experiments'],
  },
  {
    key: 'assessment',
    label: '考试与成绩',
    groupKeys: ['teaching-assessment', 'examinations'],
  },
  {
    key: 'students',
    label: '学生事务',
    groupKeys: [
      'student-status',
      'student-development',
      'physical-health',
      'dormitory-management',
      'graduation',
    ],
  },
  { key: 'campus-services', label: '校园服务', groupKeys: ['campus-services'] },
  { key: 'system', label: '系统管理', groupKeys: ['organization'] },
] as const

const systemNavigationCategories = computed<NavigationCategory[]>(() => {
  const groupsByKey = new Map(
    availableNavigationGroups.value.map((group) => [group.key, group]),
  )
  return navigationCategoryBlueprints
    .map((category) => ({
      key: category.key,
      label: localizeNavigationLabel(category.label),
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
        label: localizeNavigationLabel('常用'),
        groups: [{ key: 'favorites', label: localizeNavigationLabel('常用功能'), items: favoriteItems.value }],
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
  if (roles.value.includes('SuperAdmin')) return localizeNavigationLabel('系统全域管理')
  if (roles.value.includes('AcademicAdmin')) return localizeNavigationLabel('校级教务管理')
  if (roles.value.includes('CollegeAdmin')) return localizeNavigationLabel('学院教务管理')
  if (roles.value.includes('DormitoryAdmin')) return localizeNavigationLabel('宿舍管理工作台')
  if (roles.value.includes('StudentAffairsAdmin')) return localizeNavigationLabel('学生工作管理台')
  if (roles.value.includes('Counselor')) return localizeNavigationLabel('辅导员班级工作')
  if (roles.value.includes('Teacher')) return localizeNavigationLabel('教师教学工作')
  if (roles.value.includes('Student')) return localizeNavigationLabel('学生学业服务')
  return localizeNavigationLabel('教务工作台')
})

const pageTitle = computed(() => {
  if (route.path === '/account') return t('shell.account')
  const matchedItem = allNavigationItems.value.find((item) => item.path === route.path)
  return matchedItem?.label ?? localizeNavigationLabel('教务管理')
})

function signOut() {
  plugins.reset()
  auth.logout()
  router.push('/login')
}

function handleNavigationSelect(index: string) {
  const path = index.startsWith('favorite:') ? index.slice('favorite:'.length) : index
  mobileMenu.value = false
  if (path !== route.path) router.push(path)
}

function openFavoritesDialog() {
  draftFavoriteIds.value = favoriteItems.value.map(navigationItemId)
  favoritesDialog.value = true
}

function toggleDraftFavorite(item: NavigationItem) {
  const id = navigationItemId(item)
  const index = draftFavoriteIds.value.indexOf(id)
  if (index >= 0) {
    draftFavoriteIds.value.splice(index, 1)
    return
  }
  if (draftFavoriteIds.value.length >= favoriteLimit) {
    ElMessage.warning(t('shell.favoritesLimit', { count: favoriteLimit }))
    return
  }
  draftFavoriteIds.value.push(id)
}

function moveDraftFavorite(id: string, offset: number) {
  const index = draftFavoriteIds.value.indexOf(id)
  const target = index + offset
  if (index < 0 || target < 0 || target >= draftFavoriteIds.value.length) return
  const next = [...draftFavoriteIds.value]
  ;[next[index], next[target]] = [next[target], next[index]]
  draftFavoriteIds.value = next
}

function dropDraftFavorite(targetId: string) {
  const sourceId = draggedFavoriteId.value
  draggedFavoriteId.value = ''
  if (!sourceId || sourceId === targetId) return
  const next = [...draftFavoriteIds.value]
  const sourceIndex = next.indexOf(sourceId)
  const targetIndex = next.indexOf(targetId)
  if (sourceIndex < 0 || targetIndex < 0) return
  next.splice(sourceIndex, 1)
  next.splice(targetIndex, 0, sourceId)
  draftFavoriteIds.value = next
}

async function saveFavorites(ids = draftFavoriteIds.value, closeDialog = true) {
  savingFavorites.value = true
  try {
    await auth.updateNavigationPreference(ids)
    if (closeDialog) favoritesDialog.value = false
    ElMessage.success(t('shell.favoritesSaved'))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    savingFavorites.value = false
  }
}

async function toggleCurrentFavorite() {
  const item = currentNavigationItem.value
  if (!item || savingFavorites.value) return
  const id = navigationItemId(item)
  const next = favoriteItems.value.map(navigationItemId)
  const index = next.indexOf(id)
  if (index >= 0) next.splice(index, 1)
  else {
    if (next.length >= favoriteLimit) {
      ElMessage.warning(t('shell.favoritesLimit', { count: favoriteLimit }))
      return
    }
    next.push(id)
  }
  await saveFavorites(next, false)
}

async function resetFavorites() {
  savingFavorites.value = true
  try {
    await auth.resetNavigationPreference()
    draftFavoriteIds.value = favoriteItems.value.map(navigationItemId)
    favoritesDialog.value = false
    ElMessage.success(t('shell.favoritesRestored'))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    savingFavorites.value = false
  }
}

onMounted(() => {
  auth.refresh().catch(() => undefined)
  plugins.load().catch(() => undefined)
  pollUnread()
  setInterval(pollUnread, 60000)
})
</script>

<template>
  <div class="shell">
    <header class="app-header">
      <div class="topbar">
        <button
          class="menu-toggle mobile-only"
          type="button"
          :aria-label="t('shell.openNavigation')"
          @click="mobileMenu = true"
        >
          <el-icon><Operation /></el-icon>
        </button>

        <div class="brand top-brand">
          <div class="brand-mark" aria-hidden="true">
            <span v-for="index in 9" :key="index" />
          </div>
          <div>
            <strong>{{ branding.shortName }}</strong>
            <small>{{ branding.tagline }}</small>
          </div>
        </div>

        <div class="workspace-context">
          <span>{{ workspaceLabel }}</span>
          <div class="page-title-row">
            <b>{{ pageTitle }}</b>
            <button
              v-if="currentNavigationItem"
              type="button"
              class="favorite-page-button"
              :class="{ 'is-favorite': isCurrentFavorite }"
              :title="t(isCurrentFavorite ? 'shell.favoriteRemove' : 'shell.favoriteAdd')"
              :aria-label="t(isCurrentFavorite ? 'shell.favoriteRemove' : 'shell.favoriteAdd')"
              :disabled="savingFavorites"
              @click="toggleCurrentFavorite"
            >
              {{ isCurrentFavorite ? '★' : '☆' }}
            </button>
          </div>
        </div>

        <div class="user-block">
          <el-badge :value="unreadNotifCount" :hidden="!unreadNotifCount" :max="99">
            <el-button :icon="Bell" circle text @click="router.push('/notifications')" :title="t('shell.notifications')" />
          </el-badge>
          <div class="avatar">{{ auth.user?.displayName?.slice(0, 1) ?? t('shell.avatarFallback') }}</div>
          <div class="user-copy">
            <b>{{ auth.user?.displayName ?? t('shell.adminFallback') }}</b>
            <span>{{ primaryRoleLabel }}</span>
          </div>
          <el-select
            :model-value="currentLocale"
            class="locale-select desktop-locale-select"
            size="small"
            :aria-label="t('locale.label')"
            @update:model-value="changeLocale"
          >
            <el-option
              v-for="option in localeOptions"
              :key="option.value"
              :label="option.label"
              :value="option.value"
            />
          </el-select>
          <el-button class="desktop-account-action" text @click="openFavoritesDialog">{{ t('shell.manageFavorites') }}</el-button>
          <el-button class="desktop-account-action" text @click="router.push('/account')">{{ t('shell.account') }}</el-button>
          <el-button class="desktop-account-action" text @click="signOut">{{ t('shell.signOut') }}</el-button>
        </div>
      </div>

      <nav class="desktop-navigation desktop-only" :aria-label="t('shell.mainNavigation')">
        <el-menu
          mode="horizontal"
          menu-trigger="hover"
          unique-opened
          :default-active="route.path"
          :ellipsis="false"
          class="horizontal-menu"
          @select="handleNavigationSelect"
        >
          <template v-for="category in navigationCategories" :key="category.key">
            <el-sub-menu
              :index="category.key"
              :show-timeout="80"
              :hide-timeout="180"
              :popper-class="`navigation-category-popper navigation-category-popper--${category.key}`"
            >
              <template #title>{{ category.label }}</template>
              <template v-for="group in category.groups" :key="group.key">
                <el-menu-item-group
                  v-if="!['favorites', 'system'].includes(category.key)"
                  :title="group.label"
                >
                  <el-menu-item
                    v-for="item in group.items"
                    :key="item.path"
                    :index="category.key === 'favorites' ? `favorite:${item.path}` : item.path"
                  >
                    {{ item.label }}
                  </el-menu-item>
                </el-menu-item-group>
                <template v-else>
                  <el-menu-item
                    v-for="item in group.items"
                    :key="item.path"
                    :index="category.key === 'favorites' ? `favorite:${item.path}` : item.path"
                  >
                    {{ item.label }}
                  </el-menu-item>
                </template>
              </template>
            </el-sub-menu>
          </template>
        </el-menu>
      </nav>
    </header>

    <aside class="mobile-navigation" :class="{ 'is-mobile-open': mobileMenu }">
      <div class="mobile-navigation-head">
        <div class="brand">
          <div class="brand-mark" aria-hidden="true">
            <span v-for="index in 9" :key="index" />
          </div>
          <div>
            <strong>{{ branding.shortName }}</strong>
            <small>{{ branding.tagline }}</small>
          </div>
        </div>
        <button type="button" :aria-label="t('shell.closeNavigation')" @click="mobileMenu = false">×</button>
      </div>

      <div class="term-stamp">
        <span>{{ t('shell.currentWorkspace') }}</span>
        <b>{{ workspaceLabel }}</b>
      </div>

      <el-menu
        :default-active="route.path"
        :default-openeds="activeCategoryKey ? [activeCategoryKey] : []"
        unique-opened
        class="mobile-nav-menu"
        @select="handleNavigationSelect"
      >
        <template v-for="category in navigationCategories" :key="category.key">
          <el-sub-menu :index="category.key">
            <template #title>{{ category.label }}</template>
            <template v-for="group in category.groups" :key="group.key">
              <el-menu-item-group
                v-if="!['favorites', 'system'].includes(category.key)"
                :title="group.label"
              >
                <el-menu-item
                  v-for="item in group.items"
                  :key="item.path"
                  :index="category.key === 'favorites' ? `favorite:${item.path}` : item.path"
                >
                  {{ item.label }}
                </el-menu-item>
              </el-menu-item-group>
              <template v-else>
                <el-menu-item
                  v-for="item in group.items"
                  :key="item.path"
                  :index="category.key === 'favorites' ? `favorite:${item.path}` : item.path"
                >
                  {{ item.label }}
                </el-menu-item>
              </template>
            </template>
          </el-sub-menu>
        </template>
      </el-menu>

      <div class="mobile-account-actions">
        <div class="mobile-locale-control">
          <span>{{ t('locale.label') }}</span>
          <el-select
            :model-value="currentLocale"
            class="locale-select"
            size="small"
            @update:model-value="changeLocale"
          >
            <el-option
              v-for="option in localeOptions"
              :key="option.value"
              :label="option.label"
              :value="option.value"
            />
          </el-select>
        </div>
        <button type="button" @click="openFavoritesDialog(); mobileMenu = false">
          <span>{{ t('shell.manageFavorites') }}</span>
          <small>{{ t('shell.favoritesHint') }}</small>
        </button>
        <button type="button" @click="router.push('/account'); mobileMenu = false">
          <span>{{ t('shell.account') }}</span>
          <small>{{ auth.user?.displayName ?? t('shell.currentUser') }}</small>
        </button>
        <button type="button" class="mobile-sign-out" @click="signOut">
          {{ t('shell.signOutFull') }}
        </button>
      </div>

    </aside>

    <div v-if="mobileMenu" class="mobile-mask" @click="mobileMenu = false" />

    <main class="main-area">
      <section class="content">
        <RouterView />
      </section>
    </main>

    <el-dialog
      v-model="favoritesDialog"
      :title="t('shell.favoritesDialog')"
      width="min(880px, calc(100vw - 24px))"
      class="favorites-dialog"
      :close-on-click-modal="!savingFavorites"
      :close-on-press-escape="!savingFavorites"
    >
      <p class="favorites-intro">
        {{ t('shell.favoritesIntro', { count: favoriteLimit }) }}
      </p>
      <div class="favorites-editor">
        <section class="selected-favorites" :aria-label="t('shell.selectedFavorites')">
          <header>
            <b>{{ t('shell.selected') }}</b>
            <span>{{ draftFavoriteIds.length }}/{{ favoriteLimit }}</span>
          </header>
          <div v-if="!draftFavoriteIds.length" class="favorites-empty">
            {{ t('shell.favoritesEmpty') }}
          </div>
          <div
            v-for="(id, index) in draftFavoriteIds"
            :key="id"
            class="favorite-sort-row"
            draggable="true"
            @dragstart="draggedFavoriteId = id"
            @dragend="draggedFavoriteId = ''"
            @dragover.prevent
            @drop.prevent="dropDraftFavorite(id)"
          >
            <span class="drag-handle" aria-hidden="true">⋮⋮</span>
            <span>{{ allNavigationItems.find(item => navigationItemId(item) === id)?.label ?? id }}</span>
            <div class="favorite-row-actions">
              <button type="button" :disabled="index === 0" :aria-label="t('shell.moveUp')" @click="moveDraftFavorite(id, -1)">↑</button>
              <button type="button" :disabled="index === draftFavoriteIds.length - 1" :aria-label="t('shell.moveDown')" @click="moveDraftFavorite(id, 1)">↓</button>
              <button type="button" :aria-label="t('shell.remove')" @click="draftFavoriteIds.splice(index, 1)">×</button>
            </div>
          </div>
        </section>

        <section class="available-favorites" :aria-label="t('shell.availableFavorites')">
          <header><b>{{ t('shell.allFeatures') }}</b><span>{{ t('shell.grouped') }}</span></header>
          <div v-for="group in availableNavigationGroups" :key="group.key" class="favorite-option-group">
            <strong>{{ group.label }}</strong>
            <div>
              <button
                v-for="item in group.items"
                :key="navigationItemId(item)"
                type="button"
                class="favorite-option"
                :class="{ 'is-selected': draftFavoriteIds.includes(navigationItemId(item)) }"
                @click="toggleDraftFavorite(item)"
              >
                <span>{{ draftFavoriteIds.includes(navigationItemId(item)) ? '★' : '☆' }}</span>
                {{ item.label }}
              </button>
            </div>
          </div>
        </section>
      </div>
      <template #footer>
        <el-button :disabled="savingFavorites" @click="resetFavorites">{{ t('shell.restoreDefaults') }}</el-button>
        <el-button :disabled="savingFavorites" @click="favoritesDialog = false">{{ t('shell.cancel') }}</el-button>
        <el-button type="primary" :loading="savingFavorites" @click="saveFavorites()">{{ t('shell.saveFavorites') }}</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.page-title-row { display: flex; align-items: center; gap: 7px; }
.favorite-page-button { border: 0; background: transparent; color: rgba(255, 255, 255, .7); cursor: pointer; font-size: 19px; line-height: 1; padding: 2px; }
.favorite-page-button:hover, .favorite-page-button.is-favorite { color: #ffd36a; }
.favorite-page-button:disabled { cursor: wait; color: #aeb9d8; }
.favorites-intro { margin: -4px 0 16px; color:var(--muted); font-size: 13px; }
.favorites-editor { display: grid; grid-template-columns: minmax(260px, .85fr) minmax(360px, 1.35fr); gap: 18px; min-height: 390px; }
.selected-favorites, .available-favorites { border: 1px solid #dfe6ee; border-radius: var(--radius-xl); padding: 14px; min-width: 0; }
.selected-favorites > header, .available-favorites > header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 12px; }
.selected-favorites > header span, .available-favorites > header span { color:var(--muted); font-size: 12px; }
.favorites-empty { border: 1px dashed #ccd6e0; border-radius: var(--radius-control); color:var(--muted); padding: 28px 14px; text-align: center; }
.favorite-sort-row { align-items: center; background: var(--surface-muted); border: 1px solid transparent; border-radius: var(--radius-control); cursor: grab; display: grid; gap: 8px; grid-template-columns: 20px 1fr auto; margin-bottom: 7px; padding: 8px 9px; }
.favorite-sort-row:hover { border-color: #a8b9d8; }
.drag-handle { color: #8a99aa; letter-spacing: -3px; }
.favorite-row-actions { display: flex; gap: 3px; }
.favorite-row-actions button { background: white; border: 1px solid #d6dee8; border-radius: var(--radius-sm); cursor: pointer; height: 25px; min-width: 25px; }
.favorite-row-actions button:disabled { cursor: not-allowed; color: var(--muted); background: var(--surface-muted); border-color: var(--line); }
.favorite-option-group { border-top: 1px solid var(--line); padding: 11px 0; }
.favorite-option-group:first-of-type { border-top: 0; padding-top: 0; }
.favorite-option-group > strong { color: #526174; display: block; font-size: 12px; margin-bottom: 7px; }
.favorite-option-group > div { display: flex; flex-wrap: wrap; gap: 6px; }
.favorite-option { background: var(--surface-muted); border: 1px solid #dfe6ee; border-radius: 999px; color: var(--text-secondary); cursor: pointer; padding: 6px 10px; }
.favorite-option span { color: var(--muted); margin-right: 3px; }
.favorite-option.is-selected { background: var(--selection-surface); border-color: var(--selection-border); color: var(--indigo); }
.favorite-option.is-selected span { color: #e5a629; }
.available-favorites { max-height: 520px; overflow-y: auto; }
@media (max-width: 720px) {
  .favorites-editor { grid-template-columns: 1fr; }
  .available-favorites { max-height: none; }
}
</style>
