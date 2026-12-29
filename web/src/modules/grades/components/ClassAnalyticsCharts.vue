<script setup lang="ts">
import { computed, toRef } from "vue";
import { useI18n } from "vue-i18n";
import { useGradeCharts, formatScore as number } from "../composables/useGradeCharts";
import type { ClassReport, HistoryMetric } from "../types/analytics";

const props = defineProps<{ report: ClassReport }>();
const historyMetric = defineModel<HistoryMetric>({ required: true });
const { t } = useI18n();
const summary = computed(() => props.report.summary);
const delta = computed(() => props.report.universityDelta);
useGradeCharts(toRef(props, "report"), historyMetric);

function signed(value: unknown, suffix = "") {
  const parsed = Number(value);
  if (!Number.isFinite(parsed)) return "—";
  return `${parsed > 0 ? "+" : ""}${parsed.toFixed(1)}${suffix}`;
}
</script>

<template>
  <section v-if="delta" class="benchmark-note">
    <span>{{
      t("workflowBatch.comparedWithTheUniversityWideCourseThisTerm")
    }}</span>
    <strong :class="{ negative: delta.averageScoreDifference < 0 }">{{
      t("gradeAnalysisTemplate.averageScoreValue", {
        value: t("approvalBatch.scorePoints", {
          score: signed(delta.averageScoreDifference),
        }),
      })
    }}</strong>
    <strong :class="{ negative: delta.passRateDifference < 0 }"
      >{{ t("courseStats.passRate") }}
      {{ signed(delta.passRateDifference, "%") }}</strong
    >
    <small>{{
      t(
        "gradeAnalysisTemplate.universityBenchmarkAverageAveragePassRateRate",
        {
          average: number(delta.universityAverageScore),
          rate: number(delta.universityPassRate),
        },
      )
    }}</small>
  </section>

  <section class="chart-grid">
    <article class="chart-card">
      <header>
        <div>
          <span>{{ t('displayLabels.distribution') }}</span>
          <h4>
            {{
              t("workflowBatch.gradeDistributionForThisTeachingClass")
            }}
          </h4>
        </div>
        <p>
          {{
            t(
              "gradeAnalysisTemplate.countStudentsInFiveFixedScoreBands",
              { count: summary.studentCount },
            )
          }}
        </p>
      </header>
      <div ref="distributionElement" class="chart" />
    </article>
    <article class="chart-card">
      <header>
        <div>
          <span>{{ t('displayLabels.peerAverage') }}</span>
          <h4>{{ t("workflowBatch.averageScoresByTeachingClass") }}</h4>
        </div>
        <p>
          {{
            t("workflowBatch.thisTeachingClassIsShownInADarkerColor")
          }}
        </p>
      </header>
      <div ref="peerAverageElement" class="chart" />
    </article>
    <article class="chart-card">
      <header>
        <div>
          <span>{{ t('displayLabels.peerPassRate') }}</span>
          <h4>{{ t("workflowBatch.passRatesByTeachingClass") }}</h4>
        </div>
        <p>
          {{
            t(
              "workflowBatch.comparisonAcrossClassesOfTheSameCourseAndTerm",
            )
          }}
        </p>
      </header>
      <div ref="peerPassElement" class="chart" />
    </article>
    <article class="chart-card chart-card-wide">
      <header>
        <div>
          <span>{{ t('displayLabels.scopeBenchmark') }}</span>
          <h4>
            {{
              t(
                "workflowBatch.classMajorCollegeAndUniversityBenchmarks",
              )
            }}
          </h4>
        </div>
        <p>
          {{
            t(
              "workflowBatch.scoreRangesAveragesAndPassRatesForTheGroupsRepresentedInThisClass",
            )
          }}
        </p>
      </header>
      <div ref="benchmarkElement" class="chart chart-large" />
    </article>
    <article class="chart-card chart-card-wide">
      <header class="history-heading">
        <div>
          <span>{{ t('displayLabels.historicalComparison') }}</span>
          <h4>
            {{
              t(
                "workflowBatch.historicalComparisonOfCurrentInstructorsAndTheUniversityWideCourse",
              )
            }}
          </h4>
        </div>
        <el-radio-group v-model="historyMetric" size="small">
          <el-radio-button value="average">{{
            t("courseStats.average")
          }}</el-radio-button>
          <el-radio-button value="passRate">{{
            t("courseStats.passRate")
          }}</el-radio-button>
          <el-radio-button value="excellentRate">{{
            t("workflowBatch.excellentRate")
          }}</el-radio-button>
        </el-radio-group>
      </header>
      <p class="chart-caption">
        {{
          t(
            "workflowBatch.instructorResultsAreWeightedAcrossTheirClassesForTheSameCourseInEachTermUniversityResultsIncludeAllPublishedGradesForThatCourseAndTerm",
          )
        }}
      </p>
      <div ref="historyElement" class="chart chart-large" />
    </article>
  </section>
</template>

<style scoped>
.benchmark-note {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 12px 20px;
  padding: 14px 18px;
  background: #edf3fa;
  border: 1px solid var(--line);
  border-top: 0;
}
.benchmark-note > span {
  color: var(--ink);
  font-weight: 700;
}
.benchmark-note strong {
  color: var(--blue);
  font:
    700 13px Consolas,
    monospace;
}
.benchmark-note strong.negative {
  color: #9a5b28;
}
.benchmark-note small {
  margin-left: auto;
  color: var(--muted);
}
.chart-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 18px;
  margin-top: 18px;
}
.chart-card {
  min-width: 0;
  padding: 20px 22px;
  background: var(--surface);
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
  box-shadow: var(--shadow-card);
}
.chart-card-wide {
  grid-column: 1 / -1;
}
.chart-card header {
  display: flex;
  min-width: 0;
  align-items: end;
  justify-content: space-between;
  gap: 18px;
}
.chart-card header span {
  color:var(--muted);
  font:
    10px Consolas,
    monospace;
  letter-spacing: 0.08em;
}
.chart-card h4 {
  margin: 5px 0 0;
  color: var(--ink);
  font-size: 16px;
}
.chart-card header p,
.chart-caption {
  min-width: 0;
  margin: 0;
  color: var(--muted);
  font-size: 11px;
  text-align: right;
}
.chart-caption {
  margin-top: 9px;
  text-align: left;
}
.chart {
  height: 310px;
  margin-top: 10px;
}
.chart-large {
  height: 360px;
}
@media (max-width: 1180px) {
  .chart-grid {
    grid-template-columns: 1fr;
  }
  .chart-card-wide {
    grid-column: auto;
  }
}
@media (max-width: 820px) {
  .history-heading,
  .chart-card header {
    align-items: flex-start;
    flex-direction: column;
  }
  .chart-card header p {
    text-align: left;
  }
}
@media (max-width: 520px) {
  .chart-card {
    padding: 17px 14px;
  }
}
</style>
