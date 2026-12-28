<script setup lang="ts">
import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";
import http, { apiErrorMessage } from "../../../api/http";
import { reactive, ref } from "vue";

const { t } = useI18n();
const ready = ref(false);
const scheduleDialogVisible = ref(false);
const scheduleLoading = ref(false);
const scheduleSaving = ref(false);
const schedule = reactive({
  isEnabled: true,
  intervalMinutes: 5,
  batchSize: 100,
  lastRunAt: null as string | null,
  nextRunAt: null as string | null,
});
async function open() {
  if (scheduleLoading.value || scheduleSaving.value) return;
  ready.value = false;
  scheduleDialogVisible.value = true;
  scheduleLoading.value = true;
  try {
    const data = (await http.get("/grade-analytics/refresh-schedule")).data;
    schedule.isEnabled = data.isEnabled;
    schedule.intervalMinutes = Math.max(
      1,
      Math.round(data.intervalSeconds / 60),
    );
    schedule.batchSize = data.batchSize;
    schedule.lastRunAt = data.lastRunAt;
    schedule.nextRunAt = data.nextRunAt;
    ready.value = true;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    scheduleLoading.value = false;
  }
}

async function saveScheduleSettings() {
  if (!ready.value || scheduleSaving.value) return;
  scheduleSaving.value = true;
  try {
    await http.put("/grade-analytics/refresh-schedule", {
      isEnabled: schedule.isEnabled,
      intervalSeconds: schedule.intervalMinutes * 60,
      batchSize: schedule.batchSize,
    });
    ElMessage.success(
      t(
        "gradeAnalyticsScript.scheduledRefreshSettingsForGradeStatisticsAndAcademicOverviewSaved",
      ),
    );
    scheduleDialogVisible.value = false;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    scheduleSaving.value = false;
  }
}

defineExpose({ open });
</script>

<template>
  <el-dialog
    v-model="scheduleDialogVisible"
    :title="
      t('workflowBatch.scheduledGradeStatisticsAndAcademicOverviewRefresh')
    "
    width="520px"
  >
    <el-form v-loading="scheduleLoading" label-width="130px">
      <el-form-item :label="t('workflowBatch.enableScheduledRefresh')">
        <el-switch v-model="schedule.isEnabled" />
      </el-form-item>
      <el-form-item :label="t('workflowBatch.refreshInterval')">
        <el-input-number
          v-model="schedule.intervalMinutes"
          :min="1"
          :max="1440"
          :disabled="!schedule.isEnabled"
        />
        <span class="schedule-unit">{{ t("workflowBatch.minutes") }}</span>
      </el-form-item>
      <el-form-item :label="t('workflowBatch.maximumPerRun')">
        <el-input-number
          v-model="schedule.batchSize"
          :min="1"
          :max="5000"
          :step="50"
          :disabled="!schedule.isEnabled"
        />
        <span class="schedule-unit">{{
          t("workflowBatch.courseTermsAlsoRefreshesAcademicOverview")
        }}</span>
      </el-form-item>
      <el-form-item :label="t('baseData.operationalStatus')">
        <div class="schedule-status">
          <span>{{
            t("gradeAnalysisTemplate.lastScanValue", {
              value: schedule.lastRunAt
                ? new Date(schedule.lastRunAt).toLocaleString(
                    getDisplayLocale(),
                  )
                : t("gradeAnalysisTemplate.neverRun"),
            })
          }}</span>
          <span v-if="schedule.isEnabled">{{
            t("gradeAnalysisTemplate.nextScanValue", {
              value: schedule.nextRunAt
                ? new Date(schedule.nextRunAt).toLocaleString(
                    getDisplayLocale(),
                  )
                : t("gradeAnalysisTemplate.willRunShortlyAfterBeingEnabled"),
            })
          }}</span>
        </div>
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="scheduleDialogVisible = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        :disabled="!ready" :loading="scheduleSaving"
        @click="saveScheduleSettings"
        >{{ t("workflowBatch.saveSettings") }}</el-button
      >
    </template>
  </el-dialog>
</template>

<style scoped>
.schedule-unit {
  margin-left: 10px;
  color: var(--muted);
  font-size: 12px;
}
.schedule-status {
  display: grid;
  gap: 3px;
  color: var(--muted);
  font-size: 12px;
}
</style>
