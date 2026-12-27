<script setup lang="ts">
import { reactive, ref } from "vue";
import { useI18n } from "vue-i18n";
import http, { apiErrorMessage } from "../../../api/http";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
  type AcademicTermLike,
} from "../../../utils/academicTerms";

const props = defineProps<{
  terms: AcademicTermLike[];
  makeup?: boolean;
  reload: () => Promise<void>;
}>();
const { t } = useI18n();
const planForm = reactive({ academicTermId: "", name: "", notes: "" });
const planDialog = ref(false);
const saving = ref(false);

function openPlan() {
  Object.assign(planForm, {
    academicTermId: defaultAcademicTermId(props.terms) ?? "",
    name: "",
    notes: "",
  });
  planDialog.value = true;
}
async function savePlan() {
  if (saving.value) return;
  saving.value = true;
  try {
    await http.post(props.makeup ? "/makeup-exams/plans" : "/exams/plans", planForm);
    planDialog.value = false;
    await props.reload();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ openPlan });
</script>

<template>
  <el-dialog
    v-model="planDialog"
    :title="makeup ? t('examsTemplate.newMakeupExamPlan') : t('examsTemplate.newExamPlan')"
    width="600px"
  >
    <el-form label-position="top">
      <el-form-item :label="t('businessLabels.term')">
        <el-select v-model="planForm.academicTermId">
          <el-option
            v-for="x in terms"
            :key="x.id"
            :label="academicTermLabel(x)"
            :value="x.id"
            :class="academicTermOptionClass(x)"
          />
        </el-select>
      </el-form-item>
      <el-form-item :label="t('batchBusiness.planName')"
        ><el-input v-model="planForm.name" maxlength="120"
      /></el-form-item>
      <el-form-item :label="t('businessLabels.description')"
        ><el-input v-model="planForm.notes" type="textarea" maxlength="500"
      /></el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="planDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" :loading="saving" @click="savePlan">{{
        t("workflowBatch.saveDraft")
      }}</el-button>
    </template>
  </el-dialog>

  <!-- Session Dialog -->
</template>
