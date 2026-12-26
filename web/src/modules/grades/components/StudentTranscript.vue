<script setup lang="ts">
import { computed, ref } from "vue";
import { ArrowRight } from "@element-plus/icons-vue";
import { useRouter } from "vue-router";
import { useI18n } from "vue-i18n";
import GradeAppealPanel from "../../../components/GradeAppealPanel.vue";
import type { Transcript, TranscriptCourse } from "../types/grades";
import { scoreClass } from "../score";

const props = defineProps<{
  transcript: Transcript;
  loading: boolean;
  examStatusLabels: Record<string, string>;
  gradeResultLabels: Record<string, string>;
}>();
const { t } = useI18n();
const router = useRouter();
const gradeAppealPanel = ref<InstanceType<typeof GradeAppealPanel>>();

const transcriptGpa = computed(() => {
  const numeric = props.transcript.records.filter(
    (record) => record.gradePoint != null,
  );
  const credits = numeric.reduce(
    (sum: number, record) => sum + Number(record.credits),
    0,
  );
  if (!credits) return "—";
  const points = numeric.reduce(
    (sum: number, record) =>
      sum + Number(record.gradePoint) * Number(record.credits),
    0,
  );
  return (points / credits).toFixed(2);
});
const earnedCredits = computed(() =>
  props.transcript.records
    .filter(
      (record) =>
        record.isPassed === true ||
        (record.isPassed == null && Number(record.totalScore) >= 60),
    )
    .reduce((sum: number, record) => sum + Number(record.credits), 0),
);

function openStatistics(record: TranscriptCourse) {
  if (record.evaluationMethod !== "Percentage") return;
  router.push({
    name: "course-grade-statistics",
    params: { sheetId: record.gradeSheetId },
  });
}

function transcriptComponents(record: TranscriptCourse) {
  return [
    {
      name: t("gradesScript.coursework"),
      weight: record.regularWeight,
      score: record.regularScore,
    },
    ...(record.itemScores ?? []).map((item) => ({
      name: item.name,
      weight: item.weight,
      score: item.score,
    })),
    {
      name: t("gradesScript.finalExam"),
      weight: record.finalWeight,
      score: record.finalScore,
    },
  ].filter((item) => Number(item.weight) > 0);
}

function formatScore(score: number | string | null | undefined) {
  if (score == null || score === "") return "—";
  return Number(score).toFixed(1).replace(/\.0$/, "");
}
</script>

<template>
  <section class="transcript-identity">
    <div>
      <span>{{ t('displayLabels.studentTranscript') }}</span>
      <h3>{{ transcript.student?.name ?? t("gradesTemplate.student") }}</h3>
      <p>
        {{ transcript.student?.studentNumber }} ·
        {{ transcript.student?.majorName }} ·
        {{ transcript.student?.className }}
      </p>
    </div>
    <span class="current-term-note">{{ t("calendar.currentTerm") }}</span>
  </section>

  <section class="transcript-ribbon">
    <div>
      <span>{{ t("gradesTemplate.publishedCourses") }}</span
      ><b>{{ transcript.records.length }}</b
      ><small>{{ t("studentCurriculum.courseUnit") }}</small>
    </div>
    <div>
      <span>{{ t("gradesTemplate.creditsEarned") }}</span
      ><b>{{ earnedCredits }}</b
      ><small>{{ t("gradesTemplate.credits") }}</small>
    </div>
    <div>
      <span>{{ t("gradesTemplate.weightedGPAThisTerm") }}</span
      ><b>{{ transcriptGpa }}</b
      ><small>{{ t('displayLabels.gpa') }}</small>
    </div>
  </section>

  <section class="transcript-list" v-loading="loading">
    <article
      v-for="record in transcript.records"
      :key="record.id"
      class="transcript-course-card"
      :class="{ clickable: record.evaluationMethod === 'Percentage' }"
      :role="
        record.evaluationMethod === 'Percentage' ? 'button' : undefined
      "
      :tabindex="record.evaluationMethod === 'Percentage' ? 0 : undefined"
      :aria-label="
        record.evaluationMethod === 'Percentage'
          ? t('gradesTemplate.viewGradeAnalysisForName', {
              name: record.courseName,
            })
          : undefined
      "
      @click="openStatistics(record)"
      @keydown.enter="openStatistics(record)"
      @keydown.space.prevent="openStatistics(record)"
    >
      <div class="transcript-course">
        <span>{{ record.termName }}</span>
        <h3>{{ record.courseName }}</h3>
        <p>
          {{
            t("gradesTemplate.codeTaskCreditsCredits", {
              code: record.courseCode,
              task: record.taskNumber,
              credits: record.credits,
            })
          }}
        </p>
      </div>
      <div class="grade-scale">
        <i v-for="tick in 11" :key="tick" />
        <span
          v-if="
            record.evaluationMethod === 'Percentage' &&
            record.totalScore != null
          "
          :class="scoreClass(record.totalScore)"
          :style="{ left: `${record.totalScore}%` }"
          >{{ record.totalScore }}</span
        >
      </div>
      <div
        class="transcript-result"
        :class="{ 'is-failed': record.isPassed === false }"
      >
        <span>{{ examStatusLabels[record.examStatus] }}</span>
        <b
          v-if="
            record.evaluationMethod === 'Percentage' &&
            record.totalScore != null
          "
          >{{ record.totalScore }}</b
        >
        <b v-else-if="record.result">{{
          gradeResultLabels[record.result]
        }}</b>
        <b v-else>—</b>
        <small>{{
          t("gradesTemplate.gpaValue", { value: record.gradePoint ?? "—" })
        }}</small>
        <span
          v-if="record.evaluationMethod === 'Percentage'"
          class="card-entry"
          >{{ t("gradesTemplate.viewGradeAnalysis") }}
          <el-icon><ArrowRight /></el-icon
        ></span>
        <el-button
          link
          type="warning"
          @click.stop="gradeAppealPanel?.openForRecord(record)"
          >{{ t("gradesTemplate.appealGrade") }}</el-button
        >
      </div>
      <section
        v-if="
          record.evaluationMethod === 'Percentage' &&
          transcriptComponents(record).length
        "
        class="grade-breakdown"
        :aria-label="
          t('gradesTemplate.gradeComponentsForName', {
            name: record.courseName,
          })
        "
      >
        <div class="grade-breakdown-label">
          {{ t("batchBusiness.gradeComponents") }}
        </div>
        <div class="grade-formula">
          <template
            v-for="(component, index) in transcriptComponents(record)"
            :key="`${component.name}-${index}`"
          >
            <div class="grade-formula-component">
              <span class="component-name"
                >{{ component.name }} {{ component.weight }}%</span
              >
              <strong
                >{{ formatScore(component.score) }} ×
                {{ component.weight }}%</strong
              >
            </div>
            <span
              v-if="index < transcriptComponents(record).length - 1"
              class="formula-operator"
              >+</span
            >
          </template>
          <span class="formula-operator equals">=</span>
          <div class="grade-formula-total">
            <span>{{ t("batchBusiness.totalScore") }}</span>
            <strong>{{ formatScore(record.totalScore) }}</strong>
          </div>
        </div>
      </section>
    </article>
    <el-empty
      v-if="!transcript.records.length"
      :description="t('workflowBatch.noPublishedGradesThisTerm')"
    />
  </section>
  <GradeAppealPanel
    ref="gradeAppealPanel"
    :student="true"
    :records="transcript.records"
  />
</template>

<style scoped>
.transcript-result.is-failed {
  color: #b42318;
  background: #fdecec;
  border: 1px solid #f4b8b2;
  border-radius: var(--radius-xs);
  padding: 8px;
}
.transcript-result.is-failed b {
  color: #b42318;
}
.transcript-course-card {
  transition:
    transform 0.18s ease,
    border-color 0.18s ease,
    box-shadow 0.18s ease;
}
.transcript-course-card.clickable {
  cursor: pointer;
}
.transcript-course-card.clickable:hover {
  transform: translateY(-2px);
  border-color: #91a8c8;
  box-shadow: 0 10px 24px rgb(31 66 112 / 9%);
}
.transcript-course-card:focus-visible {
  outline: 2px solid #315a9b;
  outline-offset: 3px;
}
.card-entry {
  display: inline-flex !important;
  align-items: center;
  justify-content: flex-end;
  gap: 4px;
  margin-top: 8px;
  color: #315a9b !important;
  font-size: 10px !important;
  font-weight: 700;
}
.grade-breakdown {
  grid-column: 1 / -1;
  display: grid;
  grid-template-columns: 70px minmax(0, 1fr);
  gap: 16px;
  padding-top: 15px;
  border-top: 1px solid #e7ebf1;
}
.grade-breakdown-label {
  padding-top: 5px;
  color: #657386;
  font-size: 10px;
  font-weight: 700;
  letter-spacing: 0.08em;
}
.grade-formula {
  display: flex;
  align-items: stretch;
  gap: 8px;
  min-width: 0;
  overflow-x: auto;
  padding-bottom: 2px;
}
.grade-formula-component {
  flex: 0 0 auto;
  min-width: 132px;
  display: grid;
  grid-template-rows: 1fr 1fr;
  background: linear-gradient(#f7f9fc 50%, #fff 50%);
  box-shadow:
    inset 0 1px #d9e1eb,
    inset 0 -1px #d9e1eb;
}
.component-name {
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 6px 10px 5px;
  color: #405875;
  border-bottom: 1px solid #d9e1eb;
  font-size: 11px;
  font-weight: 700;
  white-space: nowrap;
}
.grade-formula-component strong,
.grade-formula-total strong {
  color: #233d68;
  font:
    700 14px/1.25 Consolas,
    "Courier New",
    monospace;
  white-space: nowrap;
}
.grade-formula-component strong {
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 6px 10px;
}
.formula-operator {
  flex: 0 0 26px;
  align-self: center;
  color: #8190a3;
  font:
    400 20px/1 Georgia,
    serif;
  text-align: center;
}
.formula-operator.equals {
  color: #315a9b;
}
.grade-formula-total {
  flex: 0 0 auto;
  min-width: 88px;
  display: grid;
  grid-template-rows: 1fr 1fr;
  background: #eaf5f3;
  box-shadow:
    inset 0 1px #9fcfc7,
    inset 0 -1px #9fcfc7;
}
.grade-formula-total span {
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 6px 10px 5px;
  color: #176b70;
  border-bottom: 1px solid #9fcfc7;
  font-size: 11px;
  font-weight: 700;
}
.grade-formula-total strong {
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 6px 10px;
  color: #176b70;
  font-size: 19px;
}
@media (max-width: 760px) {
  .grade-breakdown {
    grid-template-columns: 1fr;
    gap: 7px;
  }
  .grade-breakdown-label {
    padding-top: 0;
  }
}
</style>
