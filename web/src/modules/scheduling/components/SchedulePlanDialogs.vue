<script setup lang="ts">
import { reactive, ref } from "vue";
import { useI18n } from "vue-i18n";
import { academicTermLabel, academicTermOptionClass, type AcademicTermLike } from "../../../utils/academicTerms";
import http, { apiErrorMessage } from "../../../api/http";

interface SchedulePlan {
  id: string;
  academicTermId: string;
  name: string;
  version: string;
  notes?: string;
  status: string;
}

const props = defineProps<{
  terms: AcademicTermLike[];
  termId?: string;
  planCount: number;
  refreshPlans: (id?: string) => Promise<void>;
}>();
const { t } = useI18n();
const planForm = reactive({ academicTermId: "", name: "", version: "", notes: "" });
const cloneForm = reactive({ name: "", version: "" });
const cloneSourceId = ref("");
const planDialog = ref(false);
const cloneDialog = ref(false);
const editingPlanId = ref("");
const revisingPublishedPlan = ref(false);

function openPlan(plan?: SchedulePlan) {
  editingPlanId.value = plan?.id ?? "";
  Object.assign(planForm, {
    academicTermId: plan?.academicTermId ?? props.termId ?? "",
    name: plan?.name ?? "",
    version: plan?.version ?? `V${props.planCount + 1}`,
    notes: plan?.notes ?? "",
  });
  planDialog.value = true;
}

async function savePlan() {
  if (
    !planForm.academicTermId ||
    !planForm.name?.trim() ||
    !planForm.version?.trim()
  ) {
    ElMessage.warning(
      t("schedulesScript.enterTheTermVersionNameAndVersionNumber"),
    );
    return;
  }
  try {
    if (editingPlanId.value) {
      await http.put(`/schedules/plans/${editingPlanId.value}`, planForm);
    } else {
      await http.post("/schedules/plans", planForm);
    }
    planDialog.value = false;
    await props.refreshPlans();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function openClone(plan: SchedulePlan) {
  cloneSourceId.value = plan.id;
  revisingPublishedPlan.value = plan.status === "Published";
  Object.assign(cloneForm, {
    name: t('businessDefaults.schedules.revisedPlan', { name: plan.name }),
    version: `V${props.planCount + 1}`,
  });
  cloneDialog.value = true;
}

async function clonePlan() {
  try {
    const { data } = await http.post(
      `/schedules/plans/${cloneSourceId.value}/clone`,
      cloneForm,
    );
    cloneDialog.value = false;
    ElMessage.success(
      revisingPublishedPlan.value
        ? t(
            "schedulesScript.revisionDraftCreatedThePublishedTimetableRemainsActive",
          )
        : t("schedulesScript.copiedToAnEditableDraft"),
    );
    await props.refreshPlans(data.id);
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
        ? t('schedulesTemplate.editTimetableVersion')
        : t('schedulesTemplate.newTimetableVersion2')
    "
    width="560px"
  >
    <el-form label-position="top">
      <el-form-item :label="t('businessLabels.term')" required
        ><el-select v-model="planForm.academicTermId"
          ><el-option
            v-for="item in terms"
            :key="item.id"
            :label="academicTermLabel(item)"
            :value="item.id"
            :class="academicTermOptionClass(item)" /></el-select
      ></el-form-item>
      <el-form-item :label="t('schedulesTemplate.versionName')" required
        ><el-input
          v-model="planForm.name"
          :placeholder="
            t('schedulesTemplate.forExampleFirstPublishedTimetable')
          "
      /></el-form-item>
      <el-form-item :label="t('batchBusiness.version')" required
        ><el-input
          v-model="planForm.version"
          :placeholder="t('schedulesDynamic.versionExample')"
      /></el-form-item>
      <el-form-item :label="t('businessLabels.notes')"
        ><el-input v-model="planForm.notes" type="textarea" :rows="2"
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
    :title="
      revisingPublishedPlan
        ? t('schedulesTemplate.revisePublishedTimetable')
        : t('schedulesTemplate.copyTimetableVersion')
    "
    width="520px"
  >
    <el-alert
      v-if="revisingPublishedPlan"
      :title="
        t(
          'schedulesTemplate.anEditableRevisionDraftIsCreatedTheOriginalTimetableRemainsInEffectForTeachersAndStudentsUntilTheRevisionIsPublished',
        )
      "
      type="info"
      :closable="false"
      show-icon
    />
    <el-form label-position="top">
      <el-form-item :label="t('schedulesTemplate.newVersionName')" required
        ><el-input v-model="cloneForm.name"
      /></el-form-item>
      <el-form-item :label="t('batchBusiness.newVersion')" required
        ><el-input v-model="cloneForm.version"
      /></el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="cloneDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" @click="clonePlan">
        {{
          revisingPublishedPlan
            ? t("schedulesTemplate.createRevisionDraft")
            : t("venueManager.copy")
        }}
      </el-button>
    </template>
  </el-dialog>
</template>
