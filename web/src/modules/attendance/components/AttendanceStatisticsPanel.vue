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

<style scoped src="./AttendanceStatisticsPanel.css"></style>
