<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed, reactive, ref } from "vue";
import http, { apiErrorMessage } from "../../../api/http";

interface Plan {
  id: string;
  status: string;
  majorId: string;
  name: string;
  version: string;
  effectiveGrade: number;
  totalCredits: number;
  description?: string;
}

const props = defineProps<{
  majors: { id: string; name: string }[];
  confirmPublishedChange: (action: string, published: boolean) => Promise<boolean>;
}>();
const emit = defineEmits<{ saved: [] }>();
const { t } = useI18n();
const sourcePlanId = ref("");
const planDialog = ref(false);
const cloneDialog = ref(false);
const editingPlanId = ref("");
const editingPlanStatus = ref("");
const planForm = reactive<Record<string, any>>({});
const cloneForm = reactive<Record<string, any>>({});
const isEditingPublished = computed(
  () => editingPlanStatus.value === "Published",
);

function openPlan(row?: Plan) {
  editingPlanId.value = row?.id ?? "";
  editingPlanStatus.value = row?.status ?? "";
  Object.keys(planForm).forEach((key) => delete planForm[key]);
  Object.assign(planForm, {
    majorId: row?.majorId,
    name: row?.name ?? "",
    version: row?.version ?? t('businessDefaults.curriculum.version', { year: new Date().getFullYear() }),
    effectiveGrade: row?.effectiveGrade ?? new Date().getFullYear(),
    totalCredits: row?.totalCredits ?? 160,
    description: row?.description ?? "",
  });
  planDialog.value = true;
}

async function savePlan() {
  if (
    !planForm.majorId ||
    !planForm.name?.trim() ||
    !planForm.version?.trim()
  ) {
    ElMessage.warning(t("curriculumScript.enterTheMajorPlanNameAndVersion"));
    return;
  }
  if (
    editingPlanId.value &&
    !(await props.confirmPublishedChange(t("curriculumScript.planDetails"), isEditingPublished.value))
  )
    return;
  try {
    if (editingPlanId.value) {
      await http.put(`/curriculum-plans/${editingPlanId.value}`, planForm);
    } else {
      await http.post("/curriculum-plans", planForm);
    }
    ElMessage.success(
      editingPlanId.value
        ? t("curriculumScript.planDetailsUpdated")
        : t("curriculumScript.draftCurriculumCreated"),
    );
    planDialog.value = false;
    emit("saved");
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function openClone(plan: Plan) {
  sourcePlanId.value = plan.id;
  Object.assign(cloneForm, {
    name: plan.name,
    version: t('businessDefaults.curriculum.version', { year: new Date().getFullYear() }),
    effectiveGrade: Math.max(
      new Date().getFullYear(),
      plan.effectiveGrade + 1,
    ),
  });
  cloneDialog.value = true;
}

async function clonePlan() {
  try {
    await http.post(`/curriculum-plans/${sourcePlanId.value}/clone`, cloneForm);
    ElMessage.success(t("curriculumScript.copiedToANewDraftVersion"));
    cloneDialog.value = false;
    emit("saved");
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

defineExpose({ openPlan, openClone });
</script>

<template>
  <el-dialog
    v-model="planDialog"
    :title="
      editingPlanId
        ? t('curriculumTemplate.editCurriculum')
        : t('curriculumTemplate.newCurriculum')
    "
    width="620px"
  >
    <el-alert
      v-if="isEditingPublished"
      type="warning"
      show-icon
      :closable="false"
      :title="
        t(
          'curriculumTemplate.changesToAPublishedPlanTakeEffectImmediatelyMajorEnrollmentYearAndVersionAreLockedCopyItToANewVersionToChangeThem',
        )
      "
    />
    <el-form label-position="top">
      <el-form-item :label="t('batchBusiness.applicableMajor')" required>
        <el-select
          v-model="planForm.majorId"
          filterable
          :disabled="isEditingPublished"
          ><el-option
            v-for="item in majors"
            :key="item.id"
            :label="item.name"
            :value="item.id"
        /></el-select>
      </el-form-item>
      <el-form-item :label="t('batchBusiness.planName2')" required
        ><el-input v-model="planForm.name"
      /></el-form-item>
      <div class="form-grid">
        <el-form-item :label="t('batchBusiness.version')" required
          ><el-input
            v-model="planForm.version"
            :disabled="isEditingPublished"
        /></el-form-item>
        <el-form-item
          :label="t('batchBusiness.applicableEnrollmentYear')"
          required
          ><el-input-number
            v-model="planForm.effectiveGrade"
            :min="2000"
            :max="2200"
            :disabled="isEditingPublished"
        /></el-form-item>
      </div>
      <el-form-item
        :label="t('batchBusiness.totalCreditsRequiredForGraduation')"
        required
        ><el-input-number
          v-model="planForm.totalCredits"
          :min="0.1"
          :precision="1"
          :step="0.5"
      /></el-form-item>
      <el-form-item :label="t('batchBusiness.planDescription')"
        ><el-input v-model="planForm.description" type="textarea" :rows="3"
      /></el-form-item>
    </el-form>
    <template #footer
      ><el-button @click="planDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="savePlan">{{
        t("businessLabels.save")
      }}</el-button></template
    >
  </el-dialog>

  <el-dialog
    v-model="cloneDialog"
    :title="t('batchBusiness.reviseCurriculumAndCreateDraft')"
    width="520px"
  >
    <p class="form-help">
      {{
        t(
          "curriculumTemplate.copyTheEntirePlanToAnIndependentDraftCoursesModulesAndImportedCourseGroupsCanBeRevisedWithoutAffectingTheOriginal",
        )
      }}
    </p>
    <el-form label-position="top">
      <el-form-item :label="t('batchBusiness.planName2')" required
        ><el-input v-model="cloneForm.name"
      /></el-form-item>
      <div class="form-grid">
        <el-form-item :label="t('batchBusiness.newVersion')" required
          ><el-input v-model="cloneForm.version"
        /></el-form-item>
        <el-form-item
          :label="t('batchBusiness.applicableEnrollmentYear')"
          required
          ><el-input-number
            v-model="cloneForm.effectiveGrade"
            :min="2000"
            :max="2200"
        /></el-form-item>
      </div>
    </el-form>
    <template #footer
      ><el-button @click="cloneDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="clonePlan">{{
        t("curriculumTemplate.createRevisionDraft")
      }}</el-button></template
    >
  </el-dialog>
</template>
