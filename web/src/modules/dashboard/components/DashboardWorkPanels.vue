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

<style scoped>
.dashboard-work-grid {
  display: grid;
  grid-template-columns: minmax(0, 1.16fr) minmax(400px, .84fr);
  gap: 18px;
}

.dashboard-panel {
  border: 1px solid #dce2ea;
  background: var(--dashboard-paper);
}

.counselor-radar { border-top: 3px solid var(--dashboard-amber); }
.radar-link { padding: 5px 0; border: 0; color: #806136; background: transparent; font-size: 12px; white-space: nowrap; }
.radar-link:hover { color: var(--dashboard-blue); }
.counselor-risk-list { display: grid; }
.counselor-risk-list button {
  padding: 13px 0;
  display: grid;
  grid-template-columns: 76px 68px minmax(0, 1fr) auto;
  gap: 10px;
  align-items: center;
  text-align: left;
  border: 0;
  border-bottom: 1px solid #eee8dc;
  background: transparent;
}
.counselor-risk-list button:last-child { border-bottom: 0; }
.counselor-risk-list button:hover b { color: var(--dashboard-blue); }
.counselor-risk-list span { color: #987337; font: 700 9px/1.3 Consolas, monospace; letter-spacing: .04em; }
.counselor-risk-list b { color: #3a4758; font-size: 13px; }
.counselor-risk-list small { overflow: hidden; color: #6c7788; font-size: 11px; text-overflow: ellipsis; white-space: nowrap; }
.counselor-risk-list i { color: #8d7042; font-size: 11px; font-style: normal; white-space: nowrap; }

.todo-panel,
.quick-panel,
.readiness-panel {
  padding: 26px 28px;
}

.panel-heading {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 18px;
}

.panel-index {
  display: block;
  margin: 0;
  color: var(--dashboard-teal);
}

.panel-heading h2 {
  margin: 7px 0 5px;
  font-family: "STZhongsong", "Songti SC", serif;
  font-size: 20px;
  letter-spacing: .04em;
}

.panel-heading p {
  margin: 0;
  color: #7a8394;
  font-size: 11px;
}

.pending-badge {
  padding: 5px 9px;
  border-radius: var(--radius-feature);
  color: #9b5c06;
  background: #fff2dc;
  font-size: 10px;
  font-weight: 700;
}

.todo-list {
  margin-top: 20px;
  border-top: 1px solid var(--line);
}

.todo-list button {
  width: 100%;
  min-height: 68px;
  padding: 12px 4px;
  display: grid;
  grid-template-columns: 30px minmax(0, 1fr) auto 18px;
  gap: 12px;
  align-items: center;
  text-align: left;
  border: none;
  border-bottom: 1px solid var(--line);
  color: #1d2638;
  background: transparent;
}

.todo-list button:hover .todo-copy b { color: var(--dashboard-blue); }
.todo-list button:hover > i { transform: translateX(3px); }

.todo-order {
  color: #a2a9b5;
  font: 500 10px/1 Consolas, monospace;
}

.todo-copy {
  min-width: 0;
  display: grid;
  gap: 4px;
}

.todo-copy b { font-size: 13px; }

.todo-copy small {
  overflow: hidden;
  color: #7a8394;
  font-size: 10px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.todo-list button > strong {
  min-width: 28px;
  text-align: right;
  color: #a46408;
  font: 700 20px/1 Consolas, monospace;
}

.todo-list button > i {
  color: var(--dashboard-teal);
  font-style: normal;
  transition: transform .16s ease;
}

.todo-empty {
  min-height: 228px;
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 14px;
  color: #617083;
}

.todo-empty .el-icon {
  width: 42px;
  height: 42px;
  border-radius: 50%;
  color: var(--dashboard-teal);
  background: #eaf6f3;
  font-size: 20px;
}

.todo-empty b,
.todo-empty span {
  display: block;
}

.todo-empty b { font-size: 13px; }

.todo-empty span {
  margin-top: 5px;
  color: #8991a0;
  font-size: 10px;
}

.quick-grid {
  margin-top: 20px;
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  border-top: 1px solid var(--line);
  border-left: 1px solid var(--line);
}

.quick-grid button {
  min-height: 78px;
  padding: 13px;
  display: grid;
  grid-template-columns: 31px minmax(0, 1fr) auto;
  gap: 10px;
  align-items: center;
  text-align: left;
  border: none;
  border-right: 1px solid var(--line);
  border-bottom: 1px solid var(--line);
  color: #1d2638;
  background: var(--surface-muted);
}

.quick-grid button:hover { background: #f2f8f7; }

.quick-grid .el-icon {
  width: 31px;
  height: 31px;
  color: var(--dashboard-blue);
  background: #edf1f8;
  font-size: 15px;
}

.quick-grid span {
  min-width: 0;
  display: grid;
  gap: 4px;
}

.quick-grid b { font-size: 12px; }

.quick-grid small {
  overflow: hidden;
  color: #7c8594;
  font-size: 9px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.quick-grid i {
  align-self: start;
  color: #a8aeba;
  font-size: 10px;
  font-style: normal;
}

.readiness-panel {
  padding-bottom: 0;
}

.refresh-time {
  color: #939aa7;
  font-size: 9px;
}

.readiness-list {
  margin-top: 23px;
  border-top: 1px solid var(--line);
}

.readiness-list button {
  width: 100%;
  min-height: 68px;
  padding: 14px 0;
  display: grid;
  grid-template-columns: 112px minmax(140px, 1fr) 46px 58px minmax(180px, .8fr) 54px;
  gap: 14px;
  align-items: center;
  text-align: left;
  border: none;
  border-bottom: 1px solid var(--line);
  color: #20293a;
  background: transparent;
}

.readiness-list button:hover {
  background: linear-gradient(90deg, transparent, #f7fafb 9%, #f7fafb 91%, transparent);
}

.readiness-label { font-size: 12px; font-weight: 700; }

.readiness-bar {
  height: 6px;
  overflow: hidden;
  background: #e8edf1;
}

.readiness-bar i {
  display: block;
  height: 100%;
  background: linear-gradient(90deg, var(--dashboard-blue), var(--dashboard-teal));
}

.readiness-list strong {
  text-align: right;
  font: 700 14px/1 Consolas, monospace;
}

.readiness-list small {
  color: #7d8593;
  font: 500 10px/1 Consolas, monospace;
}

.readiness-list em {
  overflow: hidden;
  color: #6f7888;
  font-size: 10px;
  font-style: normal;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.readiness-list button > b {
  text-align: right;
  color: var(--dashboard-teal);
  font-size: 10px;
}

.scope-summary {
  margin: 0 -28px;
  min-height: 59px;
  padding: 14px 28px;
  display: flex;
  align-items: center;
  gap: 0;
  color: #778090;
  background: var(--surface-muted);
  font-size: 10px;
}

.scope-summary span {
  padding: 0 20px;
  border-right: 1px solid #dfe4ea;
}

.scope-summary span:first-child { padding-left: 0; }
.scope-summary span:last-child { border-right: none; }

.scope-summary b {
  margin-right: 4px;
  color: #28344b;
  font: 700 13px/1 Consolas, monospace;
}

button:focus-visible {
  outline: 2px solid #2d8f85;
  outline-offset: 2px;
}

@media (max-width: 1100px) {
  .dashboard-work-grid {
    grid-template-columns: 1fr;
  }

  .quick-grid {
    grid-template-columns: repeat(4, minmax(0, 1fr));
  }

  .readiness-list button {
    grid-template-columns: 105px minmax(120px, 1fr) 44px 54px minmax(130px, .7fr) 48px;
    gap: 10px;
  }
}

@media (max-width: 760px) {
  .todo-panel,
  .quick-panel,
  .readiness-panel {
    padding: 21px 18px;
  }

  .quick-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }

  .readiness-list button {
    grid-template-columns: 1fr auto auto;
    gap: 8px 12px;
  }

  .readiness-label { grid-column: 1; }
  .readiness-list strong { grid-column: 2; }
  .readiness-list small { grid-column: 3; }
  .readiness-bar { grid-column: 1 / -1; grid-row: 2; }
  .readiness-list em { grid-column: 1 / 3; grid-row: 3; }
  .readiness-list button > b { grid-column: 3; grid-row: 3; }

  .scope-summary {
    margin: 0 -18px;
    padding: 13px 18px;
    display: grid;
    grid-template-columns: repeat(2, 1fr);
    gap: 9px;
  }

  .scope-summary span {
    padding: 0;
    border-right: none;
  }

  .refresh-time { display: none; }
}

@media (prefers-reduced-motion: reduce) {
  .todo-list button > i { transition: none; }
}
</style>
