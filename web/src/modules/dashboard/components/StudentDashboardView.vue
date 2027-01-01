<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { ArrowRight, Bell, Calendar, Clock, Location, Reading } from '@element-plus/icons-vue'
import { useRouter } from 'vue-router'
import { useStudentOverview } from '../composables/useStudentOverview'
import type { TimetableEntry, NotificationItem, ExamItem, GradeItem } from '../types/student'
import { useAuthStore } from '../../../stores/auth'
import AcademicCalendarReminder from '../../../components/AcademicCalendarReminder.vue'

const router = useRouter()
const { locale, t, te } = useI18n()
const auth = useAuthStore()
const {
  loading, failedSections, timetable, notifications, unreadCount, exams, grades, dashboardGreeting, warnings, graduation,
} = useStudentOverview()
const now = ref(new Date())

const categoryLabel = (category: string) => {
  const key = `dashboard.student.category.${category}`
  return te(key) ? t(key) : t('dashboard.student.category.Unknown')
}
const examStatusLabel = (status: string) => {
  const key = `dashboard.student.examStatus.${status}`
  return te(key) ? t(key) : status
}

const greeting = computed(() => {
  const hour = now.value.getHours()
  if (hour < 11) return t('dashboard.student.greeting.morning')
  if (hour < 14) return t('dashboard.student.greeting.noon')
  if (hour < 18) return t('dashboard.student.greeting.afternoon')
  return t('dashboard.student.greeting.evening')
})

const todayLabel = computed(() =>
  new Intl.DateTimeFormat(locale.value, {
    month: 'long',
    day: 'numeric',
    weekday: 'long',
  }).format(now.value),
)

const currentWeek = computed(() => {
  const start = parseDateOnly(timetable.value?.term.startDate)
  const end = parseDateOnly(timetable.value?.term.endDate)
  if (!start || !end) return null
  const today = startOfDay(now.value)
  if (today < start || today > end) return null
  const mondayOffset = start.getDay() === 0 ? 6 : start.getDay() - 1
  const firstMonday = addDays(start, -mondayOffset)
  return Math.floor((today.getTime() - firstMonday.getTime()) / 604800000) + 1
})

const todayCourses = computed(() => {
  const week = currentWeek.value
  if (!week) return []
  const weekday = now.value.getDay() || 7
  return (timetable.value?.entries ?? [])
    .filter((entry) =>
      entry.dayOfWeek === weekday &&
      week >= entry.startWeek &&
      week <= entry.endWeek &&
      (entry.weekPattern === 'All' ||
        (entry.weekPattern === 'Odd' && week % 2 === 1) ||
        (entry.weekPattern === 'Even' && week % 2 === 0)),
    )
    .sort((a, b) => a.startPeriod - b.startPeriod)
})

const upcomingExams = computed(() =>
  exams.value
    .filter((exam) => {
      const endsAt = new Date(exam.endsAt)
      if (!Number.isNaN(endsAt.getTime())) return endsAt >= now.value
      const examDate = parseDateOnly(exam.examDate)
      return examDate ? examDate >= startOfDay(now.value) : false
    })
    .sort((a, b) => examTime(a) - examTime(b))
    .slice(0, 3),
)

const recentGrades = computed(() =>
  [...grades.value]
    .sort((a, b) => dateTime(b.publishedAt) - dateTime(a.publishedAt))
    .slice(0, 4),
)

const activeWarnings = computed(() => warnings.value.filter((warning) => warning.status === 1))
const radarSummary = computed(() => activeWarnings.value.length
  ? t('dashboard.student.risk.summary', { count: activeWarnings.value.length })
  : t('dashboard.student.risk.clear'))

function parseDateOnly(value?: string) {
  if (!value) return null
  const [year, month, day] = value.slice(0, 10).split('-').map(Number)
  if (!year || !month || !day) return null
  return new Date(year, month - 1, day)
}

function startOfDay(value: Date) {
  return new Date(value.getFullYear(), value.getMonth(), value.getDate())
}

function addDays(value: Date, days: number) {
  const result = new Date(value)
  result.setDate(result.getDate() + days)
  return result
}

function dateTime(value?: string) {
  if (!value) return 0
  const parsed = new Date(value).getTime()
  return Number.isNaN(parsed) ? 0 : parsed
}

function examTime(exam: ExamItem) {
  const parsed = new Date(exam.startsAt).getTime()
  return Number.isNaN(parsed) ? dateTime(exam.examDate) : parsed
}

function slotTime(periodNumber: number, field: 'startsAt' | 'endsAt') {
  const slot = timetable.value?.slots.find((item) => item.periodNumber === periodNumber)
  return slot?.[field]?.slice(0, 5) ?? ''
}

function courseTime(entry: TimetableEntry) {
  const endPeriod = entry.startPeriod + entry.periodCount - 1
  const startsAt = slotTime(entry.startPeriod, 'startsAt')
  const endsAt = slotTime(endPeriod, 'endsAt')
  return startsAt && endsAt
    ? `${startsAt}—${endsAt}`
    : t('dashboard.student.periodRange', { start: entry.startPeriod, end: endPeriod })
}

function courseLocation(entry: TimetableEntry) {
  return [entry.buildingName, entry.classroomName].filter(Boolean).join(' · ') || t('dashboard.student.locationPending')
}

function formatExamDate(exam: ExamItem) {
  const date = parseDateOnly(exam.examDate)
  if (!date) return t('dashboard.student.datePending')
  return new Intl.DateTimeFormat(locale.value, {
    month: 'numeric',
    day: 'numeric',
    weekday: 'short',
  }).format(date)
}

function formatExamTime(exam: ExamItem) {
  const start = new Date(exam.startsAt)
  const end = new Date(exam.endsAt)
  if (Number.isNaN(start.getTime()) || Number.isNaN(end.getTime())) return t('dashboard.student.timePending')
  const formatter = new Intl.DateTimeFormat(locale.value, {
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  })
  return `${formatter.format(start)}—${formatter.format(end)}`
}

function examDistance(exam: ExamItem) {
  const date = parseDateOnly(exam.examDate)
  if (!date) return t('dashboard.student.unscheduled')
  const days = Math.round((date.getTime() - startOfDay(now.value).getTime()) / 86400000)
  if (days === 0) return t('dashboard.student.today')
  if (days === 1) return t('dashboard.student.tomorrow')
  return t('dashboard.student.inDays', { days })
}

function messageTime(value: string) {
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return ''
  const today = startOfDay(now.value)
  const messageDay = startOfDay(date)
  const days = Math.round((today.getTime() - messageDay.getTime()) / 86400000)
  if (days === 0) {
    return new Intl.DateTimeFormat(locale.value, {
      hour: '2-digit',
      minute: '2-digit',
      hour12: false,
    }).format(date)
  }
  if (days === 1) return t('dashboard.student.yesterday')
  return new Intl.DateTimeFormat(locale.value, { month: 'short', day: 'numeric' }).format(date)
}

function gradeDisplay(grade: GradeItem) {
  if (grade.examStatus !== 'Normal') return examStatusLabel(grade.examStatus)
  return grade.totalScore ?? '—'
}

function scoreTone(grade: GradeItem) {
  if (grade.examStatus !== 'Normal' || grade.totalScore == null) return 'muted'
  if (grade.totalScore >= 85) return 'excellent'
  if (grade.totalScore >= 60) return 'passed'
  return 'attention'
}

async function openNotification(notification: NotificationItem) {
  if (notification.linkUrl) {
    await router.push(notification.linkUrl)
    return
  }
  await router.push('/notifications')
}
</script>

<template>
  <div v-loading="loading" class="student-overview">
    <AcademicCalendarReminder />
    <section class="student-overview-hero academic-banner">
      <div class="student-hero-copy">
        <span class="section-kicker">{{ t('dashboard.student.myPlan') }}</span>
        <h2>{{ dashboardGreeting?.title ?? t('dashboard.student.greeting.title', { greeting, name: auth.user?.displayName ?? t('dashboard.student.classmate') }) }}</h2>
        <p>{{ dashboardGreeting?.subtitle ?? todayLabel }}<template v-if="!dashboardGreeting && timetable?.term"> · {{ timetable.term.name }}</template></p>
      </div>
      <div class="today-status">
        <span>{{ t('dashboard.student.todayCourses') }}</span>
        <strong>{{ todayCourses.length }}</strong>
        <small>{{ currentWeek ? t('dashboard.student.teachingWeek', { week: currentWeek }) : t('dashboard.student.outsideTerm') }}</small>
      </div>
    </section>

    <section v-if="dashboardGreeting?.insights.length" class="student-greeting-insights" :aria-label="dashboardGreeting.label">
      <span>{{ dashboardGreeting.label }}</span>
      <article v-for="insight in dashboardGreeting.insights" :key="insight.label" :class="insight.tone">
        <small>{{ insight.label }}</small>
        <strong>{{ insight.value }}</strong>
        <em>{{ insight.hint }}</em>
      </article>
    </section>
    <p v-if="dashboardGreeting?.narrative" class="student-greeting-narrative">{{ dashboardGreeting.narrative }}</p>

    <section class="student-risk-radar" :class="{ attention: activeWarnings.length }">
      <header>
        <div>
          <span class="panel-kicker">{{ t('dashboard.student.risk.label') }}</span>
          <h3>{{ t('dashboard.student.risk.title') }}</h3>
        </div>
        <button type="button" @click="router.push('/warnings')">{{ t('dashboard.student.viewAll') }} <el-icon><ArrowRight /></el-icon></button>
      </header>
      <p>{{ radarSummary }}</p>
      <div v-if="activeWarnings.length" class="risk-list">
        <button v-for="warning in activeWarnings.slice(0, 3)" :key="warning.id" type="button" @click="router.push('/warnings')">
          <span>{{ categoryLabel('Warning') }}</span>
          <strong>{{ warning.detail }}</strong>
          <i>{{ t('dashboard.student.risk.handle') }} →</i>
        </button>
      </div>
    </section>

    <section v-if="graduation?.baseline" class="graduation-nav">
      <div><span class="panel-kicker">{{ t('dashboard.student.graduation.label') }}</span><h3>{{ t('dashboard.student.graduation.title') }}</h3><p>{{ t('dashboard.student.graduation.progress', { completed: graduation.baseline.planCompletedCredits ?? 0, gap: graduation.baseline.creditGap ?? 0 }) }}</p></div>
      <button type="button" @click="router.push('/academic-planning')">{{ t('dashboard.student.graduation.view') }} <el-icon><ArrowRight /></el-icon></button>
    </section>

    <el-alert
      v-if="failedSections.length"
      type="warning"
      :closable="false"
      show-icon
      :title="t('dashboard.student.partialFailure', { sections: failedSections.map(section => t(`dashboard.student.sections.${section}`)).join(t('common.listSeparator')) })"
    />

    <section class="student-overview-grid">
      <article class="overview-panel schedule-panel">
        <header class="panel-heading">
          <div>
            <span class="panel-kicker"><el-icon><Calendar /></el-icon> {{ t('displayLabels.today') }}</span>
            <h3>{{ t('dashboard.student.sections.timetable') }}</h3>
          </div>
          <button type="button" @click="router.push('/my-timetable')">
            {{ t('dashboard.student.fullTimetable') }} <el-icon><ArrowRight /></el-icon>
          </button>
        </header>

        <div v-if="todayCourses.length" class="today-course-list">
          <button
            v-for="entry in todayCourses"
            :key="entry.id"
            type="button"
            class="today-course"
            @click="router.push('/my-timetable')"
          >
            <time>
              <b>{{ slotTime(entry.startPeriod, 'startsAt') || t('dashboard.student.period', { period: entry.startPeriod }) }}</b>
              <span>{{ courseTime(entry) }}</span>
            </time>
            <span class="course-line" aria-hidden="true" />
            <div class="course-copy">
              <span>{{ entry.courseCode }}</span>
              <h4>{{ entry.courseName }}</h4>
              <p>
                <el-icon><Location /></el-icon>
                {{ courseLocation(entry) }}
                <template v-if="entry.teacherNames?.length"> · {{ entry.teacherNames.join(t('common.listSeparator')) }}</template>
              </p>
            </div>
          </button>
        </div>
        <div v-else-if="!failedSections.includes('timetable')" class="panel-empty schedule-empty">
          <el-icon><Reading /></el-icon>
          <strong>{{ t('dashboard.student.noCourses') }}</strong>
          <span>{{ currentWeek ? t('dashboard.student.noCoursesHint') : t('dashboard.student.outsideTerm') }}</span>
        </div>
      </article>

      <article class="overview-panel message-panel">
        <header class="panel-heading">
          <div>
            <span class="panel-kicker"><el-icon><Bell /></el-icon> {{ t('displayLabels.inbox') }}</span>
            <h3>{{ t('dashboard.student.sections.notifications') }}</h3>
          </div>
          <button type="button" @click="router.push('/notifications')">
            <span v-if="unreadCount" class="unread-count">{{ t('dashboard.student.unread', { count: unreadCount }) }}</span>
            {{ t('dashboard.student.allMessages') }} <el-icon><ArrowRight /></el-icon>
          </button>
        </header>

        <div v-if="notifications.length" class="overview-message-list">
          <button
            v-for="notification in notifications"
            :key="notification.id"
            type="button"
            :class="{ unread: !notification.isRead }"
            @click="openNotification(notification)"
          >
            <span class="message-dot" />
            <div>
              <span>{{ categoryLabel(notification.category) }} · {{ notification.senderName }}</span>
              <h4>{{ notification.title }}</h4>
              <p>{{ notification.content }}</p>
            </div>
            <time>{{ messageTime(notification.createdAt) }}</time>
          </button>
        </div>
        <div v-else-if="!failedSections.includes('notifications')" class="panel-empty">
          <el-icon><Bell /></el-icon>
          <strong>{{ t('dashboard.student.noMessages') }}</strong>
          <span>{{ t('dashboard.student.noMessagesHint') }}</span>
        </div>
      </article>

      <article class="overview-panel exam-panel">
        <header class="panel-heading">
          <div>
            <span class="panel-kicker"><el-icon><Clock /></el-icon> {{ t('displayLabels.upcoming') }}</span>
            <h3>{{ t('dashboard.student.sections.exams') }}</h3>
          </div>
          <button type="button" @click="router.push('/exams')">
            {{ t('dashboard.student.allExams') }} <el-icon><ArrowRight /></el-icon>
          </button>
        </header>

        <div v-if="upcomingExams.length" class="upcoming-exams">
          <button
            v-for="exam in upcomingExams"
            :key="exam.id"
            type="button"
            @click="router.push('/exams')"
          >
            <div class="exam-date">
              <b>{{ formatExamDate(exam) }}</b>
              <span>{{ examDistance(exam) }}</span>
            </div>
            <div>
              <span>{{ exam.courseCode }} · {{ formatExamTime(exam) }}</span>
              <h4>{{ exam.courseName }}</h4>
              <p>{{ [exam.buildingName, exam.classroomName].filter(Boolean).join(' · ') || t('dashboard.student.examRoomPending') }}</p>
            </div>
          </button>
        </div>
        <div v-else-if="!failedSections.includes('exams')" class="panel-empty">
          <el-icon><Calendar /></el-icon>
          <strong>{{ t('dashboard.student.noExams') }}</strong>
          <span>{{ t('dashboard.student.noExamsHint') }}</span>
        </div>
      </article>

      <article class="overview-panel grade-panel">
        <header class="panel-heading">
          <div>
            <span class="panel-kicker"><el-icon><Reading /></el-icon> {{ t('displayLabels.results') }}</span>
            <h3>{{ t('dashboard.student.sections.grades') }}</h3>
          </div>
          <button type="button" @click="router.push('/grades')">
            {{ t('dashboard.student.allGrades') }} <el-icon><ArrowRight /></el-icon>
          </button>
        </header>

        <div v-if="recentGrades.length" class="recent-grades">
          <button
            v-for="grade in recentGrades"
            :key="grade.id"
            type="button"
            @click="router.push('/grades')"
          >
            <div>
              <span>{{ grade.termName }} · {{ grade.courseCode }}</span>
              <h4>{{ grade.courseName }}</h4>
              <p>{{ t('dashboard.student.gradePoint', { value: grade.gradePoint ?? '—' }) }} · {{ examStatusLabel(grade.examStatus) }}</p>
            </div>
            <strong :class="scoreTone(grade)">{{ gradeDisplay(grade) }}</strong>
          </button>
        </div>
        <div v-else-if="!failedSections.includes('grades')" class="panel-empty">
          <el-icon><Reading /></el-icon>
          <strong>{{ t('dashboard.student.noGrades') }}</strong>
          <span>{{ t('dashboard.student.noGradesHint') }}</span>
        </div>
      </article>
    </section>
  </div>
</template>

<style scoped src="./StudentDashboardView.css"></style>
<style scoped src="./StudentDashboardView.responsive.css"></style>
