<script setup lang="ts">
import { Checked } from '@element-plus/icons-vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import type { DashboardData, WarningRecord } from '../types/dashboard'
import type { useAdminDashboard } from '../composables/useAdminDashboard'

type Dashboard = ReturnType<typeof useAdminDashboard>
defineProps<{
  data: DashboardData
  isCounselorDashboard: boolean
  activeCounselorWarnings: WarningRecord[]
  todoItems: Dashboard['todoItems']['value']
  quickActions: Dashboard['quickActions']['value']
  readiness: Dashboard['readiness']['value']
  pendingTotal: number
  formatNumber: Dashboard['formatNumber']
}>()
const { t, locale } = useI18n()
const router = useRouter()
</script>

<template>
  <section class="dashboard-work-grid">
    <article v-if="isCounselorDashboard" class="dashboard-panel counselor-radar">
      <header class="panel-heading">
        <div>
          <span class="panel-index">{{ t('dashboard.admin.counselor.label') }}</span>
          <h2>{{ t('dashboard.admin.counselor.title') }}</h2>
          <p>{{ activeCounselorWarnings.length ? t('dashboard.admin.counselor.count', { count: activeCounselorWarnings.length }) : t('dashboard.admin.counselor.clear') }}</p>
        </div>
        <button type="button" class="radar-link" @click="router.push('/warnings')">{{ t('dashboard.admin.counselor.all') }} →</button>
      </header>
      <div v-if="activeCounselorWarnings.length" class="counselor-risk-list">
        <button v-for="warning in activeCounselorWarnings.slice(0, 4)" :key="warning.id" type="button" @click="router.push('/warnings')">
          <span>{{ warning.className }}</span>
          <b>{{ warning.studentName }}</b>
          <small>{{ warning.detail }}</small>
          <i>{{ t('dashboard.admin.view') }} →</i>
        </button>
      </div>
      <div v-else class="todo-empty">
        <el-icon><Checked /></el-icon>
        <div><b>{{ t('dashboard.admin.counselor.empty') }}</b><span>{{ t('dashboard.admin.counselor.emptyHint') }}</span></div>
      </div>
    </article>

    <article class="dashboard-panel todo-panel">
      <header class="panel-heading">
        <div>
          <span class="panel-index">{{ t('dashboard.admin.todo.label') }}</span>
          <h2>{{ t('dashboard.admin.todo.title') }}</h2>
          <p>{{ t('dashboard.admin.todo.hint') }}</p>
        </div>
        <span v-if="pendingTotal > 0" class="pending-badge">{{ t('dashboard.admin.pending.items', { count: pendingTotal }) }}</span>
      </header>

      <div v-if="todoItems.length" class="todo-list">
        <button
          v-for="(item, index) in todoItems"
          :key="item.key"
          type="button"
          @click="router.push(item.route)"
        >
          <span class="todo-order">{{ String(index + 1).padStart(2, '0') }}</span>
          <span class="todo-copy">
            <b>{{ item.label }}</b>
            <small>{{ item.description }}</small>
          </span>
          <strong>{{ item.count }}</strong>
          <i>→</i>
        </button>
      </div>

      <div v-else class="todo-empty">
        <el-icon><Checked /></el-icon>
        <div>
          <b>{{ t('dashboard.admin.todo.empty') }}</b>
          <span>{{ t('dashboard.admin.todo.emptyHint') }}</span>
        </div>
      </div>
    </article>

    <article class="dashboard-panel quick-panel">
      <header class="panel-heading">
        <div>
          <span class="panel-index">{{ t('dashboard.admin.quick.label') }}</span>
          <h2>{{ t('dashboard.admin.quick.title') }}</h2>
          <p>{{ t('dashboard.admin.quick.hint') }}</p>
        </div>
      </header>

      <div class="quick-grid">
        <button
          v-for="action in quickActions"
          :key="action.key"
          type="button"
          @click="router.push(action.route)"
        >
          <el-icon><component :is="action.icon" /></el-icon>
          <span>
            <b>{{ action.label }}</b>
            <small>{{ action.description }}</small>
          </span>
          <i>↗</i>
        </button>
      </div>
    </article>
  </section>

  <section class="dashboard-panel readiness-panel">
    <header class="panel-heading">
      <div>
        <span class="panel-index">{{ t('dashboard.admin.readiness.label') }}</span>
        <h2>{{ t('dashboard.admin.readiness.title') }}</h2>
        <p>{{ t('dashboard.admin.readiness.hint') }}</p>
      </div>
      <span class="refresh-time">{{ t('dashboard.admin.updatedAt', { time: new Date(data.generatedAt).toLocaleTimeString(locale, { hour: '2-digit', minute: '2-digit' }) }) }}</span>
    </header>

    <div class="readiness-list">
      <button
        v-for="item in readiness"
        :key="item.key"
        type="button"
        @click="router.push(item.route)"
      >
        <span class="readiness-label">{{ item.label }}</span>
        <span class="readiness-bar">
          <i :style="{ width: `${item.percent}%` }" />
        </span>
        <strong>{{ item.percent }}%</strong>
        <small>{{ item.value }} / {{ item.total }}</small>
        <em>{{ item.note }}</em>
        <b>{{ t('dashboard.admin.view') }} →</b>
      </button>
    </div>

    <footer class="scope-summary">
      <span><b>{{ formatNumber(data.counts.teachers) }}</b> {{ t('dashboard.admin.summary.teachers') }}</span>
      <span><b>{{ formatNumber(data.counts.courses) }}</b> {{ t('dashboard.admin.summary.courses') }}</span>
      <span><b>{{ formatNumber(data.counts.courseEnrollments) }}</b> {{ t('dashboard.admin.summary.enrollments') }}</span>
      <span><b>{{ data.counts.openCourseSelectionRounds }}</b> {{ t('dashboard.admin.summary.rounds') }}</span>
    </footer>
  </section>
</template>

<style scoped src="./DashboardWorkPanels.css"></style>
