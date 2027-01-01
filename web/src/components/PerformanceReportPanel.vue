<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Connection, RefreshRight, TopRight } from '@element-plus/icons-vue'
import { ElMessage } from 'element-plus'
import * as echarts from 'echarts/core'
import { LineChart } from 'echarts/charts'
import {
  GridComponent,
  LegendComponent,
  TooltipComponent,
} from 'echarts/components'
import { CanvasRenderer } from 'echarts/renderers'
import http, { apiErrorMessage } from '../api/http'

echarts.use([
  LineChart,
  GridComponent,
  LegendComponent,
  TooltipComponent,
  CanvasRenderer,
])

type ReportStatus = 'ready' | 'not_configured' | 'unavailable'
type ReportRange = '15m' | '1h' | '24h' | '7d'

interface PerformanceHeadline {
  requestCount?: number
  requestP95Milliseconds?: number
  serverErrorRatePercent?: number
  databaseP95Milliseconds?: number
  slowDatabaseCommandCount?: number
  failedDatabaseCommandCount?: number
}

interface TimelinePoint {
  timestamp: string
  requestsPerSecond?: number
  requestP95Milliseconds?: number
}

interface RankingItem {
  name: string
  p95Milliseconds?: number
  requestCount?: number
  exceptionalCount?: number
}

interface PerformanceReport {
  status: ReportStatus
  range: ReportRange
  from?: string
  to?: string
  generatedAt: string
  dataSource: string
  dashboardUrl?: string
  detail?: string
  headline?: PerformanceHeadline
  timeline: TimelinePoint[]
  endpoints: RankingItem[]
  databaseQueries: RankingItem[]
}

const { locale, t } = useI18n()
const rangeOptions = computed(() => (['15m', '1h', '24h', '7d'] as ReportRange[]).map(value => ({ value, label: t(`performance.ranges.${value}`) })))

const range = ref<ReportRange>('1h')
const loading = ref(true)
const report = ref<PerformanceReport>()
const chartElement = ref<HTMLElement>()
let chart: echarts.ECharts | undefined
let resizeObserver: ResizeObserver | undefined

const hasSamples = computed(() =>
  Boolean(report.value?.headline) &&
  (report.value?.timeline.length ?? 0) > 0,
)

const operatingNote = computed(() => {
  const headline = report.value?.headline
  if (!headline) return t('performance.notes.waiting')
  if ((headline.failedDatabaseCommandCount ?? 0) > 0)
    return t('performance.notes.failedDatabase')
  if ((headline.serverErrorRatePercent ?? 0) >= 1)
    return t('performance.notes.serverErrors')
  if ((headline.slowDatabaseCommandCount ?? 0) > 0)
    return t('performance.notes.slowQueries')
  return t('performance.notes.healthy')
})

function formatNumber(value?: number, digits = 0) {
  if (value == null || !Number.isFinite(value)) return '—'
  return value.toLocaleString(locale.value, {
    maximumFractionDigits: digits,
    minimumFractionDigits: digits,
  })
}

function formatTime(value?: string) {
  if (!value) return '—'
  return new Date(value).toLocaleString(locale.value, {
    hour12: false,
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
  })
}

function formatAxisTime(value: string) {
  return new Date(value).toLocaleString(locale.value, {
    hour12: false,
    month: range.value === '7d' ? '2-digit' : undefined,
    day: range.value === '7d' ? '2-digit' : undefined,
    hour: '2-digit',
    minute: '2-digit',
  })
}

function metricWidth(value?: number, rows: RankingItem[] = []) {
  if (value == null || value <= 0) return '0%'
  const maximum = Math.max(
    ...rows.map((row) => row.p95Milliseconds ?? 0),
    value,
  )
  return `${Math.max(4, value / maximum * 100)}%`
}

async function loadReport() {
  loading.value = true
  try {
    const { data } = await http.get<PerformanceReport>(
      '/operations/performance',
      { params: { range: range.value } },
    )
    report.value = data
    await nextTick()
    renderChart()
  } catch (error) {
    report.value = {
      status: 'unavailable',
      range: range.value,
      generatedAt: new Date().toISOString(),
      dataSource: 'prometheus',
      detail: apiErrorMessage(error),
      timeline: [],
      endpoints: [],
      databaseQueries: [],
    }
    ElMessage.error(apiErrorMessage(error))
    disposeChart()
  } finally {
    loading.value = false
  }
}

function renderChart() {
  disposeChart()
  if (!chartElement.value || !report.value?.timeline.length) return
  chart = echarts.init(chartElement.value)
  const times = report.value.timeline.map((point) =>
    formatAxisTime(point.timestamp),
  )
  chart.setOption({
    animationDuration: 420,
    color: ['#1f7468', '#b47722'],
    grid: { left: 50, right: 54, top: 54, bottom: 38 },
    legend: {
      top: 4,
      left: 0,
      itemWidth: 18,
      itemHeight: 3,
      textStyle: {
        color: '#53636d',
        fontFamily: '"Cascadia Mono", Consolas, monospace',
        fontSize: 10,
      },
    },
    tooltip: {
      trigger: 'axis',
      backgroundColor: 'rgba(30, 41, 50, 0.94)',
      borderWidth: 0,
      textStyle: { color: '#fff', fontSize: 12 },
      valueFormatter: (value: unknown) =>
        typeof value === 'number' ? value.toFixed(2) : '—',
    },
    xAxis: {
      type: 'category',
      boundaryGap: false,
      data: times,
      axisLine: { lineStyle: { color: '#cbd4d7' } },
      axisTick: { show: false },
      axisLabel: { color: '#79878f', fontSize: 10, hideOverlap: true },
    },
    yAxis: [
      {
        type: 'value',
        name: t('performance.requestsPerSecond'),
        nameTextStyle: { color: '#63727b', fontSize: 10 },
        splitLine: { lineStyle: { color: '#e8edef', type: 'dashed' } },
        axisLabel: { color: '#79878f', fontSize: 10 },
      },
      {
        type: 'value',
        name: 'P95 / ms',
        nameTextStyle: { color: '#8b6b36', fontSize: 10 },
        splitLine: { show: false },
        axisLabel: { color: '#8b6b36', fontSize: 10 },
      },
    ],
    series: [
      {
        name: t('performance.requestRate'),
        type: 'line',
        smooth: 0.22,
        symbol: 'none',
        lineStyle: { width: 2 },
        areaStyle: { color: 'rgba(31, 116, 104, 0.10)' },
        data: report.value.timeline.map(
          (point) => point.requestsPerSecond ?? null,
        ),
      },
      {
        name: t('performance.endpointP95'),
        type: 'line',
        yAxisIndex: 1,
        smooth: 0.22,
        symbol: 'none',
        lineStyle: { width: 1.5 },
        data: report.value.timeline.map(
          (point) => point.requestP95Milliseconds ?? null,
        ),
      },
    ],
  })
  resizeObserver = new ResizeObserver(() => chart?.resize())
  resizeObserver.observe(chartElement.value)
}

function disposeChart() {
  resizeObserver?.disconnect()
  resizeObserver = undefined
  chart?.dispose()
  chart = undefined
}

watch(range, loadReport)
onMounted(loadReport)
onUnmounted(disposeChart)
</script>

<template>
  <section class="performance-panel" aria-labelledby="performance-title">
    <header class="performance-heading">
      <div>
        <span>{{ t('displayLabels.performanceRail') }} {{ report?.dataSource?.toUpperCase() || t('displayLabels.prometheus') }}</span>
        <h3 id="performance-title">{{ t('performance.title') }}</h3><p>{{ t('performance.description') }}</p>
      </div>
      <div class="performance-actions">
        <div class="range-switch" :aria-label="t('performance.rangeAria')">
          <button
            v-for="item in rangeOptions"
            :key="item.value"
            type="button"
            :class="{ active: range === item.value }"
            :aria-pressed="range === item.value"
            @click="range = item.value"
          >
            {{ item.label }}
          </button>
        </div>
        <el-button
          circle
          :icon="RefreshRight"
          :loading="loading"
          :aria-label="t('performance.refreshAria')"
          @click="loadReport"
        />
      </div>
    </header>

    <div v-if="loading && !report" class="performance-loading">
      <el-skeleton :rows="5" animated />
    </div>

    <div
      v-else-if="report?.status !== 'ready'"
      :class="`is-${report?.status || 'unavailable'}`"
      class="source-state"
    >
      <el-icon><Connection /></el-icon>
      <div>
        <strong>
          {{ t(report?.status === 'not_configured' ? 'performance.notConfigured' : 'performance.unavailable') }}
        </strong>
        <p>{{ report?.detail }}</p>
        <small>
          {{ t('performance.fallbackNote') }}
        </small>
      </div>
      <a
        v-if="report?.dashboardUrl"
        :href="report.dashboardUrl"
        target="_blank"
        rel="noreferrer"
      >
        {{ t('performance.openDashboard') }}
        <el-icon><TopRight /></el-icon>
      </a>
    </div>

    <template v-else>
      <div class="performance-strip">
        <div class="strip-lead">
          <span>{{ t('performance.sampleConclusion') }}</span>
          <strong>{{ operatingNote }}</strong>
          <small>
            {{ formatTime(report.from) }} — {{ formatTime(report.to) }}
          </small>
        </div>
        <dl>
          <div>
            <dt>{{ t('performance.requestCount') }}</dt>
            <dd>{{ formatNumber(report.headline?.requestCount) }}</dd>
          </div>
          <div>
            <dt>{{ t('performance.endpointP95') }}</dt>
            <dd>{{ formatNumber(report.headline?.requestP95Milliseconds, 1) }}<small>{{ t('displayLabels.milliseconds') }}</small></dd>
          </div>
          <div>
            <dt>{{ t('performance.errorRate') }}</dt>
            <dd>{{ formatNumber(report.headline?.serverErrorRatePercent, 2) }}<small>%</small></dd>
          </div>
          <div>
            <dt>{{ t('performance.databaseP95') }}</dt>
            <dd>{{ formatNumber(report.headline?.databaseP95Milliseconds, 1) }}<small>{{ t('displayLabels.milliseconds') }}</small></dd>
          </div>
          <div>
            <dt>{{ t('performance.slowQueries') }}</dt>
            <dd>{{ formatNumber(report.headline?.slowDatabaseCommandCount) }}</dd>
          </div>
          <div>
            <dt>{{ t('performance.queryFailures') }}</dt>
            <dd>{{ formatNumber(report.headline?.failedDatabaseCommandCount) }}</dd>
          </div>
        </dl>
      </div>

      <div v-if="hasSamples" class="performance-rail">
        <div ref="chartElement" class="rail-chart" :aria-label="t('performance.chartAria')" />
      </div>
      <div v-else class="samples-empty">
        {{ t('performance.noSamples') }}
      </div>

      <div class="rankings">
        <article class="ranking-board">
          <div class="ranking-heading">
            <div>
              <span>{{ t('displayLabels.httpRoutes') }}</span>
              <h4>{{ t('performance.endpointRanking') }}</h4>
            </div>
            <small>{{ t('performance.endpointMetrics') }}</small>
          </div>
          <div v-if="report.endpoints.length" class="ranking-list">
            <div
              v-for="(item, index) in report.endpoints"
              :key="item.name"
              class="ranking-row"
            >
              <b>{{ String(index + 1).padStart(2, '0') }}</b>
              <div>
                <strong :title="item.name">{{ item.name }}</strong>
                <span>
                  <i
                    :style="{ width: metricWidth(item.p95Milliseconds, report.endpoints) }"
                  />
                </span>
              </div>
              <dl>
                <dd>{{ formatNumber(item.p95Milliseconds, 1) }} {{ t('displayLabels.milliseconds') }}</dd>
                <dt>{{ t('performance.endpointCounts', { count: formatNumber(item.requestCount), errors: formatNumber(item.exceptionalCount) }) }}</dt>
              </dl>
            </div>
          </div>
          <p v-else class="ranking-empty">{{ t('performance.noEndpoints') }}</p>
        </article>

        <article class="ranking-board database-board">
          <div class="ranking-heading">
            <div>
              <span>{{ t('displayLabels.databaseQueries') }}</span>
              <h4>{{ t('performance.databaseRanking') }}</h4>
            </div>
            <small>{{ t('performance.databaseMetrics') }}</small>
          </div>
          <div v-if="report.databaseQueries.length" class="ranking-list">
            <div
              v-for="(item, index) in report.databaseQueries"
              :key="item.name"
              class="ranking-row"
            >
              <b>{{ String(index + 1).padStart(2, '0') }}</b>
              <div>
                <strong :title="item.name">{{ item.name }}</strong>
                <span>
                  <i
                    :style="{ width: metricWidth(item.p95Milliseconds, report.databaseQueries) }"
                  />
                </span>
              </div>
              <dl>
                <dd>{{ formatNumber(item.p95Milliseconds, 1) }} {{ t('displayLabels.milliseconds') }}</dd>
                <dt>{{ t('performance.databaseCounts', { count: formatNumber(item.requestCount), slow: formatNumber(item.exceptionalCount) }) }}</dt>
              </dl>
            </div>
          </div>
          <p v-else class="ranking-empty">{{ t('performance.noDatabase') }}</p>
        </article>
      </div>

      <footer class="performance-foot">
        <span>{{ t('performance.generatedAt', { date: formatTime(report.generatedAt) }) }}</span>
        <a
          v-if="report.dashboardUrl"
          :href="report.dashboardUrl"
          target="_blank"
          rel="noreferrer"
        >
          {{ t('performance.viewTraces') }}
          <el-icon><TopRight /></el-icon>
        </a>
      </footer>
    </template>
  </section>
</template>

<style scoped src="./PerformanceReportPanel.css"></style>
