import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { safe } from "../api/safe";
import type { AssessmentBatch } from "../types/batches";

type Dimension = NonNullable<AssessmentBatch["dimensionLocks"]>[number];

export function useBatchActions(load: () => Promise<void>) {
  const { t } = useI18n();

  async function changeStatus(row: AssessmentBatch, status: number) {
    await safe(async () => {
      await http.post(`/comprehensive-assessments/batches/${row.id}/status`, {
        status,
      });
      ElMessage.success(
        status === 2
          ? t("assessmentScript.termSchemePublishedLiveCalculationStarted")
          : t("assessmentScript.evidenceCollectionEnded"),
      );
      await load();
    });
  }
  async function calculateLive(row: AssessmentBatch) {
    await safe(async () => {
      await http.post(
        `/comprehensive-assessments/batches/${row.id}/calculate-live`,
      );
      ElMessage.success(t("assessmentScript.liveCalculationQueued"));
      await load();
    });
  }
  async function calculate(row: AssessmentBatch) {
    await safe(async () => {
      await http.post(`/comprehensive-assessments/batches/${row.id}/calculate`);
      ElMessage.success(t("assessmentScript.calculationQueued"));
      await load();
    });
  }
  async function lockDimension(row: AssessmentBatch, dimension: Dimension) {
    try {
      await ElMessageBox.confirm(
        t("assessmentScript.lock", { name: dimension.dimensionName }),
        t("assessmentScript.lockDimensionScores"),
        { type: "warning", confirmButtonText: t("assessmentScript.confirmLock") },
      );
      await http.post(
        `/comprehensive-assessments/batches/${row.id}/dimensions/${dimension.comprehensiveAssessmentDimensionId}/lock`,
        {},
      );
      ElMessage.success(
        t("assessmentScript.locked", { name: dimension.dimensionName }),
      );
      await load();
    } catch (error) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }
  async function unlockDimension(row: AssessmentBatch, dimension: Dimension) {
    try {
      const { value } = await ElMessageBox.prompt(
        t(
          "assessmentScript.unlockingInvalidatesOfficialResultsAndResumesLiveCalculationEnterAReason",
        ),
        t("assessmentScript.unlock", { name: dimension.dimensionName }),
        {
          inputType: "textarea",
          inputValidator: (v) =>
            Boolean(v?.trim()) || t("assessmentScript.enterAReasonForUnlocking"),
        },
      );
      await http.post(
        `/comprehensive-assessments/batches/${row.id}/dimensions/${dimension.comprehensiveAssessmentDimensionId}/unlock`,
        { reason: value },
      );
      ElMessage.success(
        t("assessmentScript.unlocked", { name: dimension.dimensionName }),
      );
      await load();
    } catch (error) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }
  async function publicize(row: AssessmentBatch) {
    await safe(async () => {
      await http.post(`/comprehensive-assessments/batches/${row.id}/publicize`, {
        note: t('businessDefaults.assessment.publicResults'),
      });
      ElMessage.success(t("assessmentScript.resultsEnteredPublicReview"));
      await load();
    });
  }
  async function publish(row: AssessmentBatch) {
    try {
      await ElMessageBox.confirm(
        t(
          "assessmentScript.studentsCanSeeFinalResultsAfterPublicationHaveAllAppealsBeenHandled",
        ),
        t("assessmentScript.finalPublication"),
        { type: "warning" },
      );
      await http.post(`/comprehensive-assessments/batches/${row.id}/publish`, {
        note: t('businessDefaults.assessment.finalResults'),
        force: false,
      });
      ElMessage.success(t("assessmentScript.assessmentResultsPublished"));
      await load();
    } catch (error) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  return { changeStatus, calculateLive, calculate, lockDimension, unlockDimension, publicize, publish };
}
