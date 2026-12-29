<script setup lang="ts">
import { onBeforeUnmount, reactive, ref, watch } from "vue";
import { useI18n } from "vue-i18n";
import { UserFilled } from "@element-plus/icons-vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { genderCode, itemValue, statusCode, type EnumValue, type RecordRow } from "../records";

type StudentInfo = Pick<RecordRow, "studentNumber" | "name" | "gender" | "collegeName" | "className">;
const props = defineProps<{
  batchId: string;
  statusLabels: Record<number, string>;
  genderLabel: (gender: EnumValue) => string;
  refresh: (batchId: string) => Promise<void>;
}>();
const saving = defineModel<boolean>("saving", { required: true });
const { t } = useI18n();
const studentInfo = ref<StudentInfo>();
const recordDialog = ref(false);
const recordForm = reactive(emptyRecord());
function emptyRecord() {
  return {
    id: "",
    studentNumber: "",
    status: 1,
    gradeLevel: undefined as number | undefined,
    heightCm: undefined as number | undefined,
    weightKg: undefined as number | undefined,
    vitalCapacityMl: undefined as number | undefined,
    sprint50MSeconds: undefined as number | undefined,
    sitAndReachCm: undefined as number | undefined,
    standingLongJumpCm: undefined as number | undefined,
    strengthCount: undefined as number | undefined,
    enduranceRunSeconds: undefined as number | undefined,
    specialReason: "",
    notes: "",
  };
}
function editRecord(row?: RecordRow) {
  Object.assign(recordForm, emptyRecord());
  studentInfo.value = undefined;
  if (row) {
    Object.assign(recordForm, {
      id: row.id,
      studentNumber: row.studentNumber,
      status: statusCode(row.status),
      gradeLevel: row.gradeLevel,
      heightCm: itemValue(row, 1),
      weightKg: itemValue(row, 2),
      vitalCapacityMl: itemValue(row, 4),
      sprint50MSeconds: itemValue(row, 5),
      sitAndReachCm: itemValue(row, 6),
      standingLongJumpCm: itemValue(row, 7),
      strengthCount: itemValue(row, 8),
      enduranceRunSeconds: itemValue(row, 9),
      specialReason: row.specialReason ?? "",
      notes: row.notes ?? "",
    });
    studentInfo.value = row;
  }
  recordDialog.value = true;
}
let lookup: AbortController | undefined;
function cancelLookup() {
  lookup?.abort();
  lookup = undefined;
}
watch(() => recordForm.studentNumber, () => {
  cancelLookup();
  studentInfo.value = undefined;
}, { flush: "sync" });
watch(recordDialog, visible => {
  if (!visible) cancelLookup();
});
onBeforeUnmount(cancelLookup);

async function lookupStudent() {
  cancelLookup();
  const studentNumber = recordForm.studentNumber.trim();
  if (!studentNumber) return;
  const controller = new AbortController();
  lookup = controller;
  try {
    const { data } = await http.get<StudentInfo>("/physical-fitness/students/lookup", {
      params: { studentNumber },
      signal: controller.signal,
    });
    if (!controller.signal.aborted) studentInfo.value = data;
  } catch {
    if (!controller.signal.aborted) {
      ElMessage.warning(t("physicalFitnessScript.studentNotFoundOrOutsideYourDataScope"));
    }
  } finally {
    if (lookup === controller) lookup = undefined;
  }
}
function validateRecord() {
  if (!recordForm.studentNumber.trim())
    return t("physicalFitnessScript.enterTheStudentNumber");
  if (
    recordForm.status === 1 &&
    [
      recordForm.heightCm,
      recordForm.weightKg,
      recordForm.vitalCapacityMl,
      recordForm.sprint50MSeconds,
      recordForm.sitAndReachCm,
      recordForm.standingLongJumpCm,
      recordForm.strengthCount,
      recordForm.enduranceRunSeconds,
    ].some((value) => value == null)
  )
    return t(
      "physicalFitnessScript.allEightTestResultsAreRequiredForANormalRecord",
    );
  if ([3, 4].includes(recordForm.status) && !recordForm.specialReason.trim())
    return t("physicalFitnessScript.aReasonIsRequiredForDeferredOrExemptTests");
}
async function saveRecord() {
  if (saving.value) return;
  const batchId = props.batchId;
  const validation = validateRecord();
  if (validation) {
    ElMessage.warning(validation);
    return;
  }
  saving.value = true;
  try {
    await http.put(`/physical-fitness/batches/${batchId}/records`, {
      records: [{ ...recordForm, id: undefined }],
    });
    recordDialog.value = false;
    ElMessage.success(
      recordForm.status === 1
        ? t("physicalFitnessScript.recordSavedAndRescored")
        : t("physicalFitnessScript.specialStatusSaved"),
    );
    await props.refresh(batchId);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ editRecord });
</script>

<template>
  <el-dialog
    v-model="recordDialog"
    :title="
      recordForm.id
        ? t('fitnessTemplate.editFitnessRecord')
        : t('fitnessTemplate.addFitnessRecord')
    "
    width="min(820px, 96vw)"
    ><el-form label-position="top"
      ><div class="form-grid three">
        <el-form-item :label="t('businessLabels.studentNumber')" required
          ><el-input
            v-model="recordForm.studentNumber"
            :disabled="!!recordForm.id"
            :placeholder="
              t('batchBusiness.studentIsIdentifiedWhenTheFieldLosesFocus')
            "
            @blur="lookupStudent" /></el-form-item
        ><el-form-item :label="t('batchBusiness.fitnessTestStatus')" required
          ><el-select v-model="recordForm.status"
            ><el-option
              v-for="(label, value) in statusLabels"
              :key="value"
              :label="label"
              :value="Number(value)" /></el-select></el-form-item
        ><el-form-item :label="t('businessLabels.grade')"
          ><el-input-number
            v-model="recordForm.gradeLevel"
            :min="1"
            :max="4"
            :placeholder="
              t('batchBusiness.leaveBlankToCalculateAutomatically')
            "
        /></el-form-item>
      </div>
      <div v-if="studentInfo" class="student-info">
        <UserFilled />
        <div>
          <b>{{ studentInfo.name }}</b
          ><span
            >{{ studentInfo.studentNumber }} · {{ studentInfo.collegeName }} ·
            {{ studentInfo.className }} ·
            {{ genderLabel(studentInfo.gender) }}</span
          >
        </div>
      </div>
      <template v-if="recordForm.status === 1"
        ><div class="form-section-title">
          <span>{{ t("batchBusiness.bodyMeasurementsAndFunction") }}</span
          ><small>{{
            t(
              "fitnessTemplate.bmiAndAllComponentScoresAreCalculatedAutomatically",
            )
          }}</small>
        </div>
        <div class="form-grid three">
          <el-form-item :label="t('fitnessTemplate.heightCm')" required
            ><el-input-number
              v-model="recordForm.heightCm"
              :min="80"
              :max="250"
              :precision="1" /></el-form-item
          ><el-form-item :label="t('fitnessTemplate.weightKg')" required
            ><el-input-number
              v-model="recordForm.weightKg"
              :min="20"
              :max="300"
              :precision="1" /></el-form-item
          ><el-form-item
            :label="t('fitnessTemplate.vitalCapacityMl')"
            required
            ><el-input-number
              v-model="recordForm.vitalCapacityMl"
              :min="100"
              :max="10000"
          /></el-form-item>
        </div>
        <div class="form-section-title">
          <span>{{ t("batchBusiness.physicalPerformance") }}</span
          ><small>{{
            t(
              "fitnessTemplate.enterEnduranceTimeInTotalSecondsForExample342Is222",
            )
          }}</small>
        </div>
        <div class="form-grid">
          <el-form-item
            :label="t('fitnessTemplate.message50MSprintSeconds')"
            required
            ><el-input-number
              v-model="recordForm.sprint50MSeconds"
              :min="4"
              :max="30"
              :precision="1" /></el-form-item
          ><el-form-item :label="t('fitnessTemplate.sitAndReachCm')" required
            ><el-input-number
              v-model="recordForm.sitAndReachCm"
              :min="-40"
              :max="60"
              :precision="1" /></el-form-item
          ><el-form-item
            :label="t('fitnessTemplate.standingLongJumpCm')"
            required
            ><el-input-number
              v-model="recordForm.standingLongJumpCm"
              :min="50"
              :max="400" /></el-form-item
          ><el-form-item
            :label="
              genderCode(studentInfo?.gender) === 2
                ? t('fitnessTemplate.oneMinuteSitUpsRepetitions')
                : t('fitnessTemplate.pullUpsRepetitions')
            "
            required
            ><el-input-number
              v-model="recordForm.strengthCount"
              :min="0"
              :max="200" /></el-form-item
          ><el-form-item
            :label="
              genderCode(studentInfo?.gender) === 2
                ? t('fitnessTemplate.message800MRunTotalSeconds')
                : t('fitnessTemplate.message1000MRunTotalSeconds')
            "
            required
            ><el-input-number
              v-model="recordForm.enduranceRunSeconds"
              :min="120"
              :max="1200"
          /></el-form-item></div></template
      ><el-form-item
        v-else
        :label="t('batchBusiness.reasonForSpecialStatus')"
        :required="[3, 4].includes(recordForm.status)"
        ><el-input
          v-model="recordForm.specialReason"
          type="textarea"
          :rows="3"
          :placeholder="
            t('batchBusiness.explainTheAbsenceDeferralOrExemption')
          "
          maxlength="500"
          show-word-limit /></el-form-item
      ><el-form-item :label="t('batchBusiness.internalNotes')"
        ><el-input
          v-model="recordForm.notes"
          :placeholder="t('batchBusiness.optionallyEnterReviewDetails')"
          maxlength="500"
          show-word-limit /></el-form-item></el-form
    ><template #footer
      ><el-button @click="recordDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" :loading="saving" @click="saveRecord">{{
        recordForm.status === 1
          ? t("fitnessTemplate.saveAndScore")
          : t("fitnessTemplate.saveSpecialStatus")
      }}</el-button></template
    ></el-dialog
  >
</template>

<style scoped>
.student-info {
  display: flex;
  gap: 11px;
  margin-bottom: 19px;
  padding: 12px 14px;
  border-radius: var(--radius-card);
  background: #eef8f6;
}
.student-info svg {
  width: 22px;
}
.student-info b,
.student-info span {
  display: block;
}
.student-info span {
  font-size: 12px;
}
.form-section-title {
  display: flex;
  justify-content: space-between;
  margin: 4px 0 12px;
  padding-bottom: 7px;
  border-bottom: 1px solid var(--line);
}
.form-section-title small {
  color: var(--muted);
}
</style>

<style scoped src="../formGrid.css"></style>
