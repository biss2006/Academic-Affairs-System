<script setup lang="ts">
import DashboardWorkPanels from '../components/DashboardWorkPanels.vue'
import { useAdminDashboard } from '../composables/useAdminDashboard'
import type { DashboardData, WarningRecord } from '../types/dashboard'
import { computed, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import http from '../../../api/http'
import { useAuthStore } from '../../../stores/auth'
import StudentDashboardView from '../components/StudentDashboardView.vue'
import TeacherDashboardView from '../components/TeacherDashboardView.vue'
import AcademicCalendarReminder from '../../../components/AcademicCalendarReminder.vue'

const router = useRouter()
const { locale, t } = useI18n()
const auth = useAuthStore()
const roles = computed(() => auth.user?.roles ?? [])
const isStudentOverview = computed(() =>
  roles.value.includes('Student') &&
  !roles.value.some((role) =>
    ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor'].includes(role),
  ),
)
const isTeacherOverview = computed(() =>
  roles.value.includes('Teacher') &&
  !roles.value.some((role) => ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor', 'Student'].includes(role)),
)
const loading = ref(true)
const loadError = ref('')
const data = ref<DashboardData | null>(null)
const counselorWarnings = ref<WarningRecord[]>([])
const now = ref(new Date())

function hasRole(...allowedRoles: string[]) {
  return roles.value.some((role) => allowedRoles.includes(role))
}

const isCounselorDashboard = computed(() =>
  hasRole('Counselor') && !hasRole('SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'),
)

const activeCounselorWarnings = computed(() =>
  counselorWarnings.value.filter((warning) => warning.status === 1),
)

function parseDateOnly(value?: string) {
  if (!value) return null
  const [year, month, day] = value.slice(0, 10).split('-').map(Number)
  if (!year || !month || !day) return null
  return new Date(year, month - 1, day)
}

function startOfDay(value: Date) {
  return new Date(value.getFullYear(), value.getMonth(), value.getDate())
}

function formatDate(value?: string) {
  const date = parseDateOnly(value)
  if (!date) return t('dashboard.admin.datePending')
  return new Intl.DateTimeFormat(locale.value, {
    month: 'long',
    day: 'numeric',
  }).format(date)
}

const termProgress = computed(() => {
  const start = parseDateOnly(data.value?.currentTerm?.startDate)
  const end = parseDateOnly(data.value?.currentTerm?.endDate)
  if (!start || !end) return 0
  const total = Math.max(1, end.getTime() - start.getTime())
  const elapsed = startOfDay(now.value).getTime() - start.getTime()
  return Math.min(100, Math.max(0, Math.round(elapsed / total * 100)))
})

const termContext = computed(() => {
  const start = parseDateOnly(data.value?.currentTerm?.startDate)
  const end = parseDateOnly(data.value?.currentTerm?.endDate)
  if (!start || !end) return t('dashboard.admin.term.calendarMissing')
  const today = startOfDay(now.value)
  const day = 86400000
  if (today < start) {
    return t('dashboard.admin.term.startsIn', { days: Math.ceil((start.getTime() - today.getTime()) / day) })
  }
  if (today > end) return t('dashboard.admin.term.ended')
  const currentWeek = Math.floor((today.getTime() - start.getTime()) / day / 7) + 1
  const totalWeeks = Math.ceil((end.getTime() - start.getTime() + day) / day / 7)
  return t('dashboard.admin.term.weekProgress', { current: currentWeek, total: totalWeeks })
})

const {
  pendingTotal, todoItems, adminMetrics, quickActions, readiness, operationAlerts, primaryActionRoute, formatNumber,
} = useAdminDashboard(data, hasRole)

let loadVersion = 0
async function loadDashboard() {
  const version = ++loadVersion
  loading.value = true
  loadError.value = ''
  try {
    const dashboard = (await http.get<DashboardData>('/dashboard')).data
    if (version !== loadVersion) return
    const warnings = isCounselorDashboard.value
      ? (await http.get<WarningRecord[]>('/warnings/records', {
          params: { academicTermId: dashboard.currentTerm?.id },
        })).data
      : []
    if (version !== loadVersion) return
    data.value = dashboard
    counselorWarnings.value = warnings
  } catch {
    if (version === loadVersion) loadError.value = t('dashboard.admin.loadFailedHint')
  } finally {
    if (version === loadVersion) loading.value = false
  }
}

onMounted(async () => {
  if (isStudentOverview.value || isTeacherOverview.value) {
    loading.value = false
    return
  }
  await loadDashboard()
})

watch(locale, async () => {
  if (!isStudentOverview.value && !isTeacherOverview.value) await loadDashboard()
})
</script>

<template>
  <StudentDashboardView v-if="isStudentOverview" />
  <TeacherDashboardView v-else-if="isTeacherOverview" />

  <div v-else v-loading="loading" class="admin-dashboard">
    <el-result
      v-if="loadError"
      icon="warning"
      :title="t('dashboard.admin.loadFailed')"
      :sub-title="loadError"
    >
      <template #extra>
        <el-button type="primary" @click="loadDashboard">{{ t('common.reload') }}</el-button>
      </template>
    </el-result>

    <template v-else-if="data">
      <AcademicCalendarReminder />
      <section class="overview-hero academic-banner">
        <div class="overview-heading">
          <div class="scope-line">
            <span>{{ data.audience.scopeName }}</span>
            <i>{{ t('dashboard.admin.scope') }}</i>
          </div>
          <p class="overview-eyebrow">{{ t('dashboard.admin.overview') }}</p>
          <h1>{{ data.greeting.title }}</h1>
          <p class="overview-description">{{ data.greeting.subtitle }}</p>
        </div>

        <button class="pending-brief" type="button" @click="router.push(primaryActionRoute)">
          <span>{{ t('dashboard.admin.pending.current') }}</span>
          <strong>{{ pendingTotal }}</strong>
          <small>{{ pendingTotal > 0 ? t('dashboard.admin.pending.followUp') : t('dashboard.admin.pending.clear') }}</small>
          <b>{{ pendingTotal > 0 ? t('dashboard.admin.pending.handle') : t('dashboard.admin.pending.enter') }} →</b>
        </button>

        <div v-if="data.currentTerm" class="term-ruler">
          <div class="term-ruler-head">
            <div>
              <span>{{ t('dashboard.admin.term.current') }}</span>
              <strong>{{ data.currentTerm.name }}</strong>
            </div>
            <b>{{ termContext }}</b>
          </div>
          <div class="term-track" :style="{ '--term-progress': `${termProgress}%` }">
            <span class="term-track-fill" />
            <i class="term-track-marker" />
          </div>
          <div class="term-dates">
            <span>{{ t('dashboard.admin.term.starts', { date: formatDate(data.currentTerm.startDate) }) }}</span>
            <span>{{ t('dashboard.admin.term.progress', { percent: termProgress }) }}</span>
            <span>{{ t('dashboard.admin.term.ends', { date: formatDate(data.currentTerm.endDate) }) }}</span>
          </div>
        </div>

        <div v-else class="term-ruler term-ruler-empty">
          <div>
            <span>{{ t('dashboard.admin.term.current') }}</span>
            <strong>{{ t('dashboard.admin.term.notSet') }}</strong>
          </div>
          <button
            v-if="hasRole('SuperAdmin', 'AcademicAdmin')"
            type="button"
            @click="router.push('/base-data/terms')"
          >
            {{ t('dashboard.admin.term.maintain') }} →
          </button>
          <p v-else>{{ t('dashboard.admin.term.contactAdmin') }}</p>
        </div>
      </section>

      <section class="greeting-insights" :aria-label="data.greeting.label">
        <span class="greeting-insights-label">{{ data.greeting.label }}</span>
        <div>
          <article
            v-for="insight in data.greeting.insights"
            :key="insight.label"
            :class="`greeting-insight ${insight.tone}`"
          >
            <span>{{ insight.label }}</span>
            <strong>{{ insight.value }}</strong>
            <small>{{ insight.hint }}</small>
          </article>
        </div>
      </section>

      <p class="greeting-narrative">{{ data.greeting.narrative }}</p>

      <section class="overview-metrics" :aria-label="t('dashboard.admin.metrics.aria')">
        <button
          v-for="metric in adminMetrics"
          :key="metric.key"
          type="button"
          @click="router.push(metric.route)"
        >
          <span>{{ metric.label }}</span>
          <strong>{{ metric.value }}</strong>
          <small>{{ metric.hint }}</small>
          <i>{{ t('dashboard.admin.viewDetails') }} →</i>
        </button>
      </section>

      <section class="operation-alerts">
        <header><div><span>{{ t('dashboard.admin.alerts.label') }}</span><h2>{{ t('dashboard.admin.alerts.title') }}</h2></div><small>{{ operationAlerts.length ? t('dashboard.admin.alerts.count', { count: operationAlerts.length }) : t('dashboard.admin.alerts.stable') }}</small></header>
        <div v-if="operationAlerts.length" class="operation-alert-list">
          <button v-for="alert in operationAlerts" :key="alert.title" :class="alert.level" @click="router.push(alert.route)"><b>{{ alert.title }}</b><span>{{ alert.detail }}</span><i>{{ t('dashboard.admin.pending.handle') }} →</i></button>
        </div>
        <p v-else>{{ t('dashboard.admin.alerts.normal') }}</p>
      </section>

      <DashboardWorkPanels
        :data="data"
        :is-counselor-dashboard="isCounselorDashboard"
        :active-counselor-warnings="activeCounselorWarnings"
        :pending-total="pendingTotal"
        :todo-items="todoItems"
        :quick-actions="quickActions"
        :readiness="readiness"
        :format-number="formatNumber"
      />
    </template>
  </div>
</template>

<style scoped src="./DashboardView.css"></style>
