<script setup lang="ts">
import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";
const { t, locale } = useI18n();
import { computed, onMounted, onUnmounted, ref, watch } from "vue";
import { Download, Search } from "@element-plus/icons-vue";
import { ElMessage } from "element-plus";
import { downloadApiFile } from "../../../api/excel";
import * as echarts from "echarts/core";
import { LineChart, PieChart } from "echarts/charts";
import {
  GridComponent,
  LegendComponent,
  TooltipComponent,
} from "echarts/components";
import { CanvasRenderer } from "echarts/renderers";
import http, { apiErrorMessage } from "../../../api/http";
echarts.use([
  LineChart,
  PieChart,
  GridComponent,
  LegendComponent,
  TooltipComponent,
  CanvasRenderer,
]);


interface StudentAttendance {
  studentNumber: string;
  studentName: string;
  className: string;
  absentCount: number;
  lateCount: number;
  attendanceRate: number | null;
}

interface AttendanceStatistics {
  course: { courseName: string; courseCode: string; taskNumber: string; termName: string };
  summary: {
    overallAttendanceRate: number | null;
    studentCount: number;
    submittedSheetCount: number;
    perfectAttendanceCount: number;
    abnormalStudentCount: number;
    recordCount: number;
  };
  students: StudentAttendance[];
  statusDistribution: { status: string | number; count: number }[];
  sessions: { attendanceDate: string; attendanceRate: number | null }[];
}

const { selectedTask, statusLabel, normalizeStatus } = defineProps<{
  selectedTask: { id: string; taskNumber: string } | null;
  statusLabel: (status: string | number) => string;
  normalizeStatus: (status: string | number) => string;
}>();
const studentKeyword = defineModel<string>("studentKeyword", { required: true });
const classFilter = defineModel<string>("classFilter", { required: true });
const attentionFilter = defineModel<string>("attentionFilter", { required: true });
const statistics = ref<AttendanceStatistics>();
const failed = ref(false);
const retry = ref(0);
const statisticsLoading = ref(false);
const statusChartEl = ref<HTMLElement>();
const trendChartEl = ref<HTMLElement>();
const chartInstances: echarts.ECharts[] = [];
const classOptions = computed(() => {
  const names = (statistics.value?.students ?? []).map(
    (item) => item.className,
  );
  return [...new Set<string>(names)].sort((a, b) =>
    a.localeCompare(b, getDisplayLocale()),
  );
});

const filteredStudents = computed(() => {
  const keyword = studentKeyword.value.trim().toLocaleLowerCase();
  return (statistics.value?.students ?? []).filter((student) => {
    if (keyword) {
      const text =
        `${student.studentNumber} ${student.studentName}`.toLocaleLowerCase();
      if (!text.includes(keyword)) return false;
    }
    if (classFilter.value && student.className !== classFilter.value)
      return false;
    if (
      attentionFilter.value === "abnormal" &&
      student.absentCount === 0 &&
      student.lateCount === 0
    )
      return false;
    if (
      attentionFilter.value === "below90" &&
      (student.attendanceRate === null || student.attendanceRate >= 90)
    )
      return false;
    return true;
  });
});


watch([() => selectedTask, retry], async ([task], _, onCleanup) => {
  statistics.value = undefined;
  failed.value = false;
  statisticsLoading.value = !!task;
  if (!task) return;
  const controller = new AbortController();
  const { signal } = controller;
  onCleanup(() => controller.abort());
  try {
    const { data } = await http.get<AttendanceStatistics>(
      `/attendance/tasks/${task.id}/statistics`, { signal },
    );
    if (!signal.aborted) statistics.value = data;
  } catch (error) {
    if (signal.aborted) return;
    failed.value = true;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    if (!signal.aborted) statisticsLoading.value = false;
  }
}, { immediate: true });

async function exportStatistics() {
  if (!selectedTask) return;
  try {
    await downloadApiFile(
      `/attendance/tasks/${selectedTask.id}/statistics.xlsx`,
      t("teacherAttendanceScript.statisticsFile", {
        number: selectedTask.taskNumber,
      }),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function distributionClass(status: string | number) {
  return `status-${normalizeStatus(status).toLocaleLowerCase()}`;
}

function formatRate(value: number | null | undefined) {
  return value === null || value === undefined
    ? t("teacherAttendanceScript.notAvailable")
    : `${value.toFixed(1)}%`;
}

function rateClass(value: number | null) {
  if (value === null) return "no-rate";
  if (value < 80) return "low-rate";
  if (value < 90) return "mid-rate";
  return "good-rate";
}

function statusShare(count: number) {
  const total = statistics.value?.summary?.recordCount ?? 0;
  return total > 0 ? `${(count * 100) / total}%` : "0%";
}

function formatChartDate(value: string) {
  return new Intl.DateTimeFormat(getDisplayLocale(), {
    month: "numeric",
    day: "numeric",
  }).format(new Date(value));
}

function disposeCharts() {
  chartInstances.splice(0).forEach((chart) => chart.dispose());
}

function renderStatisticsCharts() {
  disposeCharts();
  if (!statistics.value || statistics.value.summary.submittedSheetCount === 0)
    return;

  const palette = ["#2d8975", "#b34e48", "#c78724", "#79579a", "#718096"];
  if (statusChartEl.value) {
    const chart = echarts.init(statusChartEl.value);
    chart.setOption({
      color: palette,
      tooltip: {
        trigger: "item",
        formatter: `{b}<br/>{c} ${t("teacherAttendanceScript.chartCount")} · {d}%`,
      },
      legend: {
        bottom: 0,
        itemWidth: 10,
        itemHeight: 10,
        textStyle: { color: "#5f6b7a", fontSize: 11 },
      },
      series: [
        {
          name: t("teacherAttendanceScript.attendanceStatus"),
          type: "pie",
          radius: ["54%", "74%"],
          center: ["50%", "44%"],
          avoidLabelOverlap: true,
          label: {
            formatter: "{b}\n{d}%",
            color: "#344054",
            fontSize: 11,
            lineHeight: 16,
          },
          labelLine: { length: 10, length2: 8 },
          data: statistics.value.statusDistribution.map((item) => ({
            name: statusLabel(item.status),
            value: item.count,
          })),
        },
      ],
    });
    chartInstances.push(chart);
  }

  if (trendChartEl.value) {
    const chart = echarts.init(trendChartEl.value);
    chart.setOption({
      color: ["#176b87"],
      tooltip: {
        trigger: "axis",
        valueFormatter: (value: unknown) =>
          value === null
            ? t("teacherAttendanceScript.notAvailable")
            : `${value}%`,
      },
      grid: { left: 42, right: 18, top: 18, bottom: 48 },
      xAxis: {
        type: "category",
        boundaryGap: false,
        data: statistics.value.sessions.map((item) =>
          formatChartDate(item.attendanceDate),
        ),
        axisLine: { lineStyle: { color: "#d8dee7" } },
        axisLabel: { color: "#667085", fontSize: 10 },
      },
      yAxis: {
        type: "value",
        min: 0,
        max: 100,
        interval: 25,
        axisLabel: { formatter: "{value}%", color: "#667085", fontSize: 10 },
        splitLine: { lineStyle: { color: "#edf0f4" } },
      },
      series: [
        {
          name: t("teacherAttendanceScript.attendanceRate"),
          type: "line",
          smooth: 0.25,
          symbolSize: 7,
          data: statistics.value.sessions.map(
            (item) => item.attendanceRate,
          ),
          lineStyle: { width: 3 },
          areaStyle: { color: "rgba(23, 107, 135, 0.10)" },
        },
      ],
    });
    chartInstances.push(chart);
  }
}

function resizeCharts() {
  chartInstances.forEach((chart) => chart.resize());
}

watch([statistics, locale], renderStatisticsCharts, { flush: "post" });
onMounted(() => window.addEventListener("resize", resizeCharts));
onUnmounted(() => {
  window.removeEventListener("resize", resizeCharts);
  disposeCharts();
});
</script>

<template>
  <main class="attendance-statistics" v-loading="statisticsLoading">
    <el-empty
      v-if="!selectedTask"
      :description="
        t('attendanceBatch.selectATeachingClassToViewStatistics')
      "
    />
    <el-button v-else-if="failed" @click="retry++">{{ t("common.reload") }}</el-button>
    <template v-else-if="statistics">
      <header class="statistics-head">
        <div>
          <span>{{ t("attendanceBatch.courseAttendanceRecord") }}</span>
          <strong>{{ statistics.course.courseName }}</strong>
          <small
            >{{ statistics.course.courseCode }} ·
            {{ statistics.course.taskNumber }} ·
            {{ statistics.course.termName }}</small
          >
        </div>
        <el-button
          :icon="Download"
          type="primary"
          plain
          @click="exportStatistics"
        >
          {{ t("attendanceBatch.exportStatisticsToExcel") }}
        </el-button>
      </header>

      <section class="summary-ledger">
        <div class="rate-signal">
          <span>{{
            t("attendanceBatch.overallCourseAttendanceRate")
          }}</span>
          <strong>{{
            formatRate(statistics.summary.overallAttendanceRate)
          }}</strong>
          <small>{{
            t("attendanceBatch.presentAndLateBothCountAsAttendance")
          }}</small>
        </div>
        <div class="summary-facts">
          <div>
            <b>{{ statistics.summary.studentCount }}</b
            ><span>{{ t("attendanceBatch.students") }}</span>
          </div>
          <div>
            <b>{{ statistics.summary.submittedSheetCount }}</b
            ><span>{{ t("attendanceBatch.submittedSessions") }}</span>
          </div>
          <div>
            <b>{{ statistics.summary.perfectAttendanceCount }}</b
            ><span>{{
              t("attendanceBatch.studentsWithPerfectAttendance")
            }}</span>
          </div>
          <div>
            <b>{{ statistics.summary.abnormalStudentCount }}</b
            ><span>{{ t("attendanceBatch.studentsAbsentOrLate") }}</span>
          </div>
        </div>
        <div
          class="status-rail"
          :aria-label="t('attendanceBatch.attendanceStatusDistribution')"
        >
          <span
            v-for="item in statistics.statusDistribution"
            :key="item.status"
            :class="distributionClass(item.status)"
            :style="{ width: statusShare(item.count) }"
            :title="
              t('teacherAttendanceTemplate.labelCountRecords', {
                label: statusLabel(item.status),
                count: item.count,
              })
            "
          />
        </div>
        <p>
          {{
            t(
              "attendanceBatch.onlySubmittedSessionsAreCountedExemptStudentsAreExcludedFromRequiredAttendanceLeaveCountsAsRequiredButNotAttended",
            )
          }}
        </p>
      </section>

      <template v-if="statistics.summary.submittedSheetCount > 0">
        <section class="statistics-charts">
          <article>
            <header>
              <strong>{{
                t("teacherAttendanceTemplate.attendanceStatusDistribution")
              }}</strong>
              <span>{{
                t("teacherAttendanceTemplate.countRecordsTotal", {
                  count: statistics.summary.recordCount,
                })
              }}</span>
            </header>
            <div ref="statusChartEl" class="statistics-chart" />
          </article>
          <article>
            <header>
              <strong>{{
                t("teacherAttendanceTemplate.attendanceRateBySession")
              }}</strong>
              <span>{{
                t("teacherAttendanceTemplate.shownInAttendanceDateOrder")
              }}</span>
            </header>
            <div ref="trendChartEl" class="statistics-chart" />
          </article>
        </section>
      </template>
      <div v-else class="statistics-empty">
        <strong>{{
          t("teacherAttendanceTemplate.noStatisticsAvailableYet")
        }}</strong>
        <span>{{
          t(
            "teacherAttendanceTemplate.statusDistributionAndAttendanceTrendsAppearAfterTheFirstSheetIsSubmitted",
          )
        }}</span>
      </div>

      <section class="student-statistics">
        <header>
          <div>
            <strong>{{
              t("teacherAttendanceTemplate.studentAttendanceDetails")
            }}</strong>
            <span>{{
              t(
                "teacherAttendanceTemplate.showingShownTotalStudentsLowestAttendanceFirst",
                {
                  shown: filteredStudents.length,
                  total: statistics.students.length,
                },
              )
            }}</span>
          </div>
          <div class="student-filters">
            <el-input
              v-model="studentKeyword"
              :prefix-icon="Search"
              clearable
              :placeholder="t('batchBusiness.searchStudentNumberOrName')"
            />
            <el-select
              v-model="classFilter"
              clearable
              :placeholder="t('businessLabels.allClasses')"
            >
              <el-option
                v-for="name in classOptions"
                :key="name"
                :label="name"
                :value="name"
              />
            </el-select>
            <el-select
              v-model="attentionFilter"
              clearable
              :placeholder="t('batchBusiness.allStudents')"
            >
              <el-option
                :label="t('attendanceBatch.studentsAbsentOrLate')"
                value="abnormal"
              />
              <el-option
                :label="t('batchBusiness.attendanceBelow90')"
                value="below90"
              />
            </el-select>
          </div>
        </header>
        <el-table :data="filteredStudents" size="small" max-height="520">
          <el-table-column
            prop="studentNumber"
            :label="t('businessLabels.studentNumber')"
            width="128"
            fixed
          >
            <template #default="{ row }">
              <span class="registry-number">{{ row.studentNumber }}</span>
            </template>
          </el-table-column>
          <el-table-column
            prop="studentName"
            :label="t('businessLabels.name')"
            width="105"
            fixed
          />
          <el-table-column
            prop="className"
            :label="t('businessLabels.administrativeClass')"
            min-width="145"
            show-overflow-tooltip
          />
          <el-table-column
            :label="t('batchBusiness.attendanceRate')"
            min-width="180"
            sortable
            :sort-method="
              (a: StudentAttendance, b: StudentAttendance) =>
                (a.attendanceRate ?? 101) - (b.attendanceRate ?? 101)
            "
          >
            <template #default="{ row }">
              <div
                class="student-rate"
                :class="rateClass(row.attendanceRate)"
              >
                <div>
                  <span :style="{ width: `${row.attendanceRate ?? 0}%` }" />
                </div>
                <b>{{ formatRate(row.attendanceRate) }}</b>
              </div>
            </template>
          </el-table-column>
          <el-table-column
            prop="presentCount"
            :label="t('businessLabels.present')"
            width="72"
            sortable
          />
          <el-table-column
            prop="absentCount"
            :label="t('businessLabels.absent')"
            width="76"
            sortable
          >
            <template #default="{ row }">
              <el-tag v-if="row.absentCount" size="small" type="danger">{{
                row.absentCount
              }}</el-tag>
              <span v-else>0</span>
            </template>
          </el-table-column>
          <el-table-column
            prop="lateCount"
            :label="t('businessLabels.late')"
            width="76"
            sortable
          >
            <template #default="{ row }">
              <el-tag v-if="row.lateCount" size="small" type="warning">{{
                row.lateCount
              }}</el-tag>
              <span v-else>0</span>
            </template>
          </el-table-column>
          <el-table-column
            prop="leaveCount"
            :label="t('businessLabels.leave')"
            width="72"
            sortable
          />
          <el-table-column
            prop="excusedCount"
            :label="t('attendanceBatch.exempt')"
            width="72"
            sortable
          />
          <el-table-column
            prop="requiredCount"
            :label="t('batchBusiness.requiredAttendance')"
            width="72"
            sortable
          />
        </el-table>
      </section>
    </template>
  </main>
</template>

<style scoped>
.attendance-statistics {
  min-width: 0;
  overflow: hidden;
  background: var(--surface-muted);
}
.statistics-head {
  min-height: 76px;
  padding: 14px 20px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  border-bottom: 1px solid var(--line);
  background: white;
}
.statistics-head > div {
  display: grid;
  gap: 2px;
}
.statistics-head span {
  color: #176b87;
  font-size: 10px;
  font-weight: 800;
  letter-spacing: 0.12em;
}
.statistics-head strong {
  color:var(--ink);
  font-size: 18px;
}
.statistics-head small {
  color: var(--muted);
  font-size: 11px;
}
.summary-ledger {
  display: grid;
  grid-template-columns: minmax(210px, 0.65fr) minmax(420px, 1.35fr);
  border-bottom: 1px solid var(--line);
  background: white;
}
.rate-signal {
  padding: 22px 24px;
  display: grid;
  align-content: center;
  border-right: 1px solid var(--line);
  background: #17395e;
  color: white;
}
.rate-signal span {
  font-size: 11px;
  font-weight: 700;
  letter-spacing: 0.08em;
  opacity: 0.78;
}
.rate-signal strong {
  margin: 5px 0 1px;
  font:
    700 42px/1.05 "Arial Narrow",
    "Microsoft YaHei",
    sans-serif;
  letter-spacing: -0.04em;
}
.rate-signal small {
  font-size: 10px;
  opacity: 0.68;
}
.summary-facts {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  min-width: 0;
}
.summary-facts > div {
  padding: 22px 15px 18px;
  display: grid;
  align-content: center;
  gap: 4px;
  border-right: 1px solid var(--line);
}
.summary-facts > div:last-child {
  border-right: none;
}
.summary-facts b {
  color:var(--ink);
  font:
    700 24px/1 "Arial Narrow",
    "Microsoft YaHei",
    sans-serif;
}
.summary-facts span {
  color: var(--muted);
  font-size: 10px;
}
.status-rail {
  grid-column: 2;
  height: 6px;
  display: flex;
  overflow: hidden;
  background: #edf0f4;
}
.status-rail span {
  min-width: 0;
  transition: width 0.25s ease;
}
.status-present {
  background: #2d8975;
}
.status-absent {
  background: #b34e48;
}
.status-late {
  background: #c78724;
}
.status-leave {
  background: #79579a;
}
.status-excused {
  background: #718096;
}
.summary-ledger > p {
  grid-column: 1 / -1;
  margin: 0;
  padding: 8px 20px;
  color: var(--muted);
  font-size: 10px;
  border-top: 1px solid var(--line);
}
.statistics-charts {
  padding: 16px;
  display: grid;
  grid-template-columns: minmax(300px, 0.8fr) minmax(400px, 1.2fr);
  gap: 14px;
}
.statistics-charts article {
  min-width: 0;
  border: 1px solid var(--line);
  background: white;
}
.statistics-charts article > header {
  padding: 12px 15px 0;
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 10px;
}
.statistics-charts article > header strong {
  color:var(--ink);
  font-size: 13px;
}
.statistics-charts article > header span {
  color: var(--muted);
  font-size: 10px;
}
.statistics-chart {
  width: 100%;
  height: 270px;
}
.statistics-empty {
  margin: 16px;
  min-height: 132px;
  display: grid;
  place-content: center;
  gap: 5px;
  text-align: center;
  border: 1px dashed #cbd3df;
  background: white;
}
.statistics-empty strong {
  color: var(--text-secondary);
  font-size: 14px;
}
.statistics-empty span {
  color: var(--muted);
  font-size: 11px;
}
.student-statistics {
  margin: 0 16px 16px;
  border: 1px solid var(--line);
  background: white;
}
.student-statistics > header {
  padding: 13px 15px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  border-bottom: 1px solid var(--line);
}
.student-statistics > header > div:first-child {
  display: grid;
  gap: 2px;
}
.student-statistics > header strong {
  color:var(--ink);
  font-size: 14px;
}
.student-statistics > header span {
  color: var(--muted);
  font-size: 10px;
}
.student-filters {
  display: flex;
  justify-content: flex-end;
  gap: 8px;
  flex-wrap: wrap;
}
.student-filters .el-input {
  width: 190px;
}
.student-filters .el-select {
  width: 150px;
}
.student-rate {
  display: grid;
  grid-template-columns: minmax(70px, 1fr) 48px;
  align-items: center;
  gap: 8px;
}
.student-rate > div {
  height: 5px;
  overflow: hidden;
  background: #edf0f4;
}
.student-rate > div > span {
  display: block;
  height: 100%;
  background: #2d8975;
}
.student-rate b {
  font-size: 11px;
  font-variant-numeric: tabular-nums;
  text-align: right;
}
.student-rate.low-rate b {
  color: #b34e48;
}
.student-rate.low-rate > div > span {
  background: #b34e48;
}
.student-rate.mid-rate b {
  color: #b06f17;
}
.student-rate.mid-rate > div > span {
  background: #c78724;
}
.student-rate.good-rate b {
  color: #247261;
}
.student-rate.no-rate b {
  color: var(--muted);
}

@media (prefers-reduced-motion: reduce) {
  .status-rail span {
    transition: none;
  }
}

@media (max-width: 1100px) {
  .summary-ledger {
    grid-template-columns: 220px minmax(0, 1fr);
  }
  .statistics-charts {
    grid-template-columns: 1fr 1fr;
  }
  .student-statistics > header {
    align-items: flex-start;
    flex-direction: column;
  }
  .student-filters {
    width: 100%;
    justify-content: flex-start;
  }
}

@media (max-width: 720px) {
  .statistics-head {
    align-items: flex-start;
    flex-direction: column;
  }
  .summary-ledger {
    grid-template-columns: 1fr;
  }
  .rate-signal {
    border-right: none;
  }
  .summary-facts {
    grid-template-columns: repeat(2, 1fr);
  }
  .summary-facts > div:nth-child(2) {
    border-right: none;
  }
  .summary-facts > div:nth-child(-n + 2) {
    border-bottom: 1px solid var(--line);
  }
  .status-rail {
    grid-column: 1;
  }
  .statistics-charts {
    grid-template-columns: 1fr;
    padding: 12px;
  }
  .student-statistics {
    margin: 0 12px 12px;
  }
  .student-filters .el-input,
  .student-filters .el-select {
    width: 100%;
  }
}
</style>
