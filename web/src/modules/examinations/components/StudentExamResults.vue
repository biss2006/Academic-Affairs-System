<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { metricKindValue, type OtherExamResult, type StudentExamResults } from '../otherResults'

const { t } = useI18n()
defineProps<{ mine: StudentExamResults; loading: boolean }>()

function displayResult(row: Partial<OtherExamResult>) {
  const kind = metricKindValue(row.metricKind)
  if (kind === 3) return `${row.score} / ${row.maxScore}`
  if (kind === 2) return row.level
  return row.isPassed ? t('otherExams.pass') : t('otherExams.fail')
}
</script>

<template>
  <section class="result-board">
    <div class="board-title">
      <div>
        <span class="kicker">{{ t('otherExams.summary') }}</span>
        <h2>{{ t('otherExams.myBest') }}</h2>
      </div>
      <span class="board-note">{{ t('otherExams.comparisonHint') }}</span>
    </div>
    <el-table :data="mine.best" v-loading="loading">
      <el-table-column prop="examName" :label="t('businessLabels.exam')" min-width="180"/>
      <el-table-column prop="examCode" :label="t('businessLabels.examCode')" width="130"/>
      <el-table-column prop="examDate" :label="t('businessLabels.examDate')" width="120"/>
      <el-table-column :label="t('otherExams.best')" min-width="150">
        <template #default="{ row }"><strong class="best-value">{{ displayResult(row) }}</strong></template>
      </el-table-column>
      <el-table-column prop="notes" :label="t('businessLabels.notes')" min-width="200">
        <template #default="{ row }">{{ row.notes || '—' }}</template>
      </el-table-column>
      <el-table-column prop="attemptNumber" :label="t('businessLabels.attempts')" width="100"/>
    </el-table>
    <el-empty v-if="!loading && !mine.best.length" :description="t('otherExams.emptyPublished')"/>
  </section>
  <section class="result-board history-board">
    <div class="board-title">
      <div>
        <span class="kicker">{{ t('otherExams.historyKicker') }}</span>
        <h2>{{ t('otherExams.historyTitle') }}</h2>
      </div>
      <span class="board-note">{{ t('otherExams.historyHint') }}</span>
    </div>
    <el-table :data="mine.history" v-loading="loading">
      <el-table-column prop="examName" :label="t('businessLabels.exam')" min-width="180"/>
      <el-table-column prop="examCode" :label="t('businessLabels.examCode')" width="130"/>
      <el-table-column prop="examDate" :label="t('businessLabels.examDate')" width="120"/>
      <el-table-column prop="attemptNumber" :label="t('otherExams.attemptNumber')" width="110"/>
      <el-table-column :label="t('businessLabels.result')" min-width="140">
        <template #default="{ row }">{{ displayResult(row) }}</template>
      </el-table-column>
      <el-table-column prop="notes" :label="t('businessLabels.notes')" min-width="200">
        <template #default="{ row }">{{ row.notes || '—' }}</template>
      </el-table-column>
      <el-table-column prop="publishedAt" :label="t('businessLabels.publishedAt')" width="170"/>
    </el-table>
  </section>
</template>

<style scoped>
.kicker { color:var(--teal); font-size:11px; letter-spacing:.17em; font-weight:800; }
.board-title h2 { color:var(--ink); margin:7px 0; letter-spacing:-.025em; }
.result-board { background:var(--surface); border:1px solid var(--line); border-radius:var(--radius-card); box-shadow:var(--shadow-card); margin-bottom:18px; overflow:hidden; }
.board-title { display:flex; justify-content:space-between; align-items:center; padding:20px 22px 14px; }
.board-title h2 { font-size:20px; }
.board-note { color:var(--muted); font-size:13px; }
.history-board { opacity:.96; }
.best-value { color:var(--navy); font-variant-numeric:tabular-nums; }
@media (max-width:760px) {
  .board-title { display:block; }
  .board-note { display:block; margin-top:5px; }
}
</style>
