<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { Check, Promotion } from "@element-plus/icons-vue";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";

const props = defineProps<{
  sheetId: string;
  canEdit?: boolean;
  canReview?: boolean;
  canPublish?: boolean;
  disabled: boolean;
  beforeSubmit: () => Promise<boolean>;
  refresh: () => Promise<void>;
}>();
const busy = defineModel<boolean>("busy", { required: true });
const { t } = useI18n();

async function run(action: "submit" | "return" | "approve" | "publish") {
  if (busy.value || props.disabled) return;
  const id = props.sheetId;
  busy.value = true;
  try {
    if (action === "submit" && props.canEdit) {
      await ElMessageBox.confirm(
        t(
          "experimentGradesScript.afterSubmissionInstructorsCannotEditGradesUnlessTheCollegeReturnsThem",
        ),
        t("experimentGradesScript.submitLabGradesForReview"),
        {
          confirmButtonText: t("experimentGradesScript.confirmSubmission"),
          cancelButtonText: t("experimentGradesScript.continueChecking"),
          type: "warning",
        },
      );
      if (props.sheetId !== id || !await props.beforeSubmit()) return;
      await http.post(`/experiment-grades/sheets/${id}/submit`);
      ElMessage.success(t("experimentGradesScript.labGradesSubmittedForReview"));
    } else if (action === "approve" && props.canReview) {
      await http.post(`/experiment-grades/sheets/${id}/approve`);
      ElMessage.success(t("experimentGradesScript.labGradesApproved"));
    } else if (action === "return" && props.canReview) {
      const { value } = await ElMessageBox.prompt(
        t("experimentGradesScript.describeWhatTheInstructorNeedsToCorrect"),
        t("experimentGradesScript.returnLabGrades"),
        {
          confirmButtonText: t("experimentGradesScript.confirmReturn"),
          cancelButtonText: t("experimentGradesScript.cancel"),
          inputType: "textarea",
          inputValidator: (value) =>
            value.trim()
              ? true
              : t("experimentGradesScript.enterAReasonForReturning"),
        },
      );
      if (props.sheetId !== id) return;
      await http.post(`/experiment-grades/sheets/${id}/return`, { comment: value });
      ElMessage.success(t("experimentGradesScript.labGradesReturned"));
    } else if (action === "publish" && props.canPublish) {
      await ElMessageBox.confirm(
        t(
          "experimentGradesScript.afterPublicationStudentsCanSeeIndividualAndFinalLabGradesAndCourseGradesCanImportTheseResults",
        ),
        t("experimentGradesScript.publishLabGrades"),
        {
          confirmButtonText: t("experimentGradesScript.confirmPublication"),
          cancelButtonText: t("experimentGradesScript.notNow"),
          type: "warning",
        },
      );
      if (props.sheetId !== id) return;
      await http.post(`/experiment-grades/sheets/${id}/publish`);
      ElMessage.success(t("experimentGradesScript.labGradesPublishedToStudents"));
    } else return;
    if (props.sheetId === id) await props.refresh();
  } catch (error) {
    if (error !== "cancel" && error !== "close") ElMessage.error(apiErrorMessage(error));
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <el-button
    v-if="canEdit"
    type="primary"
    :icon="Promotion"
    :disabled="disabled || busy"
    @click="run('submit')"
    >{{ t("workflowBatch.submitForReview") }}</el-button
  >
  <el-button
    v-if="canReview"
    type="danger"
    plain
    :disabled="disabled || busy"
    @click="run('return')"
    >{{ t("workflowBatch.returnForRevision") }}</el-button
  >
  <el-button
    v-if="canReview"
    type="success"
    :icon="Check"
    :disabled="disabled || busy"
    @click="run('approve')"
    >{{ t("workflowBatch.approve") }}</el-button
  >
  <el-button
    v-if="canPublish"
    type="primary"
    :icon="Promotion"
    :disabled="disabled || busy"
    @click="run('publish')"
    >{{ t("workflowBatch.publishGrades") }}</el-button
  >
</template>
