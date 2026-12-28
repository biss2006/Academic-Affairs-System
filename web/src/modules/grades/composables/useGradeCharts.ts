import { computed, nextTick, onBeforeUnmount, onMounted, ref, useTemplateRef, watch, type Ref } from "vue";
import { useI18n } from "vue-i18n";
import * as echarts from "echarts/core";
import { BarChart, LineChart } from "echarts/charts";
import {
  AriaComponent,
  GridComponent,
  LegendComponent,
  TooltipComponent,
} from "echarts/components";
import { CanvasRenderer } from "echarts/renderers";

echarts.use([
  AriaComponent,
  BarChart,
  CanvasRenderer,
  GridComponent,
  LegendComponent,
  LineChart,
  TooltipComponent,
]);

interface ChartReport {
  summary: { scoreBands: { label: string; studentCount: number }[] };
  peerTeachingClasses?: {
    taskNumber: string; teacherNames: string; isSelected: boolean; averageScore: number; passRate: number;
  }[];
  scopeBenchmarks?: {
    scope: string; name: string; studentCount: number; highestScore: number;
    lowestScore: number; averageScore: number; passRate: number;
  }[];
  history?: {
    termName: string;
    courseAverageScore: number;
    coursePassRate: number;
    courseExcellentRate: number;
    instructor?: { averageScore: number; passRate: number; excellentRate: number };
  }[];
}

export function formatScore(value: unknown, digits = 1) {
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed.toFixed(digits) : "—";
}

export function useGradeCharts(report: Ref<ChartReport | undefined>) {
  const { t, locale } = useI18n();
  const historyMetric = ref<"average" | "passRate" | "excellentRate">("average");
  const distributionElement = useTemplateRef<HTMLElement>("distributionElement");
  const peerAverageElement = useTemplateRef<HTMLElement>("peerAverageElement");
  const peerPassElement = useTemplateRef<HTMLElement>("peerPassElement");
  const benchmarkElement = useTemplateRef<HTMLElement>("benchmarkElement");
  const historyElement = useTemplateRef<HTMLElement>("historyElement");
  const charts: echarts.ECharts[] = [];

  const summary = computed(() => report.value?.summary);
  const historyMetricMeta = computed(
    () =>
      ({
        average: {
          label: t("gradeAnalyticsScript.averageScore"),
          course: t("gradeAnalyticsScript.universityCourseAverage"),
          instructor: t("gradeAnalyticsScript.instructorHistory"),
          suffix: t("gradeAnalyticsScript.pointSuffix"),
        },
        passRate: {
          label: t("gradeAnalyticsScript.passRate"),
          course: t("gradeAnalyticsScript.universityCoursePassRate"),
          instructor: t("gradeAnalyticsScript.instructorHistory"),
          suffix: "%",
        },
        excellentRate: {
          label: t("gradeAnalyticsScript.excellentRate"),
          course: t("gradeAnalyticsScript.universityCourseExcellentRate"),
          instructor: t("gradeAnalyticsScript.instructorHistory"),
          suffix: "%",
        },
      })[historyMetric.value],
  );

  function disposeCharts() {
    charts.splice(0).forEach((chart) => chart.dispose());
  }

  function createChart(element: HTMLElement | null) {
    if (!element) return undefined;
    const chart = echarts.init(element);
    charts.push(chart);
    return chart;
  }

  function baseGrid(left = 48, right = 24) {
    return { left, right, top: 42, bottom: 44, containLabel: true };
  }

  function drawCharts() {
    disposeCharts();
    if (!summary.value) return;

    const distribution = createChart(distributionElement.value);
    distribution?.setOption({
      aria: { enabled: true, decal: { show: true } },
      tooltip: { trigger: "axis", axisPointer: { type: "shadow" } },
      grid: baseGrid(),
      xAxis: {
        type: "category",
        data: summary.value.scoreBands.map((x) => x.label),
        axisTick: { show: false },
      },
      yAxis: {
        type: "value",
        minInterval: 1,
        name: t("gradeAnalyticsScript.students"),
        splitLine: { lineStyle: { color: "#edf1f6" } },
      },
      series: [
        {
          name: t("gradeAnalyticsScript.students"),
          type: "bar",
          barMaxWidth: 54,
          data: summary.value.scoreBands.map((x, index: number) => ({
            value: x.studentCount,
            itemStyle: {
              color: ["#b9c6d8", "#95a9c5", "#6f8db5", "#496f9f", "#204f87"][
                index
              ],
            },
          })),
          label: {
            show: true,
            position: "top",
            formatter: (p: any) =>
              t("gradeAnalyticsScript.people", { count: p.value }),
          },
          itemStyle: { borderRadius: [4, 4, 0, 0] },
        },
      ],
    });

    const peers = report.value?.peerTeachingClasses ?? [];
    const peerNames = peers.map(
      (x) =>
        `${x.taskNumber} · ${x.teacherNames || t("gradeAnalyticsScript.instructorNotSpecified")}`,
    );
    const peerAverage = createChart(peerAverageElement.value);
    peerAverage?.setOption({
      aria: { enabled: true, decal: { show: true } },
      tooltip: {
        trigger: "axis",
        axisPointer: { type: "shadow" },
        valueFormatter: (v: unknown) =>
          t("gradeAnalyticsScript.points", { value: formatScore(v) }),
      },
      grid: baseGrid(20, 36),
      xAxis: {
        type: "value",
        min: 0,
        max: 100,
        name: t("gradeAnalyticsScript.averageScore"),
        splitLine: { lineStyle: { color: "#edf1f6" } },
      },
      yAxis: {
        type: "category",
        inverse: true,
        data: peerNames,
        axisTick: { show: false },
        axisLabel: { width: 150, overflow: "truncate" },
      },
      series: [
        {
          type: "bar",
          barMaxWidth: 24,
          data: peers.map((x) => ({
            value: x.averageScore,
            itemStyle: { color: x.isSelected ? "#204f87" : "#aebdd1" },
          })),
          label: {
            show: true,
            position: "right",
            formatter: (p: any) => formatScore(p.value),
          },
          itemStyle: { borderRadius: [0, 4, 4, 0] },
        },
      ],
    });

    const peerPass = createChart(peerPassElement.value);
    peerPass?.setOption({
      aria: { enabled: true, decal: { show: true } },
      tooltip: {
        trigger: "axis",
        axisPointer: { type: "shadow" },
        valueFormatter: (v: unknown) => `${formatScore(v)}%`,
      },
      grid: baseGrid(20, 42),
      xAxis: {
        type: "value",
        min: 0,
        max: 100,
        name: t("gradeAnalyticsScript.passRate"),
        axisLabel: { formatter: "{value}%" },
        splitLine: { lineStyle: { color: "#edf1f6" } },
      },
      yAxis: {
        type: "category",
        inverse: true,
        data: peerNames,
        axisTick: { show: false },
        axisLabel: { width: 150, overflow: "truncate" },
      },
      series: [
        {
          type: "bar",
          barMaxWidth: 18,
          data: peers.map((x) => ({
            value: x.passRate,
            itemStyle: { color: x.isSelected ? "#b8732d" : "#dcc3a5" },
          })),
          label: {
            show: true,
            position: "right",
            formatter: (p: any) => `${formatScore(p.value)}%`,
          },
          itemStyle: { borderRadius: [0, 4, 4, 0] },
        },
      ],
    });

    const benchmarks = report.value?.scopeBenchmarks ?? [];
    const benchmark = createChart(benchmarkElement.value);
    benchmark?.setOption({
      aria: { enabled: true, decal: { show: true } },
      tooltip: {
        trigger: "axis",
        formatter: (params: any) => {
          const item = benchmarks[params[0]?.dataIndex ?? 0];
          return t("gradeAnalyticsScript.benchmarkTooltip", {
            scope: item.scope,
            name: item.name,
            count: item.studentCount,
            highest: formatScore(item.highestScore),
            average: formatScore(item.averageScore),
            lowest: formatScore(item.lowestScore),
            pass: formatScore(item.passRate),
          });
        },
      },
      legend: {
        top: 0,
        data: [
          t("gradeAnalyticsScript.scoreRange"),
          t("gradeAnalyticsScript.averageScore"),
          t("gradeAnalyticsScript.passRate"),
        ],
      },
      grid: { left: 30, right: 54, top: 58, bottom: 52, containLabel: true },
      xAxis: {
        type: "category",
        data: benchmarks.map((x) => `${x.scope}\n${x.name}`),
        axisTick: { show: false },
      },
      yAxis: [
        {
          type: "value",
          min: 0,
          max: 100,
          name: t("gradeAnalyticsScript.score"),
          splitLine: { lineStyle: { color: "#edf1f6" } },
        },
        {
          type: "value",
          min: 0,
          max: 100,
          name: t("gradeAnalyticsScript.passRate"),
          axisLabel: { formatter: "{value}%" },
          splitLine: { show: false },
        },
      ],
      series: [
        {
          name: t("gradeAnalyticsScript.rangeStart"),
          type: "bar",
          stack: "range",
          silent: true,
          itemStyle: { color: "transparent" },
          data: benchmarks.map((x) => x.lowestScore),
        },
        {
          name: t("gradeAnalyticsScript.scoreRange"),
          type: "bar",
          stack: "range",
          barWidth: 20,
          itemStyle: { color: "#a7b8cf", borderRadius: 6 },
          data: benchmarks.map((x) => x.highestScore - x.lowestScore),
        },
        {
          name: t("gradeAnalyticsScript.averageScore"),
          type: "line",
          symbolSize: 9,
          lineStyle: { color: "#204f87", width: 3 },
          itemStyle: { color: "#204f87" },
          data: benchmarks.map((x) => x.averageScore),
        },
        {
          name: t("gradeAnalyticsScript.passRate"),
          type: "line",
          yAxisIndex: 1,
          symbol: "diamond",
          symbolSize: 9,
          lineStyle: { color: "#b8732d", type: "dashed", width: 2 },
          itemStyle: { color: "#b8732d" },
          data: benchmarks.map((x) => x.passRate),
        },
      ],
    });

    drawHistoryChart();
  }

  function drawHistoryChart() {
    const old = charts.find((chart) => chart.getDom() === historyElement.value);
    if (old) {
      old.dispose();
      charts.splice(charts.indexOf(old), 1);
    }
    const history = report.value?.history ?? [];
    const chart = createChart(historyElement.value);
    if (!chart) return;
    const courseField = ({
      average: "courseAverageScore", passRate: "coursePassRate", excellentRate: "courseExcellentRate",
    } as const)[historyMetric.value];
    const instructorField = historyMetric.value === "average" ? "averageScore" : historyMetric.value;
    const seriesType = history.length >= 4 ? "line" : "bar";
    chart.setOption({
      aria: { enabled: true, decal: { show: true } },
      tooltip: {
        trigger: "axis",
        valueFormatter: (v: unknown) =>
          `${formatScore(v)}${historyMetricMeta.value.suffix}`,
      },
      legend: {
        top: 0,
        data: [
          historyMetricMeta.value.course,
          historyMetricMeta.value.instructor,
        ],
      },
      grid: { left: 46, right: 28, top: 58, bottom: 54, containLabel: true },
      xAxis: {
        type: "category",
        data: history.map((x) => x.termName),
        axisLabel: { rotate: history.length > 5 ? 24 : 0 },
      },
      yAxis: {
        type: "value",
        min: 0,
        max: 100,
        name: historyMetricMeta.value.label,
        axisLabel: {
          formatter: historyMetric.value === "average" ? "{value}" : "{value}%",
        },
        splitLine: { lineStyle: { color: "#edf1f6" } },
      },
      series: [
        {
          name: historyMetricMeta.value.course,
          type: seriesType,
          smooth: seriesType === "line",
          symbol: "circle",
          symbolSize: 8,
          barMaxWidth: 34,
          itemStyle: { color: "#9eafc5" },
          lineStyle: { color: "#9eafc5", width: 2 },
          data: history.map((x) => x[courseField]),
        },
        {
          name: historyMetricMeta.value.instructor,
          type: seriesType,
          smooth: seriesType === "line",
          symbol: "diamond",
          symbolSize: 9,
          barMaxWidth: 34,
          itemStyle: { color: "#204f87" },
          lineStyle: { color: "#204f87", width: 3 },
          data: history.map((x) => x.instructor?.[instructorField] ?? null),
        },
      ],
    });
  }

  function resizeCharts() {
    charts.forEach((chart) => chart.resize());
  }

  watch(locale, async () => {
    await nextTick();
    if (summary.value) drawCharts();
  });

  watch(historyMetric, async () => {
    await nextTick();
    drawHistoryChart();
  });

  onBeforeUnmount(() => {
    window.removeEventListener("resize", resizeCharts);
    disposeCharts();
  });
  onMounted(() => window.addEventListener("resize", resizeCharts));

  return {
    historyMetric, disposeCharts, drawCharts,
  };
}
