<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed } from "vue";
import { CircleCheck, DataAnalysis, TrendCharts, Warning } from "@element-plus/icons-vue";
import { gradeCode, itemCode, statusCode, scoreText, type RecordRow, type Item } from "../records";
import { useFitnessDisplay } from "../composables/useFitnessDisplay";

type StudentResult = Pick<RecordRow, "id" | "gradeLevel" | "status" | "specialReason" |
  "standardScore" | "bonusScore" | "totalScore" | "grade" | "items"> & {
  academicYear: string;
  batchName: string;
  testDate: string;
  standardVersion: string;
};

const props = defineProps<{ mine: StudentResult[]; loading: boolean }>();
const { t } = useI18n();
const { statusLabels, gradeLabels, itemLabels, statusType, gradeType, duration, formatDate } = useFitnessDisplay();

const latestRecord = computed(() => props.mine[0]);
const latestNormal = computed(() =>
  props.mine.find((record) => statusCode(record.status) === 1),
);
const normalHistory = computed(() =>
  props.mine.filter(
    (record) => statusCode(record.status) === 1 && record.totalScore != null,
  ),
);
const scoreChange = computed(() =>
  normalHistory.value.length < 2
    ? undefined
    : Number(normalHistory.value[0].totalScore) -
      Number(normalHistory.value[1].totalScore),
);
const weakestItems = computed(() =>
  (latestNormal.value?.items ?? [])
    .filter((item: Item) => itemCode(item.itemCode) >= 3 && item.score != null)
    .sort((a: Item, b: Item) => Number(a.score) - Number(b.score))
    .slice(0, 2),
);

function itemScoreLevel(score?: number) {
  return score == null
    ? t("physicalFitnessScript.notScored")
    : score < 60
      ? t("physicalFitnessScript.needsImprovement")
      : score < 80
        ? t("physicalFitnessScript.meetsStandard")
        : score < 90
          ? t("physicalFitnessScript.good")
          : t("physicalFitnessScript.excellent");
}
function itemScoreClass(score?: number) {
  return score == null
    ? "muted"
    : score < 60
      ? "danger"
      : score < 80
        ? "warning"
        : "success";
}
</script>

<template>
  <section v-if="latestRecord" class="student-overview">
    <div class="overview-copy">
      <span class="eyebrow"
        >{{ t('displayLabels.latestResult') }} {{ latestRecord.academicYear }}</span
      >
      <h2>{{ latestRecord.batchName }}</h2>
      <p>
        {{
          t("fitnessTemplate.dateUniversityYearGradeStandard", {
            date: formatDate(latestRecord.testDate),
            grade: latestRecord.gradeLevel,
            standard: latestRecord.standardVersion,
          })
        }}
      </p>
      <div
        v-if="statusCode(latestRecord.status) === 1"
        class="overview-tags"
      >
        <el-tag :type="gradeType(latestRecord.grade)" effect="dark">{{
          gradeLabels[gradeCode(latestRecord.grade)]
        }}</el-tag
        ><span
          v-if="scoreChange != null"
          :class="scoreChange >= 0 ? 'up' : 'down'"
          >{{
            t("fitnessTemplate.changePointsSinceLastTest", {
              change: `${scoreChange >= 0 ? "+" : ""}${scoreChange.toFixed(1)}`,
            })
          }}</span
        ><span v-else>{{
          t("fitnessTemplate.firstComparableResult")
        }}</span>
      </div>
      <div v-else class="overview-tags">
        <el-tag :type="statusType(latestRecord.status)" effect="dark">{{
          statusLabels[statusCode(latestRecord.status)]
        }}</el-tag
        ><span>{{
          latestRecord.specialReason ||
          t("fitnessTemplate.noValidScoreForThisTest")
        }}</span>
      </div>
    </div>
    <div
      v-if="statusCode(latestRecord.status) === 1"
      class="score-orbit"
      :style="{
        '--score': `${Math.min(Number(latestRecord.totalScore), 100) * 3.6}deg`,
      }"
    >
      <div>
        <strong>{{ scoreText(latestRecord.totalScore) }}</strong
        ><span>{{ t("fitnessTemplate.overallScore") }}</span>
      </div>
    </div>
    <div v-else class="special-state">
      <Warning /><strong>{{
        statusLabels[statusCode(latestRecord.status)]
      }}</strong
      ><span>{{ t("fitnessTemplate.notScoredForThisTest") }}</span>
    </div>
  </section>
  <section v-if="latestNormal" class="student-insights">
    <article>
      <TrendCharts />
      <div>
        <small>{{ t("fitnessTemplate.standardBonusScore") }}</small
        ><strong
          >{{ scoreText(latestNormal.standardScore) }} <i>+</i>
          {{ scoreText(latestNormal.bonusScore) }}</strong
        >
      </div>
    </article>
    <article>
      <CircleCheck />
      <div>
        <small>{{ t("fitnessTemplate.evaluation") }}</small
        ><strong>{{ gradeLabels[gradeCode(latestNormal.grade)] }}</strong>
      </div>
    </article>
    <article>
      <DataAnalysis />
      <div>
        <small>{{ t("fitnessTemplate.prioritiesForImprovement") }}</small
        ><strong>{{
          weakestItems
            .map((item: Item) => itemLabels[itemCode(item.itemCode)])
            .join(t("academicPlanning.separator")) ||
          t("fitnessTemplate.maintainCurrentPerformance")
        }}</strong>
      </div>
    </article>
  </section>
  <section
    v-for="(record, index) in mine"
    :key="record.id"
    class="student-card"
  >
    <div class="student-summary">
      <div>
        <span class="record-index">{{
          String(mine.length - index).padStart(2, "0")
        }}</span>
        <div>
          <small
            >{{ record.academicYear }} ·
            {{ formatDate(record.testDate) }}</small
          >
          <h2>{{ record.batchName }}</h2>
          <p>{{ record.standardVersion }}</p>
        </div>
      </div>
      <div v-if="statusCode(record.status) === 1" class="compact-score">
        <strong>{{ scoreText(record.totalScore) }}</strong
        ><el-tag :type="gradeType(record.grade)">{{
          gradeLabels[gradeCode(record.grade)]
        }}</el-tag>
      </div>
      <el-tag v-else :type="statusType(record.status)" size="large">{{
        statusLabels[statusCode(record.status)]
      }}</el-tag>
    </div>
    <p v-if="record.specialReason" class="special-note">
      <Warning />{{ record.specialReason }}
    </p>
    <div v-if="statusCode(record.status) === 1" class="metric-grid">
      <article
        v-for="item in record.items.filter(
          (x: Item) => itemCode(x.itemCode) >= 3,
        )"
        :key="itemCode(item.itemCode)"
        :class="itemScoreClass(item.score)"
      >
        <div>
          <span>{{ itemLabels[itemCode(item.itemCode)] }}</span
          ><em>{{ itemScoreLevel(item.score) }}</em>
        </div>
        <b>{{
          itemCode(item.itemCode) === 9
            ? duration(item.value)
            : `${item.value} ${item.unit}`
        }}</b
        ><el-progress
          :percentage="Math.min(Number(item.score ?? 0), 100)"
          :show-text="false"
          :stroke-width="5"
        /><small>{{
          t("fitnessTemplate.scoreScoreWeightWeightWeightedWeighted", {
            score: scoreText(item.score),
            weight: Math.round(Number(item.weight) * 100),
            weighted: scoreText(item.weightedScore),
          })
        }}</small>
      </article>
    </div>
    <footer v-if="statusCode(record.status) === 1">
      <span>{{
        t("fitnessTemplate.standardScore", {
          score: scoreText(record.standardScore),
        })
      }}</span
      ><span>{{
        t("fitnessTemplate.bonusScore", {
          score: scoreText(record.bonusScore),
        })
      }}</span
      ><span>{{
        t("fitnessTemplate.overallScore2", {
          score: scoreText(record.totalScore),
        })
      }}</span>
    </footer>
  </section>
  <el-empty
    v-if="!loading && !mine.length"
    :description="t('fitnessTemplate.noPublishedFitnessTestResults')"
  />
</template>

<style scoped>
.eyebrow {
  display: block;
  color: var(--teal);
  font-size: 11px;
  letter-spacing: 0.17em;
  font-weight: 800;
}
.student-card,
.student-overview,
.student-insights {
  background: var(--surface);
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
  box-shadow: var(--shadow-card);
}
.student-summary {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 20px;
  padding: 22px 24px 16px;
}
.student-summary h2 {
  margin: 6px 0;
  font-size: 21px;
}
.student-overview {
  display: flex;
  justify-content: space-between;
  align-items: center;
  min-height: 210px;
  padding: 30px 38px;
  margin-bottom: 16px;
  background: linear-gradient(125deg, #103d39, #1b5750 58%, #28756b);
  color: #fff;
}
.student-overview .eyebrow {
  color: #8fe0d4;
}
.overview-copy h2 {
  margin: 9px 0 4px;
  font-size: 29px;
}
.overview-copy p {
  margin: 0;
  color: #c3dcd8;
}
.overview-tags {
  display: flex;
  align-items: center;
  gap: 11px;
  margin-top: 22px;
  color: #d6e7e4;
  font-size: 13px;
}
.overview-tags .up {
  color: #94e6b3;
}
.overview-tags .down {
  color: #ffbbb4;
}
.score-orbit {
  display: grid;
  place-items: center;
  width: 150px;
  height: 150px;
  padding: 9px;
  border-radius: 50%;
  background: conic-gradient(#6ed7c6 var(--score), rgba(255, 255, 255, 0.14) 0);
}
.score-orbit > div {
  display: grid;
  place-items: center;
  width: 100%;
  height: 100%;
  border-radius: 50%;
  background: #174943;
}
.score-orbit strong {
  font:
    700 36px ui-monospace,
    Consolas,
    monospace;
}
.score-orbit span {
  color: #bcd7d2;
  font-size: 11px;
}
.special-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 7px;
  padding: 25px 40px;
  border: 1px solid rgba(255, 255, 255, 0.2);
  border-radius: var(--radius-feature);
}
.student-insights {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  margin-bottom: 16px;
  overflow: hidden;
}
.student-insights article {
  display: flex;
  align-items: center;
  gap: 13px;
  padding: 18px 22px;
  border-right: 1px solid var(--line);
}
.student-insights svg {
  width: 23px;
  color: var(--teal);
}
.student-insights small,
.student-insights strong {
  display: block;
}
.student-insights small {
  color: var(--muted);
  font-size: 11px;
}
.student-insights i {
  color: var(--teal);
  font-style: normal;
}
.student-card {
  margin-bottom: 16px;
  overflow: hidden;
}
.student-summary > div:first-child {
  display: flex;
  align-items: center;
  gap: 14px;
}
.record-index {
  display: grid;
  place-items: center;
  width: 40px;
  height: 40px;
  border-radius: var(--radius-xl);
  background: var(--soft);
  color: var(--teal);
  font: 700 13px monospace;
}
.student-summary h2 {
  font-size: 18px;
}
.student-summary small,
.student-summary p {
  color: var(--muted);
  font-size: 12px;
}
.compact-score {
  display: flex;
  align-items: center;
  gap: 10px;
}
.compact-score strong {
  font:
    700 25px ui-monospace,
    Consolas,
    monospace;
}
.metric-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
  gap: 10px;
  padding: 7px 22px 20px;
}
.metric-grid article {
  padding: 14px;
  border-radius: var(--radius-xl);
  background: #f7faf9;
  border: 1px solid #e5efed;
}
.metric-grid article > div {
  display: flex;
  justify-content: space-between;
}
.metric-grid span,
.metric-grid small {
  display: block;
  color: var(--muted);
  font-size: 11px;
}
.metric-grid em {
  font-size: 10px;
  font-style: normal;
}
.metric-grid .danger em {
  color: #c94e48;
}
.metric-grid .warning em {
  color: #a5711d;
}
.metric-grid .success em {
  color: #278161;
}
.metric-grid b {
  display: block;
  margin: 7px 0 9px;
}
.metric-grid small {
  margin-top: 8px;
}
.student-card footer {
  display: flex;
  gap: 26px;
  padding: 12px 22px;
  background: #f7faf9;
  color: var(--muted);
  border-top: 1px solid var(--line);
  font-size: 12px;
}
.special-note {
  display: flex;
  gap: 7px;
  padding: 12px 22px;
  margin: 0;
  background: #fff8e9;
  color: #8a672b;
}
.special-note svg {
  width: 16px;
}
@media (max-width: 760px) {
  .student-overview,
  .student-summary {
    align-items: flex-start;
    flex-direction: column;
  }
  .score-orbit {
    width: 118px;
    height: 118px;
    align-self: center;
  }
  .student-insights {
    grid-template-columns: 1fr;
  }
  .student-insights article {
    border-right: 0;
    border-bottom: 1px solid var(--line);
  }
  .metric-grid {
    grid-template-columns: 1fr 1fr;
  }
  .student-card footer {
    flex-wrap: wrap;
  }
}
@media (max-width: 480px) {
  .metric-grid {
    grid-template-columns: 1fr;
  }
  .student-overview {
    padding: 24px;
  }
}
</style>
