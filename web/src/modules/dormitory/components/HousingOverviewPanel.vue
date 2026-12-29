<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, toRef, watch } from "vue";
import { useI18n } from "vue-i18n";
import type { HousingOverview } from "../types/housing";
import * as echarts from "echarts/core";
import { BarChart, PieChart } from "echarts/charts";
import {
  GridComponent,
  LegendComponent,
  TooltipComponent,
} from "echarts/components";
import { CanvasRenderer } from "echarts/renderers";

echarts.use([
  BarChart,
  PieChart,
  GridComponent,
  LegendComponent,
  TooltipComponent,
  CanvasRenderer,
]);

const props = defineProps<{ overview?: HousingOverview }>();
const overview = toRef(props, "overview");
const { t, locale } = useI18n();
const pieEl = ref<HTMLElement>(),
  barEl = ref<HTMLElement>();
let charts: echarts.ECharts[] = [];
function renderCharts() {
  charts.forEach((x) => x.dispose());
  charts = [];
  if (!overview.value?.buildings || !pieEl.value || !barEl.value) return;
  const p = echarts.init(pieEl.value),
    b = echarts.init(barEl.value);
  p.setOption({
    tooltip: { trigger: "item" },
    legend: { bottom: 0 },
    series: [
      {
        type: "pie",
        radius: ["50%", "75%"],
        data: [
          {
            name: t("dormScript.occupied"),
            value: overview.value.occupiedCount,
          },
          { name: t("dormScript.vacant"), value: overview.value.vacantCount },
        ],
      },
    ],
  });
  b.setOption({
    tooltip: { trigger: "axis" },
    legend: { bottom: 0 },
    grid: { left: 40, right: 10, bottom: 45 },
    xAxis: {
      type: "category",
      data: overview.value.buildings.map((x) => x.name),
    },
    yAxis: { type: "value" },
    series: [
      {
        name: t("dormScript.occupied"),
        type: "bar",
        stack: "beds",
        data: overview.value.buildings.map((x) => x.occupiedCount),
      },
      {
        name: t("dormScript.vacant"),
        type: "bar",
        stack: "beds",
        data: overview.value.buildings.map(
          (x) => x.bedCount - x.occupiedCount,
        ),
      },
    ],
  });
  charts = [p, b];
}

function resizeCharts() {
  charts.forEach(chart => chart.resize());
}

watch([overview, locale], renderCharts, { flush: "post" });
onMounted(() => {
  renderCharts();
  window.addEventListener("resize", resizeCharts);
});
onBeforeUnmount(() => {
  window.removeEventListener("resize", resizeCharts);
  charts.forEach(chart => chart.dispose());
});
</script>

<template>
  <section class="stats">
    <article>
      <small>{{ t("shared.bed.building") }}</small
      ><b>{{
        t("dormTemplateCounts.countBuildings", {
          count: overview?.buildingCount ?? 0,
        })
      }}</b>
    </article>
    <article>
      <small>{{ t("dormTemplate.roomsBeds") }}</small
      ><b>{{
        t("dormTemplateCounts.roomsRoomsBedsBeds", {
          rooms: overview?.roomCount ?? 0,
          beds: overview?.bedCount ?? 0,
        })
      }}</b>
    </article>
    <article>
      <small>{{ t("dormTemplate.occupancyRate") }}</small
      ><b>{{ overview?.occupancyRate ?? 0 }}%</b
      ><span
        >{{ overview?.occupiedCount ?? 0 }}
        {{ t("graduationAudits.people") }}</span
      >
    </article>
    <article>
      <small>{{ t("dormTemplate.vacancyRate") }}</small
      ><b>{{ overview?.vacancyRate ?? 0 }}%</b
      ><span>{{
        t("dormTemplateCounts.countBeds", {
          count: overview?.vacantCount ?? 0,
        })
      }}</span>
    </article>
    <article>
      <small>{{ t("dormTemplate.unassignedStudents") }}</small
      ><b>{{ overview?.unassignedStudentCount ?? 0 }}</b
      ><span>{{ t("graduationAudits.people") }}</span>
    </article>
    <article>
      <small>{{ t("dormTemplate.pendingRequests") }}</small
      ><b>{{
        t("dormTemplateCounts.countRequests", {
          count: overview?.pendingApplicationCount ?? 0,
        })
      }}</b>
    </article>
  </section>
  <section class="charts">
    <article class="panel">
      <h2>{{ t("dormTemplate.bedOccupancyBreakdown") }}</h2>
      <div ref="pieEl" class="chart" />
    </article>
    <article class="panel">
      <h2>{{ t("dormTemplate.occupancyByBuilding") }}</h2>
      <div ref="barEl" class="chart" />
    </article></section>
</template>

<style scoped>
.stats {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 12px;
}
.stats article {
  padding: 18px;
  border-radius: var(--radius-2xl);
  background: #edf6f1;
}
.stats small {
  display: block;
  color: #718078;
}
.stats b {
  font-size: 28px;
  color: #24624f;
  margin-right: 5px;
}
.charts {
  display: grid;
  grid-template-columns: 1fr 1.5fr;
  gap: 16px;
}
.chart {
  height: 290px;
}
@media (max-width: 850px) {
  .stats {
    grid-template-columns: repeat(2, 1fr);
  }
  .charts { grid-template-columns: 1fr; }
}
@media (max-width: 550px) {
  .stats {
    grid-template-columns: 1fr;
  }
}
</style>

<style scoped src="../panel.css"></style>
