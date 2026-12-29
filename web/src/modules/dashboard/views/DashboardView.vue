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

<style scoped>
.admin-dashboard {
  --dashboard-navy: #17284f;
  --dashboard-blue: #274683;
  --dashboard-teal: #0b8175;
  --dashboard-cyan: #58c5b7;
  --dashboard-amber: #d09439;
  --dashboard-paper: #fff;
  display: grid;
  gap: 18px;
  min-height: 420px;
}

.overview-hero {
  position: relative;
  min-height: 300px;
  padding: 34px 36px 28px;
  display: grid;
  grid-template-columns: minmax(0, 1fr) 210px;
  grid-template-rows: 1fr auto;
  gap: 24px 34px;
  overflow: hidden;
}

.greeting-insights {
  display: grid;
  grid-template-columns: 120px minmax(0, 1fr);
  gap: 18px;
  align-items: stretch;
  padding: 17px 21px;
  border: 1px solid var(--line);
  background: #f7faf9;
}

.greeting-insights-label {
  align-self: center;
  color: var(--dashboard-teal);
  font: 700 10px/1.5 Consolas, monospace;
  letter-spacing: .12em;
}

.greeting-insights > div {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
}

.greeting-insight {
  min-width: 0;
  padding-left: 13px;
  display: grid;
  gap: 3px;
  border-left: 2px solid #a9bcc6;
}

.greeting-insight.positive { border-color: var(--dashboard-teal); }
.greeting-insight.attention { border-color: var(--dashboard-amber); }
.greeting-insight span { color: #687788; font-size: 11px; }
.greeting-insight strong { color: var(--dashboard-navy); font-size: 20px; }
.greeting-insight small { overflow: hidden; color: #84909d; font-size: 10px; text-overflow: ellipsis; white-space: nowrap; }

.greeting-narrative {
  margin: -7px 0 0;
  padding: 0 3px;
  color:var(--muted);
  font-size: 12px;
  line-height: 1.7;
}

.operation-alerts { padding: 21px 24px; border: 1px solid #e5e8ed; background: var(--surface); }
.operation-alerts header { display: flex; justify-content: space-between; gap: 16px; align-items: end; }
.operation-alerts header span { color: var(--dashboard-teal); font: 700 10px/1 Consolas,monospace; letter-spacing: .12em; }
.operation-alerts h2 { margin: 7px 0 0; color: var(--dashboard-navy); font-size: 19px; }
.operation-alerts header small { color: #697789; font-size: 11px; }
.operation-alert-list { margin-top: 16px; display: grid; grid-template-columns: repeat(2,minmax(0,1fr)); gap: 10px; }
.operation-alert-list button { padding: 14px 15px; display: grid; gap: 5px; text-align: left; border: 1px solid #e8e1d3; border-left: 3px solid var(--dashboard-amber); background: #fffcf6; }
.operation-alert-list button.critical { border-left-color: #ba5145; background: #fff9f8; }
.operation-alert-list b { color: #334254; font-size: 13px; }.operation-alert-list span { color: var(--text-subtle); font-size: 11px; line-height: 1.5; }.operation-alert-list i { color: #80591c; font-size: 11px; font-style: normal; }
.operation-alerts > p { margin: 15px 0 0; color:var(--muted); font-size: 12px; }

.overview-hero::after {
  content: "";
  position: absolute;
  right: 180px;
  top: -215px;
  width: 410px;
  height: 410px;
  border: 1px solid rgba(255, 255, 255, .12);
  border-radius: 50%;
  box-shadow:
    0 0 0 58px rgba(255, 255, 255, .025),
    0 0 0 118px rgba(255, 255, 255, .018);
  pointer-events: none;
}

.overview-heading,
.pending-brief,
.term-ruler {
  position: relative;
  z-index: 1;
}

.scope-line {
  display: inline-flex;
  align-items: center;
  gap: 9px;
  padding: 6px 9px 6px 10px;
  border-left: 2px solid var(--dashboard-cyan);
  background: rgba(255, 255, 255, .07);
}

.scope-line span {
  font-size: 12px;
  font-weight: 700;
}

.scope-line i {
  color: #aab8d8;
  font-size: 9px;
  font-style: normal;
  letter-spacing: .08em;
}

.overview-eyebrow,
.panel-index {
  margin: 22px 0 0;
  color: #73d0c4;
  font: 700 9px/1.2 Consolas, monospace;
  letter-spacing: .18em;
}

.overview-heading h1 {
  margin: 8px 0 7px;
  font-family: "STZhongsong", "Songti SC", serif;
  font-size: clamp(28px, 3.2vw, 42px);
  font-weight: 700;
  letter-spacing: .06em;
}

.overview-description {
  margin: 0;
  color: #c2cce5;
  font-size: 13px;
}

.pending-brief {
  align-self: stretch;
  padding: 21px 20px 18px;
  display: grid;
  align-content: center;
  text-align: left;
  border: 1px solid rgba(255, 255, 255, .25);
  color: #fff;
  background: rgba(255, 255, 255, .08);
  transition: background .18s ease, transform .18s ease;
}

.pending-brief:hover {
  background: rgba(255, 255, 255, .14);
  transform: translateY(-2px);
}

.pending-brief span {
  color: #c6d0e8;
  font-size: 11px;
}

.pending-brief strong {
  margin-top: 4px;
  font: 700 48px/1 Consolas, monospace;
}

.pending-brief small {
  margin-top: 7px;
  color: #c6d0e8;
  font-size: 11px;
}

.pending-brief b {
  margin-top: 22px;
  color: #75d8ca;
  font-size: 11px;
}

.term-ruler {
  grid-column: 1 / -1;
  padding-top: 18px;
  border-top: 1px solid rgba(255, 255, 255, .16);
}

.term-ruler-head {
  display: flex;
  align-items: end;
  justify-content: space-between;
  gap: 20px;
}

.term-ruler-head div {
  display: flex;
  align-items: baseline;
  gap: 10px;
}

.term-ruler-head span,
.term-ruler-head b {
  color: #aebbd9;
  font-size: 10px;
  font-weight: 500;
}

.term-ruler-head strong {
  font-size: 14px;
}

.term-track {
  position: relative;
  height: 4px;
  margin-top: 13px;
  background: rgba(255, 255, 255, .17);
}

.term-track::before,
.term-track::after {
  content: "";
  position: absolute;
  top: -3px;
  width: 1px;
  height: 10px;
  background: rgba(255, 255, 255, .55);
}

.term-track::before { left: 0; }
.term-track::after { right: 0; }

.term-track-fill {
  position: absolute;
  inset: 0 auto 0 0;
  width: var(--term-progress);
  background: linear-gradient(90deg, #47bbaa, #77dbcc);
}

.term-track-marker {
  position: absolute;
  left: var(--term-progress);
  top: 50%;
  width: 10px;
  height: 10px;
  border: 2px solid #fff;
  border-radius: 50%;
  background: var(--dashboard-amber);
  box-shadow: 0 0 0 4px rgba(208, 148, 57, .2);
  transform: translate(-50%, -50%);
}

.term-dates {
  margin-top: 8px;
  display: flex;
  justify-content: space-between;
  color: #98a8cb;
  font-size: 9px;
}

.term-ruler-empty {
  display: flex;
  align-items: center;
  gap: 16px;
}

.term-ruler-empty span,
.term-ruler-empty strong {
  display: block;
}

.term-ruler-empty strong { margin-top: 4px; }

.term-ruler-empty button {
  margin-left: auto;
  padding: 9px 12px;
  border: 1px solid rgba(255, 255, 255, .25);
  color: #fff;
  background: rgba(255, 255, 255, .08);
}

.term-ruler-empty p {
  margin: 0 0 0 auto;
  color: #b8c4df;
  font-size: 12px;
}

.overview-metrics {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  border: 1px solid #dce2ea;
  background: var(--dashboard-paper);
}

.overview-metrics button {
  position: relative;
  min-width: 0;
  min-height: 122px;
  padding: 22px 23px 19px;
  display: grid;
  text-align: left;
  border: none;
  border-right: 1px solid #e4e8ee;
  color: #182033;
  background: transparent;
  transition: background .16s ease;
}

.overview-metrics button:last-child { border-right: none; }
.overview-metrics button:hover { background: var(--surface-muted); }

.overview-metrics span {
  color: var(--text-subtle);
  font-size: 11px;
}

.overview-metrics strong {
  margin-top: 6px;
  font: 700 30px/1 Consolas, monospace;
}

.overview-metrics small {
  margin-top: 8px;
  overflow: hidden;
  color: var(--text-subtle);
  font-size: 10px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.overview-metrics i {
  position: absolute;
  top: 22px;
  right: 20px;
  color: var(--dashboard-teal);
  font-size: 9px;
  font-style: normal;
  opacity: 0;
  transform: translateX(-4px);
  transition: opacity .16s ease, transform .16s ease;
}

.overview-metrics button:hover i {
  opacity: 1;
  transform: none;
}

button:focus-visible {
  outline: 2px solid #2d8f85;
  outline-offset: 2px;
}

@media (max-width: 1100px) {
  .greeting-insights { grid-template-columns: 1fr; gap: 12px; }
}

@media (max-width: 760px) {
  .operation-alerts { padding: 18px; }
  .operation-alert-list { grid-template-columns: 1fr; }
  .greeting-insights { padding: 15px; }
  .greeting-insights > div { grid-template-columns: 1fr; }
  .counselor-risk-list button { grid-template-columns: 1fr auto; }
  .counselor-risk-list span { grid-column: 1 / -1; }
  .counselor-risk-list small { white-space: normal; }
  .admin-dashboard { gap: 10px; }

  .overview-hero {
    min-height: 0;
    padding: 24px 20px 21px;
    grid-template-columns: 1fr;
    grid-template-rows: auto;
    gap: 20px;
  }

  .overview-hero::after {
    right: -210px;
  }

  .overview-heading h1 {
    font-size: 28px;
  }

  .pending-brief {
    min-height: 108px;
    grid-template-columns: 1fr auto;
    align-items: center;
  }

  .pending-brief strong {
    grid-row: 1 / 4;
    grid-column: 2;
    font-size: 42px;
  }

  .pending-brief b { margin-top: 10px; }

  .term-ruler { grid-column: 1; }

  .term-ruler-head {
    align-items: flex-start;
  }

  .term-ruler-head div {
    display: grid;
    gap: 4px;
  }

  .term-dates span:nth-child(2) { display: none; }

  .overview-metrics {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }

  .overview-metrics button {
    min-height: 105px;
    padding: 18px;
  }

  .overview-metrics button:nth-child(2) { border-right: none; }
  .overview-metrics button:nth-child(-n + 2) { border-bottom: 1px solid #e4e8ee; }

}

@media (prefers-reduced-motion: reduce) {
  .pending-brief,
  .overview-metrics i {
    transition: none;
  }
}
</style>
