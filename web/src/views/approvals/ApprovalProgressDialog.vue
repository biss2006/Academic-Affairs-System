<script setup lang="ts">
import { onBeforeUnmount, ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import { getDisplayLocale } from "../../i18n";
import http, { apiErrorMessage } from "../../api/http";
import { downloadApiFile } from "../../api/excel";
import RecordAttachmentList from "../../components/RecordAttachmentList.vue";

interface Progress {
  steps: { kind: string; time: string; comment?: string | null }[];
  historyIncomplete?: boolean;
}

defineProps<{
  approvalLabel: (type: string) => string;
  progressLabel: (kind: string) => string;
}>();
const { t } = useI18n();
const progressDialog = ref(false);
const progressSteps = ref<Progress["steps"]>([]);
const progressType = ref("");
const progressId = ref("");
const progressIncomplete = ref(false);
const downloading = ref(false);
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
    :title="`${approvalLabel(progressType)} · ${t('approvalProgress.title')}`"
    width="min(520px, 95vw)"
  >
    <el-alert
      v-if="progressIncomplete"
      :title="t('approvalProgress.incomplete')"
      type="info"
      :closable="false"
      show-icon
    />
    <el-alert
      v-if="progressType === 'TeacherCourseApplication'"
      :title="t('approvalTeacherCurrentCycle')"
      type="info"
      :closable="false"
      show-icon
    />
    <el-alert
      v-if="
        [
          'GradeSheet',
          'GradeSubmissionBatch',
          'ExperimentGradeSheet',
          'AssessmentDeclaration',
        ].includes(progressType)
      "
      :title="t('approvalCurrentCycleOnly')"
      type="info"
      :closable="false"
      show-icon
    />
    <ol class="approval-progress">
      <li v-for="(step, index) in progressSteps" :key="index">
        <strong>{{ progressLabel(step.kind) }}</strong>
        <time>{{
          new Date(step.time).toLocaleString(getDisplayLocale())
        }}</time>
        <p v-if="step.comment">{{ step.comment }}</p>
      </li>
    </ol>
    <RecordAttachmentList v-if="progressDialog && ['CourseExemption', 'DeferredExam', 'AssessmentDeclaration'].includes(progressType)" :key="`${progressType}-${progressId}`" :endpoint="`/approval-attachments/${progressType}/${progressId}`" show-title />
    <template #footer>
      <el-button v-if="['CourseExemption', 'DeferredExam', 'CourseSubstitution', 'StudentStatusChange', 'DormitoryApplication', 'AssessmentDeclaration', 'GradeModification', 'CourseAdjustment', 'TeacherCourseApplication', 'GradeSheet', 'GradeSubmissionBatch', 'ExperimentGradeSheet'].includes(progressType)" :loading="downloading" @click="downloadApprovalForm">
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
