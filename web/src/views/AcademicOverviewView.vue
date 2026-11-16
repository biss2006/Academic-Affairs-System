<script setup lang="ts">
import { nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { DataAnalysis, Refresh } from '@element-plus/icons-vue'
import * as echarts from 'echarts/core'
import { LineChart } from 'echarts/charts'
import { AriaComponent, GridComponent, LegendComponent, TooltipComponent } from 'echarts/components'
import { CanvasRenderer } from 'echarts/renderers'
import http, { apiErrorMessage } from '../api/http'

echarts.use([AriaComponent, CanvasRenderer, GridComponent, LegendComponent, LineChart, TooltipComponent])

const loading = ref(false)
const { locale, t } = useI18n()
const overview = ref<any | null>(null)
const trendElement = ref<HTMLElement>()
let trendChart: echarts.ECharts | undefined

const metricRows = () => {
  const metrics = overview.value?.metrics
  if (!metrics) return []
  return [
    { key: 'gpa', label: 'GPA', hint: t('academicOverview.metric.gpaHint'), metric: metrics.gpa },
    { key: 'weighted', label: t('academicOverview.metric.weighted'), hint: t('academicOverview.metric.weightedHint'), metric: metrics.weightedAverageScore },
    { key: 'average', label: t('academicOverview.metric.average'), hint: t('academicOverview.metric.averageHint'), metric: metrics.averageScore },
  ]
}

function value(metric: any) {
  return metric?.value == null ? '—' : Number(metric.value).toFixed(2)
}

function rank(rank: any) {
  if (!rank?.peerCount) return '—'
  return rank.rank == null ? t('academicOverview.rankPending', { count: rank.peerCount }) : `${rank.rank} / ${rank.peerCount}`
}

function drawTrend() {
  if (!trendElement.value) return
  trendChart?.dispose()
  const trend = overview.value?.termTrend ?? []
  if (!trend.length) return
  trendChart = echarts.init(trendElement.value)
  trendChart.setOption({
    animationDuration: 520,
    aria: { enabled: true },
    color: ['#315a9b', '#25816e', '#d07a28'],
    grid: { top: 56, right: 54, bottom: 58, left: 54, containLabel: true },
    legend: { top: 12, data: ['GPA', t('academicOverview.metric.weighted'), t('academicOverview.metric.average')] },
    tooltip: {
      trigger: 'axis',
      valueFormatter: (value: number | string) => value == null ? '—' : Number(value).toFixed(2),
      axisPointer: { type: 'line' },
    },
    xAxis: {
      type: 'category',
      boundaryGap: false,
      data: trend.map((item: any) => item.termName),
      axisLabel: { interval: 0, rotate: trend.length > 5 ? 28 : 0 },
    },
    yAxis: [
      { type: 'value', name: 'GPA', min: 0, max: 4, interval: 1 },
      { type: 'value', name: t('academicOverview.scoreAxis'), min: 0, max: 100, interval: 20 },
    ],
    series: [
      { name: 'GPA', type: 'line', yAxisIndex: 0, smooth: true, connectNulls: false, data: trend.map((item: any) => item.gpa), symbolSize: 8 },
      { name: t('academicOverview.metric.weighted'), type: 'line', yAxisIndex: 1, smooth: true, connectNulls: false, data: trend.map((item: any) => item.weightedAverageScore), symbolSize: 8 },
      { name: t('academicOverview.metric.average'), type: 'line', yAxisIndex: 1, smooth: true, connectNulls: false, data: trend.map((item: any) => item.averageScore), symbolSize: 8 },
    ],
  })
}

async function load() {
  loading.value = true
  try {
    overview.value = (await http.get('/grades/student/academic-overview')).data
    await nextTick()
    drawTrend()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

onMounted(load)
watch(locale, async () => {
  await nextTick()
  drawTrend()
})
onMounted(() => window.addEventListener('resize', resizeTrend))
onBeforeUnmount(() => {
  window.removeEventListener('resize', resizeTrend)
  trendChart?.dispose()
})

function resizeTrend() {
  trendChart?.resize()
}
</script>

<template>
  <div class="page-stack academic-overview-page" v-loading="loading">
    <section class="page-intro">
      <div>
        <span class="section-kicker">ACADEMIC PERFORMANCE</span>
        <h2>{{ t('academicOverview.title') }}</h2>
        <p>{{ t('academicOverview.description') }}</p>
      </div>
      <el-button :icon="Refresh" @click="load">{{ t('common.refresh') }}</el-button>
    </section>

    <section class="overview-note">
      <el-icon><DataAnalysis /></el-icon>
      <span v-if="overview?.isRefreshing">{{ t('academicOverview.refreshing') }}</span>
      <span v-else>{{ t('academicOverview.note') }}</span>
    </section>

    <section class="overview-card">
      <header>
        <div>
          <span>ALL PUBLISHED COURSES</span>
          <h3>{{ t('academicOverview.courseCount', { count: overview?.courseCount ?? 0 }) }}</h3>
        </div>
        <small>{{ t('academicOverview.publishedOnly') }}</small>
      </header>
      <el-table :data="metricRows()" class="overview-table" :empty-text="t('academicOverview.empty')">
        <el-table-column :label="t('academicOverview.columns.metric')" min-width="210">
          <template #default="{ row }"><strong>{{ row.label }}</strong><small>{{ row.hint }}</small></template>
        </el-table-column>
        <el-table-column :label="t('academicOverview.columns.score')" min-width="140" align="center">
          <template #default="{ row }"><b class="metric-value">{{ value(row.metric) }}</b></template>
        </el-table-column>
        <el-table-column :label="t('academicOverview.columns.classRank')" min-width="145" align="center">
          <template #default="{ row }">{{ rank(row.metric.classRank) }}</template>
        </el-table-column>
        <el-table-column :label="t('academicOverview.columns.majorRank')" min-width="145" align="center">
          <template #default="{ row }">{{ rank(row.metric.majorRank) }}</template>
        </el-table-column>
        <el-table-column :label="t('academicOverview.columns.collegeRank')" min-width="145" align="center">
          <template #default="{ row }">{{ rank(row.metric.collegeRank) }}</template>
        </el-table-column>
      </el-table>
    </section>

    <section class="trend-card">
      <header>
        <div>
          <span>TERM-BY-TERM TREND</span>
          <h3>{{ t('academicOverview.trendTitle') }}</h3>
        </div>
        <small>{{ t('academicOverview.trendHint') }}</small>
      </header>
      <div v-if="overview?.termTrend?.length" ref="trendElement" class="term-trend-chart" />
      <el-empty v-else :description="t('academicOverview.trendEmpty')" />
    </section>
  </div>
</template>

<style scoped>
.academic-overview-page { max-width: 1180px; }
.overview-note { display: flex; align-items: flex-start; gap: 10px; padding: 13px 16px; color: #35506f; background: #edf5fc; border: 1px solid #cbddec; border-radius: var(--radius-control); font-size: 13px; line-height: 1.6; }
.overview-note .el-icon { flex: 0 0 auto; margin-top: 3px; color: #315a9b; font-size: 17px; }
.overview-card { overflow: hidden; background: var(--surface); border: 1px solid var(--line); border-radius: var(--radius-card); box-shadow: 0 5px 18px rgb(31 66 112 / 6%); }
.overview-card header { display: flex; align-items: end; justify-content: space-between; gap: 16px; padding: 20px 22px; border-bottom: 1px solid var(--line); background: linear-gradient(110deg, #f7faff, #fff); }
.overview-card header span { color: #527199; font: 700 10px/1.2 system-ui, sans-serif; letter-spacing: .12em; }
.overview-card h3 { margin: 5px 0 0; color: var(--ink); font-size: 18px; }
.overview-card header small { max-width: 420px; color: var(--muted); text-align: right; line-height: 1.5; }
.overview-table :deep(.cell) { white-space: normal; }
.overview-table strong { display: block; color: var(--ink); font-size: 14px; }
.overview-table small { display: block; margin-top: 3px; color: var(--muted); font-size: 11px; }
.metric-value { color: #1e518e; font: 700 22px/1 Consolas, monospace; }
.trend-card { overflow: hidden; background: var(--surface); border: 1px solid var(--line); border-radius: var(--radius-card); box-shadow: 0 5px 18px rgb(31 66 112 / 6%); }
.trend-card header { display: flex; align-items: end; justify-content: space-between; gap: 16px; padding: 20px 22px 14px; }
.trend-card header span { color: #527199; font: 700 10px/1.2 system-ui, sans-serif; letter-spacing: .12em; }
.trend-card h3 { margin: 5px 0 0; color: var(--ink); font-size: 18px; }
.trend-card header small { color: var(--muted); line-height: 1.5; text-align: right; }
.term-trend-chart { width: 100%; height: 360px; }
@media (max-width: 700px) { .overview-card header { align-items: flex-start; flex-direction: column; } .overview-card header small { text-align: left; } }
</style>
