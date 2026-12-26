<script setup lang="ts">
import { computed } from "vue";
import { useI18n } from "vue-i18n";
import { previewTotal } from "../preview";
import type { EntrySheet } from "../types/register";

const { t } = useI18n();
const props = defineProps<{
  detail: EntrySheet;
  sheet?: { completedCount?: number; passedCount?: number } | null;
  evaluationMethodLabels: Record<string, string>;
}>();

const completedCount = computed(
  () => props.sheet?.completedCount ?? 0,
);
const averageScore = computed(() => {
  const scores = (props.detail?.records ?? [])
    .map((record) =>
      props.detail.canEdit && ["Normal", "Deferred"].includes(record.examStatus)
        ? previewTotal(props.detail, record)
        : record.totalScore,
    )
    .filter((value: number | string | null | undefined) => value != null && value !== "")
    .map(Number)
    .filter((value: number) => Number.isFinite(value));
  if (!scores.length) return "—";
  return (
    scores.reduce((sum: number, value: number) => sum + value, 0) /
    scores.length
  ).toFixed(1);
});
const passRate = computed(() => {
  const completed = Number(props.sheet?.completedCount ?? 0);
  if (!completed) return "—";
  return `${Math.round((Number(props.sheet?.passedCount ?? 0) / completed) * 100)}%`;
});
</script>

<template>
  <section class="grade-register-ruler">
    <div>
      <span>{{ t("eventAnalytics.students") }}</span
      ><b>{{ detail.rosterTotal ?? detail.recordTotal }}</b>
    </div>
    <div>
      <span>{{ t("graduationClearance.statuses.Completed") }}</span
      ><b>{{ completedCount }}</b>
    </div>
    <div>
      <span>{{ t("workflowBatch.pageAverage") }}</span
      ><b>{{ averageScore }}</b>
    </div>
    <div>
      <span>{{ t("workflowBatch.passRate") }}</span
      ><b>{{ passRate }}</b>
    </div>
    <p>
      {{ evaluationMethodLabels[detail.evaluationMethod] }} ·
      {{
        t("gradesTemplate.courseworkWeight", {
          weight: detail.regularWeight,
        })
      }}
      <template v-if="detail.items?.length">{{
        detail.items
          .map((item) => ` · ${item.name} ${item.weight}%`)
          .join("")
      }}</template>
      {{
        t("gradesTemplate.finalExamWeight", {
          weight: detail.finalWeight,
        })
      }}
    </p>
  </section>
</template>
