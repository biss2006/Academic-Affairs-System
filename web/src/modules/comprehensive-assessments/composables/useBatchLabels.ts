import { computed } from "vue";
import { useI18n } from "vue-i18n";
import { enumCode } from "../schedule";

export const batchStatus = (v: unknown) =>
  enumCode(v, {
    Draft: 1,
    Collecting: 2,
    Reviewing: 3,
    Publicizing: 4,
    Published: 5,
  });

export function useBatchLabels() {
  const { t } = useI18n();
  const batchStatusLabels = computed<Record<string | number, string>>(() => ({
    1: t("assessmentScript.draft"),
    2: t("assessmentScript.collectingEvidence"),
    3: t("assessmentScript.reviewAndCalculation"),
    4: t("assessmentScript.publicReview"),
    5: t("assessmentScript.published"),
    Draft: t("assessmentScript.draft"),
    Collecting: t("assessmentScript.collectingEvidence"),
    Reviewing: t("assessmentScript.reviewAndCalculation"),
    Publicizing: t("assessmentScript.publicReview"),
    Published: t("assessmentScript.published"),
  }));
  const scheduleLabels = computed<Record<number, string>>(() => ({
    1: t("assessmentScript.planPublished"),
    4: t("assessmentScript.evidenceOpens"),
    5: t("assessmentScript.evidenceCloses"),
    6: t("assessmentScript.counselorReviewDeadline"),
    7: t("assessmentScript.collegeReviewDeadline"),
    8: t("assessmentScript.overallFreeze"),
    9: t("assessmentScript.publicReviewStarts"),
    10: t("assessmentScript.publicReviewEnds"),
    11: t("assessmentScript.finalPublication"),
  }));

  return { batchStatusLabels, scheduleLabels };
}
