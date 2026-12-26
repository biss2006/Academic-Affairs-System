<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http from "../../../api/http";
import { safe } from "../api/safe";
import { reactive, ref } from "vue";

const emit = defineEmits<{ saved: [] }>();
const { t } = useI18n();
const saving = ref(false);
const appealDialog = ref(false);
const appealForm = reactive({ batchId: "", resultDetailId: "", reason: "" });

function openAppeal(result: { batchId: string }, detail?: { id: string }) {
  if (saving.value) return;
  Object.assign(appealForm, {
    batchId: result.batchId,
    resultDetailId: detail?.id ?? "",
    reason: "",
  });
  appealDialog.value = true;
}
async function submitAppeal() {
  if (saving.value) return;
  saving.value = true;
  await safe(async () => {
    await http.post("/comprehensive-assessments/appeals", {
      ...appealForm,
      resultDetailId: appealForm.resultDetailId || null,
    });
    appealDialog.value = false;
    ElMessage.success(t("assessmentScript.appealSubmitted"));
    emit("saved");
  });
  saving.value = false;
}

defineExpose({ openAppeal });
</script>

<template>
  <el-dialog
    v-model="appealDialog"
    :title="t('batchBusiness.submitAssessmentAppeal')"
    width="560px"
    ><el-input
      v-model="appealForm.reason"
      type="textarea"
      :rows="5"
      maxlength="1000"
      show-word-limit
      :placeholder="
        t('batchBusiness.describeTheProblemWithTheDataOrCalculation')
      "
    /><template #footer
      ><el-button @click="appealDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" :loading="saving" @click="submitAppeal">{{
        t("attendanceBatch.submitAppeal")
      }}</el-button></template
    ></el-dialog
  >
</template>
