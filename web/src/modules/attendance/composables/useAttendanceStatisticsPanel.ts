import { getDisplayLocale } from "../../../i18n"
import { useI18n } from "vue-i18n"
import { computed, onMounted, onUnmounted, ref, watch, useTemplateRef, type Ref } from "vue"
import { ElMessage } from "element-plus"
import { downloadApiFile } from "../../../api/excel"
import * as echarts from "echarts/core"
import { LineChart, PieChart } from "echarts/charts"
import { GridComponent, LegendComponent, TooltipComponent } from "echarts/components"
import { CanvasRenderer } from "echarts/renderers"
import http, { apiErrorMessage } from "../../../api/http"

export interface StudentAttendance {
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

export type AttendanceStatisticsPanelProps = {
  selectedTask: { id: string; taskNumber: string } | null;
  statusLabel: (status: string | number) => string;
  normalizeStatus: (status: string | number) => string;
}

export function useAttendanceStatisticsPanel(props: Readonly<AttendanceStatisticsPanelProps>, studentKeyword: Ref<string>, classFilter: Ref<string>, attentionFilter: Ref<string>) {
  const { t, locale } = useI18n();
  echarts.use([
    LineChart,
    PieChart,
    GridComponent,
    LegendComponent,
    TooltipComponent,
    CanvasRenderer,
  ]);
  const statistics = ref<AttendanceStatistics>();
  const failed = ref(false);
  const retry = ref(0);
  const statisticsLoading = ref(false);
  const statusChartEl = useTemplateRef<HTMLElement>("statusChartEl");
  const trendChartEl = useTemplateRef<HTMLElement>("trendChartEl");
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


  watch([() => props.selectedTask, retry], async ([task], _, onCleanup) => {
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
    if (!props.selectedTask) return;
    try {
      await downloadApiFile(
        `/attendance/tasks/${props.selectedTask.id}/statistics.xlsx`,
        t("teacherAttendanceScript.statisticsFile", {
          number: props.selectedTask.taskNumber,
        }),
      );
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  function distributionClass(status: string | number) {
    return `status-${props.normalizeStatus(status).toLocaleLowerCase()}`;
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
              name: props.statusLabel(item.status),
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

  return {
    t, statistics, failed, retry, statisticsLoading, classOptions,
    filteredStudents, exportStatistics, distributionClass, formatRate, rateClass, statusShare,
  }
}
