import { useI18n } from "vue-i18n";
import http, { apiErrorMessage } from "../../../api/http";
import { reactive, ref, type Ref } from "vue";
import { ElMessage, ElMessageBox } from "element-plus";
import { isAxiosError } from "axios";

export function useGradeReview(
  sheetId: () => string,
  recordPage: Ref<number>,
  missingRequiredOnly: Ref<boolean>,
  loadDetail: (page?: number, missingOnly?: boolean, keyword?: string) => Promise<void>,
  refreshTasks: () => Promise<void>,
) {
  const { t } = useI18n();
  const partialSubmitDialog = ref(false);
  const returnDialog = ref(false);

  const selectedGradeRecords = ref<{ id: string }[]>([]);

  const partialSubmitForm = reactive({
    regularScore: true,
    finalScore: false,
    gradeItemIds: [] as string[],
    finalEvaluation: false,
  });
  const returnComment = ref("");
  const returnBatchId = ref<string | null>(null);

  function handleGradeSelectionChange(rows: Record<string, unknown>[]) {
    selectedGradeRecords.value = rows.filter(
      (row): row is { id: string } => typeof row.id === "string",
    );
  }

  function openPartialSubmit() {
    if (!selectedGradeRecords.value.length) {
      ElMessage.warning(t("gradesScript.selectStudentsForBatchSubmission"));
      return;
    }
    partialSubmitForm.regularScore = true;
    partialSubmitForm.finalScore = false;
    partialSubmitForm.gradeItemIds = [];
    partialSubmitForm.finalEvaluation = false;
    partialSubmitDialog.value = true;
  }

  async function submitPartialGrades() {
    const hasComponent =
      partialSubmitForm.regularScore ||
      partialSubmitForm.finalScore ||
      partialSubmitForm.gradeItemIds.length > 0 ||
      partialSubmitForm.finalEvaluation;
    if (!hasComponent) {
      ElMessage.warning(t("gradesScript.selectAtLeastOneGradeItem"));
      return;
    }
    try {
      const result = (
        await http.post(`/grades/sheets/${sheetId()}/partial-submit`, {
          recordIds: selectedGradeRecords.value.map((record) => record.id),
          regularScore: partialSubmitForm.regularScore,
          finalScore: partialSubmitForm.finalScore,
          gradeItemIds: partialSubmitForm.gradeItemIds,
          finalEvaluation: partialSubmitForm.finalEvaluation,
        })
      ).data;
      partialSubmitDialog.value = false;
      ElMessage.success(
        t("gradesScript.locked", {
          students: result.submittedRecordCount,
          components: result.submittedComponentCount,
        }),
      );
      await loadDetail();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function submitSelectedStudentsForReview() {
    if (!selectedGradeRecords.value.length) {
      ElMessage.warning(t("gradesScript.selectStudentsForEarlyGradePublication"));
      return;
    }
    try {
      await ElMessageBox.confirm(
        t("gradesScript.submitBatch", {
          count: selectedGradeRecords.value.length,
        }),
        t("gradesScript.submitSelectedStudentGradesForReview"),
        {
          type: "warning",
          confirmButtonText: t("gradesScript.confirmSubmission"),
          cancelButtonText: t("gradesScript.cancel"),
        },
      );
      await http.post(`/grades/sheets/${sheetId()}/submit-records`, {
        recordIds: selectedGradeRecords.value.map((record) => record.id),
      });
      ElMessage.success(
        t("gradesScript.selectedGradesSubmittedForCollegeReview"),
      );
      await loadDetail();
    } catch (error) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function approveSubmissionBatch(batch: { id: string; studentCount: number }) {
    try {
      await http.post(`/grades/submission-batches/${batch.id}/approve`);
      ElMessage.success(t("gradesScript.thisBatchPassedCollegeReview"));
      await loadDetail();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  function openReturnBatch(batch: { id: string; studentCount: number }) {
    returnBatchId.value = batch.id;
    returnComment.value = "";
    returnDialog.value = true;
  }

  async function publishSubmissionBatch(batch: { id: string; studentCount: number }) {
    try {
      await ElMessageBox.confirm(
        t("gradesScript.publishBatch", { count: batch.studentCount }),
        t("gradesScript.publishSelectedStudentGrades"),
        {
          type: "warning",
          confirmButtonText: t("gradesScript.confirmPublication"),
          cancelButtonText: t("gradesScript.cancel"),
        },
      );
      await http.post(`/grades/submission-batches/${batch.id}/publish`);
      ElMessage.success(t("gradesScript.thisBatchOfGradesHasBeenPublished"));
      await loadDetail();
    } catch (error) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function submitSheet() {
    try {
      await ElMessageBox.confirm(
        t(
          "gradesScript.submissionLocksGradesAndSendsThemForCollegeReviewHaveAllGradesBeenChecked",
        ),
        t("gradesScript.submitGrades"),
        {
          type: "warning",
          confirmButtonText: t("gradesScript.confirmSubmission2"),
          cancelButtonText: t("gradesScript.continueChecking"),
        },
      );
      await http.post(`/grades/sheets/${sheetId()}/submit`);
      if (missingRequiredOnly.value) {
        missingRequiredOnly.value = false;
        recordPage.value = 1;
      }
      ElMessage.success(t("gradesScript.gradeSheetSubmittedForReview"));
      await refreshTasks();
    } catch (error) {
      if (error === "cancel" || error === "close") return;
      ElMessage.error(apiErrorMessage(error));
      if (
        isAxiosError(error) &&
        error.response?.data?.code === "grades.required_entries_missing"
      ) {
        await loadDetail(1, true, "");
      }
    }
  }

  async function approveSheet() {
    try {
      await http.post(`/grades/sheets/${sheetId()}/approve`);
      ElMessage.success(t("gradesScript.gradeSheetApproved"));
      await refreshTasks();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  function openReturn() {
    returnBatchId.value = null;
    returnComment.value = "";
    returnDialog.value = true;
  }

  async function returnSheet() {
    if (!returnComment.value.trim()) {
      ElMessage.warning(
        t("gradesScript.describeWhatTheInstructorNeedsToCorrect"),
      );
      return;
    }
    try {
      const url = returnBatchId.value
        ? `/grades/submission-batches/${returnBatchId.value}/return`
        : `/grades/sheets/${sheetId()}/return`;
      await http.post(url, {
        comment: returnComment.value,
      });
      returnDialog.value = false;
      ElMessage.success(
        returnBatchId.value
          ? t("gradesScript.thisBatchWasReturnedToTheInstructor")
          : t("gradesScript.gradeSheetReturnedToTheInstructor"),
      );
      if (returnBatchId.value) await loadDetail();
      else await refreshTasks();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function publishSheet() {
    try {
      await ElMessageBox.confirm(
        t(
          "gradesScript.studentsCanSeeGradesAfterPublicationAndThisVersionWillBeLockedPublish",
        ),
        t("gradesScript.publishGrades"),
        {
          type: "warning",
          confirmButtonText: t("gradesScript.confirmPublication"),
          cancelButtonText: t("gradesScript.cancel"),
        },
      );
      await http.post(`/grades/sheets/${sheetId()}/publish`);
      ElMessage.success(t("gradesScript.gradesPublishedToStudents"));
      await refreshTasks();
    } catch (error) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  return {
    selectedGradeRecords, handleGradeSelectionChange, partialSubmitDialog, partialSubmitForm,
    openPartialSubmit, submitPartialGrades, submitSelectedStudentsForReview, submitSheet,
    approveSubmissionBatch, openReturnBatch, publishSubmissionBatch,
    returnDialog, returnComment, returnBatchId, approveSheet, openReturn, returnSheet, publishSheet,
  };
}
