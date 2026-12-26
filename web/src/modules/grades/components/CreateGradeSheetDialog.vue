<script setup lang="ts">
import { computed, reactive, ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import { Delete, Plus } from "@element-plus/icons-vue";
import { createGradeSheet } from "../api/sheets";
import type { GradeWeights } from "../types/grades";

const props = defineProps<{
  task: { id: string; gradeEvaluationMethod?: string } | null;
  evaluationMethodLabels: Record<string, string>;
  busy: boolean;
  run: (action: () => Promise<void>) => Promise<boolean>;
  refresh: () => Promise<void>;
}>();
const { t } = useI18n();
const createDialog = ref(false);
const createForm = reactive<GradeWeights>({ regularWeight: 30, finalWeight: 70, items: [] });
const newItemName = ref("");
const newItemWeight = ref(0);
const presetItems = ["lab", "internship", "courseDesign", "homework", "participation", "midterm"] as const;
const itemsWeight = computed(() =>
  createForm.items.reduce((sum, item) => sum + item.weight, 0),
);
const weightSum = computed(
  () => createForm.regularWeight + createForm.finalWeight + itemsWeight.value,
);
function addItem() {
  const name = newItemName.value.trim() || t('businessDefaults.grades.customItem');
  if (createForm.items.some((item) => item.name === name)) {
    ElMessage.warning(t("gradesScript.itemNamesMustBeUnique"));
    return;
  }
  createForm.items.push({ name, weight: newItemWeight.value || 0 });
  newItemName.value = "";
  newItemWeight.value = 0;
}

function addPresetItem(name: string) {
  if (createForm.items.some((item) => item.name === name)) {
    ElMessage.warning(t("gradesScript.thisItemAlreadyExists"));
    return;
  }
  createForm.items.push({ name, weight: 0 });
}

function removeItem(index: number) {
  createForm.items.splice(index, 1);
}

function openCreate() {
  createForm.regularWeight = 30;
  createForm.finalWeight = 70;
  createForm.items = [];
  newItemName.value = "";
  newItemWeight.value = 0;
  createDialog.value = true;
}

async function createSheet() {
  if (weightSum.value !== 100) {
    ElMessage.warning(t("gradesScript.weights", { weight: weightSum.value }));
    return;
  }
  if (!props.task) return;
  await createGradeSheet(props.task.id, createForm);
  createDialog.value = false;
  ElMessage.success(t("gradesScript.gradeSheetCreated"));
  await props.refresh();
}

defineExpose({ open: openCreate });
</script>

<template>
  <el-dialog
    v-model="createDialog"
    :title="t('workflowBatch.createGradeSheet2')"
    width="620px"
  >
    <el-alert
      :title="
        t('gradesTemplate.thisCourseUsesMethod', {
          method:
            evaluationMethodLabels[
              task?.gradeEvaluationMethod ?? 'Percentage'
            ],
        })
      "
      :description="
        task?.gradeEvaluationMethod === 'LetterGrade'
          ? t('gradesTemplate.aDPassAndEFailsABCDECountAs43210GPAPoints')
          : task?.gradeEvaluationMethod === 'PassFail'
            ? t('gradesTemplate.passFailCoursesAreExcludedFromGPA')
            : t('gradesTemplate.gpaIsCalculatedFromThePercentageScore')
      "
      type="success"
      :closable="false"
      style="margin-bottom: 12px"
    />
    <el-alert
      :title="
        t(
          'gradesTemplate.courseworkFinalExamAndAllComponentWeightsMustTotal100',
        )
      "
      type="info"
      :closable="false"
    />
    <el-form label-position="top" class="grade-weight-form">
      <div class="form-grid three">
        <el-form-item :label="t('workflowBatch.coursework')">
          <el-input-number
            v-model="createForm.regularWeight"
            :min="0"
            :max="100"
          />
        </el-form-item>
        <el-form-item :label="t('workflowBatch.finalExam')">
          <el-input-number
            v-model="createForm.finalWeight"
            :min="0"
            :max="100"
          />
        </el-form-item>
        <el-form-item :label="t('workflowBatch.currentTotal')">
          <div class="weight-sum" :class="{ invalid: weightSum !== 100 }">
            <b>{{ weightSum }}%</b>
            <span v-if="weightSum !== 100">{{
              t("workflowBatch.mustTotal100")
            }}</span>
            <span v-else class="valid">✓</span>
          </div>
        </el-form-item>
      </div>

      <el-divider>{{
        t("workflowBatch.gradeComponentsLabsInternshipsCourseProjectsEtc")
      }}</el-divider>

      <div class="preset-items">
        <span>{{ t("workflowBatch.quickAdd") }}</span>
        <el-button
          v-for="key in presetItems"
          :key="key"
          size="small"
          @click="addPresetItem(t(`gradesScript.presets.${key}`))"
          >{{ t(`gradesScript.presets.${key}`) }}</el-button
        >
      </div>

      <div v-if="createForm.items.length" class="item-list">
        <div
          v-for="(item, index) in createForm.items"
          :key="index"
          class="item-row"
        >
          <span>{{ item.name }}</span>
          <el-input-number
            v-model="item.weight"
            :min="0"
            :max="100"
            size="small"
          />
          <span>%</span>
          <el-button
            :icon="Delete"
            link
            type="danger"
            @click="removeItem(index)"
          />
        </div>
      </div>

      <div class="add-item-row">
        <el-input
          v-model="newItemName"
          :placeholder="t('workflowBatch.customName')"
          size="small"
          style="width: 160px"
        />
        <el-input-number
          v-model="newItemWeight"
          :min="0"
          :max="100"
          size="small"
        />
        <span>%</span>
        <el-button size="small" :icon="Plus" @click="addItem">{{
          t("repairManagement.add")
        }}</el-button>
      </div>
    </el-form>
    <template #footer>
      <el-button @click="createDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        :disabled="weightSum !== 100"
        :loading="busy"
        @click="run(createSheet)"
        >{{ t("workflowBatch.createGradeSheet3") }}</el-button
      >
    </template>
  </el-dialog>
</template>

<style scoped>
.grade-weight-form {
  margin-top: 16px;
}
.weight-sum {
  display: flex;
  align-items: baseline;
  gap: 8px;
  padding: 12px;
  border-radius: var(--radius-sm);
  background: var(--surface-muted);
}
.weight-sum b {
  font:
    700 22px/1 Consolas,
    monospace;
  color: var(--indigo);
}
.weight-sum.invalid b {
  color: #b34e48;
}
.weight-sum span {
  font-size: 11px;
  color: var(--muted);
}
.weight-sum .valid {
  color: #2d8975;
  font-weight: 700;
}
.preset-items {
  display: flex;
  align-items: center;
  gap: 6px;
  flex-wrap: wrap;
  margin-bottom: 12px;
}
.preset-items > span {
  font-size: 11px;
  color: var(--muted);
}
.item-list {
  display: grid;
  gap: 6px;
  margin-bottom: 12px;
}
.item-row {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 6px 10px;
  background: #eef5f0;
  border-radius: var(--radius-xs);
}
.item-row > span:first-child {
  flex: 1;
  font-size: 13px;
  font-weight: 650;
}
.add-item-row {
  display: flex;
  align-items: center;
  gap: 8px;
}
</style>
