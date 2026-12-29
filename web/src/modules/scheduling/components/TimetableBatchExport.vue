<script setup lang="ts">
import { ref } from "vue";
import { ElMessage } from "element-plus";
import { useI18n } from "vue-i18n";
import { apiErrorMessage } from "../../../api/http";
import { downloadApiPostFile } from "../../../api/excel";

interface Resource {
  id: string;
  name: string;
  teacherNumber?: string;
  buildingName?: string;
  code?: string;
}

const { t } = useI18n();
const { resourceType, batchResources, termId, planId, termName } = defineProps<{
  resourceType: "Class" | "Teacher" | "Classroom";
  batchResources: Resource[];
  termId: string;
  termName: string;
  planId: string;
}>();
const maxResources = 100;
const batchExporting = ref(false);
const batchResourceIds = ref<string[]>([]);

function resourceLabel(item: Resource) {
  if (resourceType === "Teacher")
    return `${item.teacherNumber} · ${item.name}`;
  if (resourceType === "Classroom")
    return `${item.buildingName} · ${item.name}`;
  return `${item.code} · ${item.name}`;
}

function selectFilteredResources() {
  if (batchResources.length > maxResources) {
    ElMessage.warning(
      t("timetableScript.youCanExportUpTo100ItemsAtOnceNarrowYourFilters"),
    );
    return;
  }
  batchResourceIds.value = batchResources.map((item: Resource) => item.id);
}

function batchExportPayload() {
  if (!batchResourceIds.value.length) {
    ElMessage.warning(
      t("timetableScript.selectTimetablesFromTheFilteredResultsToExport"),
    );
    return null;
  }
  return {
    resourceType,
    resourceIds: [...batchResourceIds.value],
    academicTermId: termId,
    schedulePlanId: planId || undefined,
  };
}


async function exportBatch(format: "xlsx" | "pdf") {
  if (batchExporting.value) return;
  const payload = batchExportPayload();
  if (!payload) return;
  batchExporting.value = true;
  try {
    await downloadApiPostFile(
      `/timetables/management/export/batch.${format}`,
      payload,
      format === "pdf"
        ? t("timetableScript.batchPdf", { term: termName })
        : t("timetableScript.batchExcel", { term: termName }),
    );
  } catch (error) {
    const message = apiErrorMessage(error);
    ElMessage.error(format === "pdf" ? t("timetableScript.pdfError", { error: message }) : message);
  } finally {
    batchExporting.value = false;
  }
}
</script>

<template>
  <div class="batch-export-panel">
    <div class="batch-export-heading">
      <strong>{{ t("attendanceBatch.batchExport") }}</strong>
      <span>{{
        t("attendanceBatch.selectUpTo100ItemsFromTheCurrentResults")
      }}</span>
    </div>
    <el-select
      v-model="batchResourceIds"
      multiple
      :multiple-limit="maxResources"
      filterable
      clearable
      collapse-tags
      collapse-tags-tooltip
      :placeholder="t('attendanceBatch.selectTimetablesToExport')"
    >
      <el-option
        v-for="item in batchResources"
        :key="item.id"
        :label="resourceLabel(item)"
        :value="item.id"
      />
    </el-select>
    <div class="batch-export-actions">
      <el-button size="small" @click="selectFilteredResources">{{
        t("attendanceBatch.selectAllFilteredResults")
      }}</el-button>
      <el-button
        size="small"
        :disabled="!batchResourceIds.length"
        @click="batchResourceIds = []"
        >{{ t("attendanceBatch.clear") }}</el-button
      >
      <span>{{
        t("timetableTemplate.countSelected", {
          count: batchResourceIds.length,
        })
      }}</span>
      <el-button
        size="small"
        type="primary"
        :loading="batchExporting"
        :disabled="!batchResourceIds.length"
        @click="exportBatch('xlsx')"
        >{{ t("timetableTemplate.batchExportExcel") }}</el-button
      >
      <el-button
        size="small"
        :loading="batchExporting"
        :disabled="!batchResourceIds.length"
        @click="exportBatch('pdf')"
        >{{ t("timetableTemplate.batchExportPDF") }}</el-button
      >
    </div>
  </div>
</template>

<style scoped>
.batch-export-panel {
  display: grid;
  gap: 10px;
  width: min(760px, 100%);
  margin-top: 8px;
  padding: 14px;
  border: 1px solid #d7e3ea;
  border-radius: var(--radius-card);
  background: #f8fbfc;
}
.batch-export-heading {
  display: flex;
  align-items: baseline;
  gap: 10px;
  color:var(--ink);
}
.batch-export-heading span,
.batch-export-actions span {
  color:var(--muted);
  font-size: 12px;
}
.batch-export-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}
</style>
