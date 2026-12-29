<script setup lang="ts">
import { reactive } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";

const props = defineProps<{ load: (reset: boolean) => Promise<void> }>();
const { t } = useI18n();
const batchDialog = defineModel<boolean>({ required: true });
const saving = defineModel<boolean>("saving", { required: true });
const batchForm = reactive({
  name: "",
  academicYear: currentAcademicYear(),
  testDate: new Date().toISOString().slice(0, 10),
});

function currentAcademicYear() {
  const now = new Date();
  const year = now.getMonth() >= 8 ? now.getFullYear() : now.getFullYear() - 1;
  return `${year}-${year + 1}`;
}

async function createBatch() {
  if (saving.value) return;
  if (
    !batchForm.name.trim() ||
    !/^\d{4}-\d{4}$/.test(batchForm.academicYear) ||
    !batchForm.testDate
  ) {
    ElMessage.warning(
      t("physicalFitnessScript.enterTheBatchNameAcademicYearAndTestDate"),
    );
    return;
  }
  saving.value = true;
  try {
    await http.post("/physical-fitness/batches", batchForm);
    batchDialog.value = false;
    batchForm.name = "";
    ElMessage.success(t("physicalFitnessScript.fitnessBatchCreated"));
    await props.load(true);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}
</script>

<template>
  <el-dialog
    v-model="batchDialog"
    :title="t('fitnessTemplate.newFitnessTestBatch')"
    width="min(520px, 94vw)"
    ><el-form label-position="top"
      ><el-form-item :label="t('businessLabels.batchName')" required
        ><el-input
          v-model="batchForm.name"
          :placeholder="
            t('fitnessTemplate.forExampleFallFitnessTestForThe2026Cohort')
          "
          maxlength="150"
          show-word-limit
      /></el-form-item>
      <div class="form-grid">
        <el-form-item :label="t('baseData.academicYear')" required
          ><el-input
            v-model="batchForm.academicYear"
            placeholder="2026-2027" /></el-form-item
        ><el-form-item :label="t('batchBusiness.testDate')" required
          ><el-date-picker
            v-model="batchForm.testDate"
            type="date"
            value-format="YYYY-MM-DD"
        /></el-form-item>
      </div>
      <p class="form-tip">
        {{
          t(
            "fitnessTemplate.newBatchesUseTheCurrentNationalStandardHistoricalResultsRetainTheirOriginalScoringSnapshotWhenStandardsChange",
          )
        }}
      </p></el-form
    ><template #footer
      ><el-button @click="batchDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" :loading="saving" @click="createBatch">{{
        t("fitnessTemplate.createBatch")
      }}</el-button></template
    ></el-dialog
  >
</template>

<style scoped src="../formGrid.css"></style>
<style scoped>
.form-tip {
  padding: 11px 13px;
  background: #eef8f6;
  border-left: 3px solid var(--teal);
  color: #42635e;
  font-size: 13px;
}
</style>
