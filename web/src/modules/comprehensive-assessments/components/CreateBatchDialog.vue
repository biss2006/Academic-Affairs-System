<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http from "../../../api/http";
import { safe } from "../api/safe";
import { computed, reactive, ref } from "vue";
import { orderedSchedule } from "../schedule";
import type { AssessmentScheme } from "../types/assessment";

const props = defineProps<{
  schemes: AssessmentScheme[];
  terms: { id: string; name: string }[];
}>();
const emit = defineEmits<{ saved: [] }>();
const { t } = useI18n();
const saving = ref(false);
const batchDialog = ref(false);
const emptyBatch = () => ({
  schemeId: "",
  name: "",
  academicYear: "",
  academicTermId: "",
  notes: "",
  liveEstimationEnabled: true,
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
const batchForm = reactive(emptyBatch());
const publishedSchemes = computed(() =>
  props.schemes.filter(scheme => scheme.status === "Published" || scheme.status === 2),
);
const selectedScheme = computed(() =>
  publishedSchemes.value.find(scheme => scheme.id === batchForm.schemeId),
);

function open() {
  if (saving.value) return;
  Object.assign(batchForm, emptyBatch(), { schemeId: publishedSchemes.value[0]?.id ?? "" });
  batchDialog.value = true;
}
defineExpose({ open });

async function createBatch() {
  if (saving.value || !selectedScheme.value) return;
  const scheduleNodes = orderedSchedule(batchForm);
  if (!scheduleNodes)
    return ElMessage.warning(
      t("assessmentScript.scheduleMilestonesInWorkflowOrder"),
    );
  saving.value = true;
  await safe(async () => {
    await http.post("/comprehensive-assessments/batches", {
      schemeId: batchForm.schemeId,
      name: batchForm.name,
      academicYear: batchForm.academicYear,
      academicTermId: batchForm.academicTermId || null,
      notes: batchForm.notes || null,
      liveEstimationEnabled: batchForm.liveEstimationEnabled,
      scheduleNodes,
      dimensionLocks: (selectedScheme.value?.dimensions ?? []).map(
        (x) => ({
          dimensionId: x.id,
          plannedLockAt: batchForm.overallFreezeAt || null,
        }),
      ),
    });
    batchDialog.value = false;
    ElMessage.success(t("assessmentScript.termAssessmentPlanCreated"));
    emit("saved");
  });
  saving.value = false;
}
</script>

<template>
  <el-dialog
    v-model="batchDialog"
    :title="t('assessmentTemplate.newTermAssessmentPlan')"
    width="820px"
  >
    <el-form label-width="118px">
      <div class="form-grid">
        <el-form-item :label="t('batchBusiness.assessmentPlan')"
          ><el-select v-model="batchForm.schemeId" style="width: 100%"
            ><el-option
              v-for="x in publishedSchemes"
              :key="x.id"
              :label="`${x.name} v${x.version}`"
              :value="x.id" /></el-select
        ></el-form-item>
        <el-form-item :label="t('batchBusiness.planName')"
          ><el-input v-model="batchForm.name"
        /></el-form-item>
        <el-form-item :label="t('baseData.academicYear')"
          ><el-input
            v-model="batchForm.academicYear"
            :placeholder="t('assessmentTemplate.forExample20262027')"
        /></el-form-item>
        <el-form-item :label="t('businessLabels.term')"
          ><el-select
            v-model="batchForm.academicTermId"
            clearable
            style="width: 100%"
            ><el-option
              v-for="x in terms"
              :key="x.id"
              :label="x.name"
              :value="x.id" /></el-select
        ></el-form-item>
      </div>
      <div class="subhead">
        <h3>{{ t("assessmentTemplate.milestones") }}</h3>
        <el-switch
          v-model="batchForm.liveEstimationEnabled"
          :active-text="t('assessmentTemplate.studentLiveEstimates')"
        />
      </div>
      <div class="schedule-form">
        <el-form-item :label="t('batchBusiness.planPublicationTime')"
          ><el-date-picker
            v-model="batchForm.planPublishAt"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
            :placeholder="t('assessmentTemplate.canBePublishedManuallyNow')"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.evidenceSubmissionOpens')"
          ><el-date-picker
            v-model="batchForm.declarationOpenAt"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.evidenceSubmissionDeadline')"
          ><el-date-picker
            v-model="batchForm.declarationCloseAt"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.counselorInitialReview')"
          ><el-date-picker
            v-model="batchForm.counselorDeadlineAt"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.collegeReview')"
          ><el-date-picker
            v-model="batchForm.collegeDeadlineAt"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.allDimensionsLocked')"
          ><el-date-picker
            v-model="batchForm.overallFreezeAt"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.publicNoticeBegins')"
          ><el-date-picker
            v-model="batchForm.publicityStartAt"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.publicNoticeEnds')"
          ><el-date-picker
            v-model="batchForm.publicityEndAt"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.finalPublication')"
          ><el-date-picker
            v-model="batchForm.finalPublishAt"
            type="datetime"
            value-format="YYYY-MM-DDTHH:mm:ssZ"
        /></el-form-item>
      </div>
      <el-alert
        v-if="selectedScheme"
        type="info"
        :closable="false"
        :title="
          t(
            'assessmentTemplate.usesNameVVersionTheRuleVersionRemainsFixedAfterPublicationDimensionsCanBeLockedIndependently',
            { name: selectedScheme.name, version: selectedScheme.version },
          )
        "
      />
    </el-form>
    <template #footer
      ><el-button @click="batchDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" :loading="saving" :disabled="!selectedScheme" @click="createBatch">{{
        t("assessmentTemplate.createPlan")
      }}</el-button></template
    >
  </el-dialog>
</template>

<style scoped src="../forms.css"></style>
<style scoped src="../schedule.css"></style>
