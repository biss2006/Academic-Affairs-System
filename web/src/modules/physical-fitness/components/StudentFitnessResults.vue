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

<style scoped src="./StudentFitnessResults.css"></style>
