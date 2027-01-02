<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import { getDisplayLocale } from "../../../i18n";
import http, { apiErrorMessage } from "../../../api/http";
import { downloadApiFile } from "../../../api/excel";
import RecordAttachmentList from "../../../components/RecordAttachmentList.vue";

import { approvalDefinition, useApprovalLabels } from "../approvalRegistry";

import type { Progress } from "../api/approvalQueries";

const { approvalCountLabel, progressLabel } = useApprovalLabels();
const { t } = useI18n();
const progressDialog = ref(false);
const progressSteps = ref<Progress["steps"]>([]);
const progressType = ref("");
const definition = computed(() => approvalDefinition(progressType.value));
const progressId = ref("");
const progressIncomplete = ref(false);
const downloading = ref(false);
const reminder = ref<Progress["reminder"]>();
const sending = ref(false);

function beijing(value: string) {
  return new Date(value).toLocaleString(getDisplayLocale(), { timeZone: "Asia/Shanghai" });
}

async function remind() {
  if (!reminder.value?.canSend || sending.value) return;
  sending.value = true;
  const current = request;
  const type = progressType.value;
  const id = progressId.value;
  try {
    await http.post(`/approvals/progress/${encodeURIComponent(type)}/${encodeURIComponent(id)}/remind`);
    ElMessage.success(t("approvalReminder.sent"));
    if (current === request && progressDialog.value) {
      reminder.value = null;
      await open(type, id);
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    sending.value = false;
  }
}
let request: AbortController | undefined;

async function open(type: string, id: string) {
  request?.abort();
  const current = new AbortController();
  request = current;
  try {
    const { data } = await http.get<Progress>(
      `/approvals/progress/${encodeURIComponent(type)}/${encodeURIComponent(id)}`,
      { signal: current.signal },
    );
    if (current.signal.aborted) return;
    progressType.value = type;
    progressId.value = id;
    progressSteps.value = data.steps;
    reminder.value = data.reminder;
    progressIncomplete.value = data.historyIncomplete ?? false;
    progressDialog.value = true;
  } catch (error) {
    if (!current.signal.aborted) ElMessage.error(apiErrorMessage(error));
  }
}

async function downloadApprovalForm() {
  if (downloading.value) return;
  downloading.value = true;
  try {
    await downloadApiFile(
      `/approvals/forms/${progressType.value}/${encodeURIComponent(progressId.value)}.docx`,
      t("approvalCenter.downloadWordForm") + ".docx",
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    downloading.value = false;
  }
}

onBeforeUnmount(() => request?.abort());
defineExpose({ open });
</script>

<template>
  <el-dialog
    v-model="progressDialog"
    :title="`${approvalCountLabel(progressType)} · ${t('approvalProgress.title')}`"
    width="min(520px, 95vw)"
    @close="request?.abort()"
  >
    <el-alert
      v-if="progressIncomplete"
      :title="t('approvalProgress.incomplete')"
      type="info"
      :closable="false"
      show-icon
    />
    <el-alert
      v-if="definition?.cycle === 'teacher'"
      :title="t('approvalTeacherCurrentCycle')"
      type="info"
      :closable="false"
      show-icon
    />
    <el-alert
      v-if="definition?.cycle === 'current'"
      :title="t('approvalCurrentCycleOnly')"
      type="info"
      :closable="false"
      show-icon
    />
    <div v-if="reminder">
      <p>{{ t(reminder.canSend || reminder.lastSentUtc ? "approvalDeadlineOverdue" : "approvalDeadlineTarget", { time: beijing(reminder.deadlineUtc) }) }}</p>
      <p v-if="reminder.lastSentUtc">{{ t("approvalReminder.last", { time: beijing(reminder.lastSentUtc) }) }}</p>
      <p v-if="!reminder.canSend">{{ t("approvalReminder.next", { time: beijing(reminder.nextAllowedUtc) }) }}</p>
      <el-alert v-if="reminder.missingHolidayYears.length" type="warning" :closable="false"
        :title="t('approvalHolidayMissing', { years: reminder.missingHolidayYears.join(', ') })" />
      <el-button v-if="reminder.canSend" type="primary" :loading="sending" @click="remind">
        {{ t("approvalReminder.send") }}
      </el-button>
      <el-button v-else link type="primary" @click="open(progressType, progressId)">{{ t("businessLabels.refresh") }}</el-button>
    </div>
    <ol class="approval-progress">
      <li v-for="(step, index) in progressSteps" :key="index">
        <strong>{{ progressLabel(step.kind) }}</strong>
        <time>{{
          new Date(step.time).toLocaleString(getDisplayLocale())
        }}</time>
        <p v-if="step.comment">{{ step.comment }}</p>
      </li>
    </ol>
    <RecordAttachmentList v-if="progressDialog && definition?.attachments" :key="`${progressType}-${progressId}`" :endpoint="`/approval-attachments/${progressType}/${progressId}`" show-title />
    <template #footer>
      <el-button v-if="definition?.progress === 'form'" :loading="downloading" @click="downloadApprovalForm">
        {{ t('approvalCenter.downloadWordForm') }}
      </el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.approval-progress {
  display: grid;
  gap: 18px;
  padding-left: 24px;
}
.approval-progress li {
  padding-left: 4px;
}
.approval-progress time {
  display: block;
  margin-top: 4px;
  color: var(--muted);
  font-size: 12px;
}
.approval-progress p {
  margin: 6px 0 0;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}
</style>
