<script setup lang="ts">
import { ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";

import { useApprovalLabels } from "../approvalRegistry";

const { t } = useI18n();
const { approvalCountLabel } = useApprovalLabels();
const workflowDialog = ref(false);
const archiveSettingsDialog = ref(false);
const applicationWindowsDialog = ref(false);
const applicationWindows = ref<{ type: string; startsAt: Date | null; endsAt: Date | null }[]>([]);
const applicationWindowSaving = ref('');
const archiveSettings = ref<{ type: string; departmentsText: string }[]>([]);
const archiveSaving = ref("");
const workflowSettings = ref<{ type: string; reviewerRole: string }[]>([]);
const workflowSaving = ref("");
const attachmentSettingsDialog = ref(false);
const attachmentPolicies = ref<{ approvalType: string; allowedExtensions: string; maxFileBytes: number; maxFileCount: number }[]>([]);
const attachmentPolicySaving = ref("");
const attachmentStorage = ref({ provider: 'Local', s3Configured: false });
const attachmentStorageSaving = ref(false);
async function openWorkflowSettings() {
  try {
    workflowSettings.value = (
      await http.get("/approvals/workflow-settings")
    ).data;
    workflowDialog.value = true;
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}

async function openArchiveSettings() {
  try {
    const { data } = await http.get('/approval-archive-settings');
    archiveSettings.value = data.map((item: { type: string; departments: string[] }) => ({ type: item.type, departmentsText: item.departments.join('、') }));
    archiveSettingsDialog.value = true;
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
}

async function openApplicationWindows() {
  try {
    const { data } = await http.get('/approval-application-windows');
    applicationWindows.value = data.map((item: { type: string; startsAt: string | null; endsAt: string | null }) => ({
      type: item.type, startsAt: item.startsAt ? new Date(item.startsAt) : null, endsAt: item.endsAt ? new Date(item.endsAt) : null,
    }));
    applicationWindowsDialog.value = true;
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
}

async function saveApplicationWindow(item: (typeof applicationWindows.value)[number]) {
  if (item.startsAt && item.endsAt && item.startsAt >= item.endsAt) {
    ElMessage.error(t('approvalCenter.applicationWindows.invalidRange'));
    return;
  }
  if (applicationWindowSaving.value) return;
  applicationWindowSaving.value = item.type;
  try {
    await http.put(`/approval-application-windows/${item.type}`, { startsAt: item.startsAt?.toISOString() ?? null, endsAt: item.endsAt?.toISOString() ?? null });
    ElMessage.success(t('approvalCenter.settingsSaved'));
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
  finally { applicationWindowSaving.value = ''; }
}

async function saveArchiveSettings(item: (typeof archiveSettings.value)[number]) {
  if (archiveSaving.value) return;
  archiveSaving.value = item.type;
  try {
    const original = item.departmentsText;
    const departments = original.split(/[、,，\n]/).map(x => x.trim()).filter(Boolean);
    await http.put(`/approval-archive-settings/${item.type}`, { departments });
    if (item.departmentsText === original) item.departmentsText = [...new Set(departments)].join('、');
    ElMessage.success(t('approvalCenter.settingsSaved'));
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
  finally { archiveSaving.value = ''; }
}

async function openAttachmentSettings() {
  try {
    attachmentPolicies.value = (await http.get('/approval-attachment-policies')).data;
    attachmentStorage.value = (await http.get('/approval-attachment-storage')).data;
    attachmentSettingsDialog.value = true;
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
}

async function saveAttachmentStorage() {
  if (attachmentStorageSaving.value) return;
  attachmentStorageSaving.value = true;
  try { await http.put('/approval-attachment-storage', { provider: attachmentStorage.value.provider }); ElMessage.success(t('approvalCenter.settingsSaved')); }
  catch (e) { ElMessage.error(apiErrorMessage(e)); }
  finally { attachmentStorageSaving.value = false; }
}

async function saveAttachmentPolicy(policy: (typeof attachmentPolicies.value)[number]) {
  if (attachmentPolicySaving.value) return;
  attachmentPolicySaving.value = policy.approvalType;
  try {
    await http.put(`/approval-attachment-policies/${policy.approvalType}`, policy);
    ElMessage.success(t('approvalCenter.settingsSaved'));
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
  finally { attachmentPolicySaving.value = ''; }
}

async function saveWorkflowSetting(setting: {
  type: string;
  reviewerRole: string;
}) {
  if (workflowSaving.value) return;
  workflowSaving.value = setting.type;
  try {
    await http.put(`/approvals/workflow-settings/${setting.type}`, {
      reviewerRole: setting.reviewerRole,
    });
    ElMessage.success(t("approvalCenterExtra.settingsSaved"));
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    workflowSaving.value = "";
  }
}

defineExpose({ openWorkflowSettings, openArchiveSettings, openApplicationWindows, openAttachmentSettings });
</script>

<template>
  <el-dialog v-model="applicationWindowsDialog" :title="t('approvalCenter.applicationWindows.title')" width="min(1000px, 95vw)">
    <p>{{ t('approvalCenter.applicationWindows.hint') }}</p>
    <el-table :data="applicationWindows">
      <el-table-column :label="t('approvalCenter.approvalType')" min-width="150"><template #default="{ row }">{{ approvalCountLabel(row.type) }}</template></el-table-column>
      <el-table-column :label="t('approvalCenter.applicationWindows.start')" min-width="220"><template #default="{ row }"><el-date-picker v-model="row.startsAt" type="datetime" clearable /></template></el-table-column>
      <el-table-column :label="t('approvalCenter.applicationWindows.end')" min-width="220"><template #default="{ row }"><el-date-picker v-model="row.endsAt" type="datetime" clearable /></template></el-table-column>
      <el-table-column :label="t('approvalCenter.action')" width="90"><template #default="{ row, $index }"><el-button link type="primary" :loading="applicationWindowSaving === row.type" :disabled="!!applicationWindowSaving" @click="saveApplicationWindow(applicationWindows[$index])">{{ t('businessLabels.save') }}</el-button></template></el-table-column>
    </el-table>
  </el-dialog>
  <el-dialog v-model="archiveSettingsDialog" :title="t('approvalCenter.archive.title')" width="min(800px, 95vw)">
    <p>{{ t('approvalCenter.archive.hint') }}</p>
    <el-table :data="archiveSettings">
      <el-table-column :label="t('approvalCenter.approvalType')" min-width="150"><template #default="{ row }">{{ row.type === 'StudentLeave' ? t('approvalCenter.studentLeave') : approvalCountLabel(row.type) }}</template></el-table-column>
      <el-table-column :label="t('approvalCenter.archive.departments')" min-width="280"><template #default="{ row }"><el-input v-model="row.departmentsText" /></template></el-table-column>
      <el-table-column :label="t('approvalCenter.action')" width="90"><template #default="{ row, $index }"><el-button link type="primary" :loading="archiveSaving === row.type" :disabled="!!archiveSaving" @click="saveArchiveSettings(archiveSettings[$index])">{{ t('businessLabels.save') }}</el-button></template></el-table-column>
    </el-table>
  </el-dialog>
  <el-dialog v-model="attachmentSettingsDialog" :title="t('approvalCenter.attachments.title')" width="min(960px, 95vw)">
    <div class="workflow-setting-row">
      <strong>{{ t('approvalCenter.attachments.storage') }}</strong>
      <el-select v-model="attachmentStorage.provider">
        <el-option :label="t('approvalCenter.attachments.localStorage')" value="Local" />
        <el-option :label="t('approvalCenter.attachments.s3Storage')" value="S3" :disabled="!attachmentStorage.s3Configured" />
      </el-select>
      <el-button :loading="attachmentStorageSaving" @click="saveAttachmentStorage">{{ t('businessLabels.save') }}</el-button>
    </div>
    <p>{{ t('approvalCenter.attachments.storageHint') }}</p>
    <p>{{ t('approvalCenter.attachments.policyHint') }}</p>
    <el-table :data="attachmentPolicies">
      <el-table-column :label="t('approvalCenter.approvalType')" min-width="160"><template #default="{ row }">{{ approvalCountLabel(row.approvalType) }}</template></el-table-column>
      <el-table-column :label="t('approvalCenter.attachments.extensions')" min-width="220"><template #default="{ row }"><el-input v-model="row.allowedExtensions" /></template></el-table-column>
      <el-table-column :label="t('approvalCenter.attachments.maxBytes')" min-width="180"><template #default="{ row }"><el-input-number v-model="row.maxFileBytes" :min="1" :max="104857600" :controls="false" /></template></el-table-column>
      <el-table-column :label="t('approvalCenter.attachments.count')" min-width="140"><template #default="{ row }"><el-input-number v-model="row.maxFileCount" :min="1" :max="20" /></template></el-table-column>
      <el-table-column :label="t('approvalCenter.action')" width="90"><template #default="{ row, $index }"><el-button link type="primary" :loading="attachmentPolicySaving === row.approvalType" :disabled="!!attachmentPolicySaving" @click="saveAttachmentPolicy(attachmentPolicies[$index])">{{ t('businessLabels.save') }}</el-button></template></el-table-column>
    </el-table>
  </el-dialog>

  <el-dialog
    v-model="workflowDialog"
    :title="t('approvalCenterExtra.settings')"
    width="min(620px, 95vw)"
  >
    <p>{{ t("approvalCenterExtra.settingsHint") }}</p>
    <div
      v-for="setting in workflowSettings"
      :key="setting.type"
      class="workflow-setting-row"
    >
      <strong>{{ approvalCountLabel(setting.type) }}</strong>
      <el-select v-model="setting.reviewerRole">
        <el-option
          value="AnyManager"
          :label="t('approvalCenterExtra.anyManager')"
        />
        <el-option
          value="CollegeAdmin"
          :label="t('approvalCenterExtra.collegeReviewer')"
        />
        <el-option
          value="AcademicAdmin"
          :label="t('approvalCenterExtra.academicReviewer')"
        />
      </el-select>
      <el-button
        type="primary"
        :disabled="!!workflowSaving"
        :loading="workflowSaving === setting.type"
        @click="saveWorkflowSetting(setting)"
        >{{ t("businessLabels.save") }}</el-button
      >
    </div>
  </el-dialog>
</template>

<style scoped>
.workflow-setting-row {
  display: grid;
  grid-template-columns: 1fr 1.5fr auto;
  gap: 12px;
  align-items: center;
  margin: 12px 0;
}
</style>
