<script setup lang="ts">
import { useI18n } from "vue-i18n";
import type { GradeReview, RegisterAction, OperationalSheet } from "../types/operations";
import { Search, Download } from "@element-plus/icons-vue";

const { t } = useI18n();
const props = defineProps<{
  detail: OperationalSheet;
  review: GradeReview;
  withGradeRegister: RegisterAction;
  canExportGrades: boolean;
  registerBusy: boolean;
  missingRequiredOnly: boolean;
  recordPage: number;
}>();
const emit = defineEmits<{ search: []; export: []; toggleMissing: [] }>();
const recordKeyword = defineModel<string>({ required: true });
const { selectedGradeRecords, openPartialSubmit, submitSelectedStudentsForReview } = props.review;
</script>

<template>
  <section class="grade-record-toolbar">
    <el-input
      v-model="recordKeyword"
      clearable
      :prefix-icon="Search"
      :placeholder="
        t(
          'gradesTemplate.searchNameStudentNumberOrAdministrativeClass',
        )
      "
      @keyup.enter="emit('search')"
      @clear="emit('search')"
    />
    <el-button :icon="Search" @click="emit('search')">{{
      t("workflowBatch.findStudents")
    }}</el-button>
    <el-button
      v-if="canExportGrades"
      :icon="Download"
      :disabled="registerBusy"
      @click="emit('export')"
    >{{ t("gradesScript.exportGrades") }}</el-button>
    <el-button
      v-if="detail.canEdit || missingRequiredOnly"
      :aria-pressed="missingRequiredOnly"
      :type="missingRequiredOnly ? 'warning' : 'default'"
      @click="emit('toggleMissing')"
    >{{ t("gradesTemplate.onlyMissingRequired") }}</el-button>
    <el-button
      v-if="detail.canEdit"
      plain
      :disabled="!selectedGradeRecords.length"
      @click="openPartialSubmit"
      >{{
        t("gradesTemplate.submitSelectedComponentsCount", {
          count: selectedGradeRecords.length,
        })
      }}</el-button
    >
    <el-button
      v-if="detail.canEdit"
      type="primary"
      :disabled="!selectedGradeRecords.length"
      @click="withGradeRegister(submitSelectedStudentsForReview)"
      >{{
        t("workflowBatch.submitSelectedStudentsForReview")
      }}</el-button
    >
    <span>{{
      t("gradesTemplate.recordSearchResults", {
        count: detail.recordTotal,
        page: recordPage,
      })
    }}</span>
  </section>
</template>

<style scoped>
.grade-record-toolbar {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
  padding: 12px 16px;
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.grade-record-toolbar .el-input {
  width: min(300px, 100%);
}
.grade-record-toolbar > span {
  margin-left: auto;
  color: var(--muted);
  font-size: 11px;
}
@media (max-width: 760px) {
  .grade-record-toolbar > span {
    width: 100%;
    margin-left: 0;
  }
}
</style>
