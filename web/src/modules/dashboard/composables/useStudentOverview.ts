import { onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import http from '../../../api/http'
import type {
  TimetableData, NotificationItem, ExamItem, GradeItem, StudentGreeting, WarningItem, GraduationProgress,
} from '../types/student'

export function useStudentOverview() {
  const { locale } = useI18n()
  let loadVersion = 0
  const loading = ref(true)
  const failedSections = ref<string[]>([])
  const timetable = ref<TimetableData | null>(null)
  const notifications = ref<NotificationItem[]>([])
  const unreadCount = ref(0)
  const exams = ref<ExamItem[]>([])
  const grades = ref<GradeItem[]>([])
  const dashboardGreeting = ref<StudentGreeting | null>(null)
  const warnings = ref<WarningItem[]>([])
  const graduation = ref<GraduationProgress | null>(null)

  async function loadOverview() {
    const version = ++loadVersion
    loading.value = true
    failedSections.value = []
    const results = await Promise.allSettled([
      http.get<TimetableData>('/timetables/mine'),
      http.get<{ items: NotificationItem[]; unreadCount: number }>('/notifications', { params: { page: 1, pageSize: 5 } }),
      http.get<ExamItem[]>('/exams/my-schedule'),
      http.get<{ records: GradeItem[] }>('/grades/student/transcript'),
      http.get<StudentGreeting>('/dashboard/greeting'),
      http.get<WarningItem[]>('/warnings/my-warnings'),
      http.get<GraduationProgress>('/student/academic-planning'),
    ])

    if (version !== loadVersion) return
    if (results[0].status === 'fulfilled') {
      timetable.value = results[0].value.data
    } else {
      failedSections.value.push('timetable')
    }
    if (results[1].status === 'fulfilled') {
      notifications.value = results[1].value.data.items
      unreadCount.value = results[1].value.data.unreadCount
    } else {
      failedSections.value.push('notifications')
    }
    if (results[2].status === 'fulfilled') {
      exams.value = results[2].value.data
    } else {
      failedSections.value.push('exams')
    }
    if (results[3].status === 'fulfilled') {
      grades.value = results[3].value.data.records
    } else {
      failedSections.value.push('grades')
    }
    if (results[4].status === 'fulfilled') {
      dashboardGreeting.value = results[4].value.data
    }
    if (results[5].status === 'fulfilled') {
      warnings.value = results[5].value.data
    } else {
      failedSections.value.push('warnings')
    }
    if (results[6].status === 'fulfilled') graduation.value = results[6].value.data
    loading.value = false
  }

  onMounted(loadOverview)
  watch(locale, loadOverview)

  return {
    loading, failedSections, timetable, notifications, unreadCount, exams, grades, dashboardGreeting, warnings, graduation,
  }
}
