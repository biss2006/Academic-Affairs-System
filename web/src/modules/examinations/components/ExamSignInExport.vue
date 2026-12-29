<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed, onBeforeUnmount, reactive, ref } from "vue";
import { downloadApiFile } from "../../../api/excel";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();

const props = defineProps<{
  planId: string;
  buildings: { id: string; name: string }[];
  rooms: { id: string; buildingId: string; buildingName: string; name: string }[];
}>();
const controller = new AbortController();
const { signal } = controller;
onBeforeUnmount(() => {
  controller.abort();
  stopExportPolling();
});
const exportLoading = ref(false);
const exportJob = ref<any | null>(null);
const exportDialog = ref(false);
const exportForm = reactive({
  dateRange: [] as string[],
  buildingId: "",
  classroomId: "",
  keyword: "",
});
let exportPollTimer: ReturnType<typeof setTimeout> | null = null;
const exportJobRunning = computed(() =>
  ["Queued", "Running"].includes(exportJob.value?.status),
);
const exportClassrooms = computed(() =>
  props.rooms.filter(
    (room) =>
      !exportForm.buildingId || room.buildingId === exportForm.buildingId,
  ),
);
function openExportDialog() {
  Object.assign(exportForm, {
    dateRange: [],
    buildingId: "",
    classroomId: "",
    keyword: "",
  });
  exportDialog.value = true;
}
function changeExportBuilding() {
  if (
    !exportClassrooms.value.some(
      (room) => room.id === exportForm.classroomId,
    )
  ) {
    exportForm.classroomId = "";
  }
}
async function exportSignInSheets() {
  if (exportLoading.value || signal.aborted) return;
  exportLoading.value = true;
  try {
    const res = await http.post(
      `/exams/plans/${props.planId}/sign-in-export`,
      {
        startDate: exportForm.dateRange?.[0] || undefined,
        endDate: exportForm.dateRange?.[1] || undefined,
        buildingId: exportForm.buildingId || undefined,
        classroomId: exportForm.classroomId || undefined,
        keyword: exportForm.keyword.trim() || undefined,
      },
    );
    if (signal.aborted) return;
    exportJob.value = {
      id: res.data.jobId,
      planId: props.planId,
      status: res.data.status,
      currentStep: t("examsScript.waitingForBackgroundGeneration"),
    };
    exportDialog.value = false;
    ElMessage.success(res.data.message);
    scheduleExportPoll();
  } catch (error) {
    if (!signal.aborted) ElMessage.error(apiErrorMessage(error));
  } finally {
    exportLoading.value = false;
  }
}
function scheduleExportPoll() {
  stopExportPolling();
  exportPollTimer = setTimeout(() => pollExportJob(), 2000);
}
async function pollExportJob() {
  if (!exportJob.value?.id) return;
  const jobId = exportJob.value.id;
  try {
    const { data: job } = await http.get(`/exams/sign-in-exports/${jobId}`, { signal });
    if (signal.aborted || exportJob.value?.id !== jobId) return;
    exportJob.value = job;
    if (["Queued", "Running"].includes(job.status)) {
      scheduleExportPoll();
      return;
    }
    stopExportPolling();
    if (job.status === "Succeeded") {
      await downloadApiFile(
        `/exams/sign-in-exports/${jobId}/download`,
        job.fileName || t("examsScript.signFile"),
      );
      if (!signal.aborted && exportJob.value?.id === jobId)
        ElMessage.success(t("examsScript.examRoomSignInSheetsExported"));
    } else if (!signal.aborted && exportJob.value?.id === jobId) {
      ElMessage.error(
        job.errorMessage || t("examsScript.examRoomSignInSheetExportFailed"),
      );
    }
  } catch (error) {
    if (signal.aborted || exportJob.value?.id !== jobId) return;
    if (exportJob.value.status === "Succeeded") {
      ElMessage.error(apiErrorMessage(error));
      return;
    }
    scheduleExportPoll();
  }
}
function stopExportPolling() {
  if (exportPollTimer) {
    clearTimeout(exportPollTimer);
    exportPollTimer = null;
  }
}

defineExpose({ open: openExportDialog, exportLoading });
</script>

<template>
  <el-alert
    v-if="exportJob"
    :title="
      exportJob.status === 'Failed'
        ? t('examsTemplate.signInSheetExportFailed')
        : exportJob.status === 'Succeeded'
          ? t('examsTemplate.signInSheetExportCompleted')
          : t('examsTemplate.generatingExamSignInSheets')
    "
    :type="
      exportJob.status === 'Failed'
        ? 'error'
        : exportJob.status === 'Succeeded'
          ? 'success'
          : 'info'
    "
    :closable="false"
    show-icon
    style="margin-bottom: 16px"
  >
    <template #default>
      <p>
        {{
          exportJob.errorMessage ||
          exportJob.currentStep ||
          t("examsTemplate.waitingForTheBackgroundTask")
        }}
      </p>
      <el-progress
        v-if="exportJobRunning"
        :percentage="exportJob.status === 'Running' ? 60 : 10"
        :show-text="false"
        :stroke-width="6"
        :indeterminate="exportJob.status === 'Running'"
      />
    </template>
  </el-alert>

  <el-dialog
    v-model="exportDialog"
    :title="t('examsTemplate.exportExamSignInSheets')"
    width="680px"
  >
    <el-alert
      :title="
        t(
          'examsTemplate.combineFiltersToChooseRoomsWithNoFiltersAllSignInSheetsInTheCurrentPlanAreExported',
        )
      "
      type="info"
      :closable="false"
      show-icon
      style="margin-bottom: 18px"
    />
    <el-form label-position="top">
      <el-form-item :label="t('businessLabels.examDate')">
        <el-date-picker
          v-model="exportForm.dateRange"
          type="daterange"
          value-format="YYYY-MM-DD"
          :range-separator="t('examsTemplate.to')"
          :start-placeholder="t('businessLabels.startDate')"
          :end-placeholder="t('businessLabels.endDate')"
          clearable
        />
      </el-form-item>
      <div class="form-grid">
        <el-form-item :label="t('businessLabels.building')">
          <el-select
            v-model="exportForm.buildingId"
            clearable
            :placeholder="t('examsTemplate.allTeachingBuildings')"
            @change="changeExportBuilding"
          >
            <el-option
              v-for="x in buildings"
              :key="x.id"
              :label="x.name"
              :value="x.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('batchBusiness.examRoom')">
          <el-select
            v-model="exportForm.classroomId"
            clearable
            filterable
            :placeholder="t('examsTemplate.allExamRooms')"
          >
            <el-option
              v-for="x in exportClassrooms"
              :key="x.id"
              :label="`${x.buildingName} · ${x.name}`"
              :value="x.id"
            />
          </el-select>
        </el-form-item>
      </div>
      <el-form-item :label="t('examsTemplate.courseOrTeachingClass')">
        <el-input
          v-model="exportForm.keyword"
          clearable
          maxlength="100"
          :placeholder="
            t(
              'examsTemplate.enterCourseNameCourseNumberOrTeachingClassNumber',
            )
          "
          @keyup.enter="exportSignInSheets"
        />
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="exportDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        :loading="exportLoading"
        @click="exportSignInSheets"
      >
        {{ t("examsTemplate.startExport") }}
      </el-button>
    </template>
  </el-dialog>
</template>
