<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import { safe } from "../api/safe";
import { reactive, ref } from "vue";
import http from "../../../api/http";
import { scheduleType, scheduleNodeFields, allDimensionsLocked, type AssessmentSchedule } from "../schedule";

const { t } = useI18n();
const emit = defineEmits<{ saved: [] }>();
const saving = ref(false);
const scheduleDialog = ref(false);
const scheduleTarget = ref<AssessmentSchedule>();
const scheduleForm = reactive({
  planPublishAt: "",
  declarationOpenAt: "",
  declarationCloseAt: "",
  counselorDeadlineAt: "",
  collegeDeadlineAt: "",
  overallFreezeAt: "",
  publicityStartAt: "",
  publicityEndAt: "",
  finalPublishAt: "",
});

function openSchedule(row: AssessmentSchedule) {
  if (saving.value) return;
  scheduleTarget.value = row;
  for (const [nodeType, field] of scheduleNodeFields)
    scheduleForm[field] =
      row.scheduleNodes?.find((x) => scheduleType(x.nodeType) === nodeType)
        ?.scheduledAt ?? "";
  scheduleForm.overallFreezeAt ||=
    row.dimensionLocks?.find((x) => x.plannedLockAt)?.plannedLockAt ?? "";
  scheduleDialog.value = true;
}
const scheduleNodeCompleted = (nodeType: number) =>
  Boolean(
    scheduleTarget.value?.scheduleNodes?.some(
      (x) =>
        scheduleType(x.nodeType) === nodeType &&
        (x.status === "Completed" || x.status === 2),
    ),
  );
async function saveSchedule() {
  const target = scheduleTarget.value;
  if (!target || saving.value) return;
  const nodes = scheduleNodeFields
    .filter(([, field]) => scheduleForm[field])
    .map(([nodeType, field]) => ({
      nodeType,
      scheduledAt: scheduleForm[field],
      executionMode: 1,
    }));
  if (
    nodes.some(
      (x, index) =>
        index &&
        new Date(x.scheduledAt) < new Date(nodes[index - 1].scheduledAt),
    )
  )
    return ElMessage.warning(
      t("assessmentScript.scheduleMilestonesInWorkflowOrder"),
    );
  saving.value = true;
  await safe(async () => {
    await http.put(
      `/comprehensive-assessments/batches/${target.id}/schedule`,
      {
        nodes,
        dimensionLocks: (target.dimensionLocks ?? []).map(
          (x) => ({
            dimensionId: x.comprehensiveAssessmentDimensionId,
            plannedLockAt:
              scheduleForm.overallFreezeAt || x.plannedLockAt || null,
          }),
        ),
      },
    );
    scheduleDialog.value = false;
    ElMessage.success(t("assessmentScript.futureMilestonesUpdated"));
    emit("saved");
  });
  saving.value = false;
}

defineExpose({ openSchedule });
</script>

<template>
  <el-dialog
    v-model="scheduleDialog"
    :title="
      t('assessmentTemplate.editMilestonesName', {
        name: scheduleTarget?.name ?? '',
      })
    "
    width="820px"
  >
    <el-alert
      type="info"
      :closable="false"
      :title="
        t(
          'assessmentTemplate.afterPublicationOnlyFutureMilestonesCanBeChangedCompletedMilestonesAndLockedDimensionsAreNotRewritten',
        )
      "
    />
    <el-form class="schedule-edit-form" label-width="118px">
      <div class="schedule-form">
        <el-form-item :label="t('batchBusiness.planPublicationTime')"
          ><el-date-picker
            v-model="scheduleForm.planPublishAt"
            :disabled="scheduleNodeCompleted(1)"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.evidenceSubmissionOpens')"
          ><el-date-picker
            v-model="scheduleForm.declarationOpenAt"
            :disabled="scheduleNodeCompleted(4)"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.evidenceSubmissionDeadline')"
          ><el-date-picker
            v-model="scheduleForm.declarationCloseAt"
            :disabled="scheduleNodeCompleted(5)"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.counselorInitialReview')"
          ><el-date-picker
            v-model="scheduleForm.counselorDeadlineAt"
            :disabled="scheduleNodeCompleted(6)"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.collegeReview')"
          ><el-date-picker
            v-model="scheduleForm.collegeDeadlineAt"
            :disabled="scheduleNodeCompleted(7)"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.allDimensionsLocked')"
          ><el-date-picker
            v-model="scheduleForm.overallFreezeAt"
            :disabled="allDimensionsLocked(scheduleTarget)"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.publicNoticeBegins')"
          ><el-date-picker
            v-model="scheduleForm.publicityStartAt"
            :disabled="scheduleNodeCompleted(9)"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.publicNoticeEnds')"
          ><el-date-picker
            v-model="scheduleForm.publicityEndAt"
            :disabled="scheduleNodeCompleted(10)"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.finalPublication')"
          ><el-date-picker
            v-model="scheduleForm.finalPublishAt"
            :disabled="scheduleNodeCompleted(11)"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
      </div>
    </el-form>
    <template #footer
      ><el-button @click="scheduleDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" :loading="saving" @click="saveSchedule">{{
        t("assessmentTemplate.saveChanges")
      }}</el-button></template
    >
  </el-dialog>
</template>

<style scoped src="../schedule.css"></style>
