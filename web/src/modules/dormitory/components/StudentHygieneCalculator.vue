<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed, ref, watch } from "vue";

interface Score {
  dormitoryHygieneBatchId: string;
  batchName: string;
  inspectionDate: string;
  totalScore: number;
  isViolation: boolean;
}
interface Term {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  isCurrent?: boolean;
  isEnabled?: boolean;
}
const props = defineProps<{
  terms: Term[];
  scores: Score[];
  fmt: (date?: string) => string;
}>();
const { t } = useI18n();
const studentTermId = ref(""),
  studentBatchIds = ref<string[]>([]);

watch(() => props.terms, terms => {
  if (terms.some(term => term.id === studentTermId.value)) return;
  const preferred = terms.find(term => term.isCurrent) ?? terms.find(term => term.isEnabled) ?? terms[0];
  studentTermId.value = preferred?.id ?? "";
}, { immediate: true });

const studentTermScores = computed(() => {
  const term = props.terms.find((x) => x.id === studentTermId.value);
  return term
    ? props.scores.filter(
        (x) =>
          x.inspectionDate >= term.startDate &&
          x.inspectionDate <= term.endDate,
      )
    : [];
});
watch(studentTermScores, scores => {
  studentBatchIds.value = scores.map(score => score.dormitoryHygieneBatchId);
}, { immediate: true });

const studentCalculatorScores = computed(() => {
  const selected = new Set(studentBatchIds.value);
  return studentTermScores.value.filter(score => selected.has(score.dormitoryHygieneBatchId));
});
const studentCalculatorAverage = computed(() =>
  studentCalculatorScores.value.length
    ? studentCalculatorScores.value.reduce(
        (sum, x) => sum + Number(x.totalScore),
        0,
      ) / studentCalculatorScores.value.length
    : null,
);
const studentCalculatorViolations = computed(
  () => studentCalculatorScores.value.filter((x) => x.isViolation).length,
);
</script>

<template>
  <section class="panel calculator">
    <div class="title">
      <div>
        <h2>{{ t("dormTemplate.termHygieneAverageCalculator") }}</h2>
        <p>
          {{
            t(
              "dormTemplate.calculatedOnlyInThisBrowserAndNotSavedExcludeInspectionBatchesAsNeeded",
            )
          }}
        </p>
      </div>
      <div class="calculator-result">
        <b>{{
          studentCalculatorAverage === null
            ? "—"
            : studentCalculatorAverage.toFixed(2)
        }}</b
        ><span>{{ t("courseStats.average") }}</span>
      </div>
    </div>
    <div class="filters">
      <el-select
        v-model="studentTermId"
        :placeholder="t('batchBusiness.selectTerm')"
        ><el-option
          v-for="term in terms"
          :key="term.id"
          :label="term.name"
          :value="term.id" /></el-select
      ><el-select
        v-model="studentBatchIds"
        multiple
        collapse-tags
        collapse-tags-tooltip
        :placeholder="t('batchBusiness.selectBatchesToInclude')"
        ><el-option
          v-for="score in studentTermScores"
          :key="score.dormitoryHygieneBatchId"
          :label="
            t('dormTemplate.nameDateScorePoints', {
              name: score.batchName,
              date: fmt(score.inspectionDate),
              score: score.totalScore,
            })
          "
          :value="score.dormitoryHygieneBatchId"
      /></el-select>
    </div>
    <p>
      {{
        t(
          "dormTemplate.includesCountBatchesAndViolationsViolationsScoresAroundTransfersAndCheckoutAreMatchedToAccommodationHistoryOnTheInspectionDate",
          {
            count: studentCalculatorScores.length,
            violations: studentCalculatorViolations,
          },
        )
      }}
    </p>
  </section>
</template>

<style scoped src="../panel.css"></style>
<style scoped src="../section.css"></style>
<style scoped>
.calculator {
  border-color: #c7dfd4;
  background: linear-gradient(135deg, #fff, #f3faf6);
}
.calculator .filters .el-select:last-child {
  flex: 1;
  min-width: 320px;
}
.calculator-result {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
}
.calculator-result b {
  font-size: 34px;
  color: #24624f;
}
.calculator-result span {
  font-size: 12px;
  color:var(--muted);
}
</style>
