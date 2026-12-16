<script setup lang="ts">
import { ref, watch } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../api/http";
import { getDisplayLocale } from "../../i18n";

interface AuditItem {
  id: string;
  type: string;
  secondaryId?: string | null;
  title: string;
  time: string;
  status: string;
}

interface AuditDetail {
  description?: string | null;
  events: { time: string; actorId: string; actorName?: string; stage?: string; action: string; comment?: string }[];
  progress?: { historyIncomplete: boolean; steps: { time: string; kind: string; comment?: string }[] };
}

const props = defineProps<{
  auditTypes: string[];
  approvalCountLabel: (type: string) => string;
  progressLabel: (kind: string) => string;
}>();
const { t, te, locale } = useI18n();
let listVersion = 0;
let detailVersion = 0;
const auditDialog = ref(false);
const auditDetailDialog = ref(false);
const auditType = ref('CourseExemption');
const auditPage = ref(1);
const auditTotal = ref(0);
const auditRows = ref<AuditItem[]>([]);
const auditLoading = ref(false);
const auditDetail = ref<AuditDetail | null>(null);
const auditTitle = ref('');
async function loadAudit() {
  const version = ++listVersion;
  detailVersion++;
  auditRows.value = [];
  auditDetailDialog.value = false;
  auditLoading.value = true;
  try {
    const { data } = await http.get('/approvals/audit', { params: { type: auditType.value, page: auditPage.value, pageSize: 20 } });
    if (version !== listVersion) return;
    auditRows.value = data.items;
    auditTotal.value = data.total;
  } catch (e) { if (version === listVersion) { auditTotal.value = 0; ElMessage.error(apiErrorMessage(e)); } }
  finally { if (version === listVersion) auditLoading.value = false; }
}

async function openAudit() {
  auditPage.value = 1;
  if (!props.auditTypes.includes(auditType.value)) auditType.value = props.auditTypes[0] ?? '';
  auditDialog.value = true;
  await loadAudit();
}

async function openAuditDetail(item: AuditItem) {
  const version = ++detailVersion;
  try {
    const { data } = await http.get(`/approvals/audit/${item.type}/${item.id}`, { params: { secondaryId: item.secondaryId || undefined } });
    if (version !== detailVersion || !auditDialog.value) return;
    auditTitle.value = item.title;
    auditDetail.value = data;
    auditDetailDialog.value = true;
  } catch (e) { if (version === detailVersion) ElMessage.error(apiErrorMessage(e)); }
}

function auditStatus(value: string) {
  const key = `approvalCenter.audit.statuses.${value}`;
  return te(key) ? t(key) : value;
}

function auditTime(value: string) {
  const utc = /(?:Z|[+-]\d{2}:\d{2})$/i.test(value) ? value : `${value}Z`;
  return new Date(utc).toLocaleString(getDisplayLocale());
}

watch(locale, () => { if (auditDialog.value) void loadAudit(); });
watch(auditDialog, visible => {
  if (!visible) {
    listVersion++;
    detailVersion++;
    auditDetailDialog.value = false;
  }
});
defineExpose({ openAudit });
</script>

<template>
  <el-dialog v-model="auditDialog" :title="t('approvalCenter.audit.title')" width="min(1000px, 95vw)">
    <p>{{ t('approvalCenter.audit.hint') }}</p>
    <el-select v-model="auditType" @change="auditPage = 1; loadAudit()">
      <el-option v-for="type in auditTypes" :key="type" :value="type" :label="approvalCountLabel(type)" />
    </el-select>
    <el-table v-loading="auditLoading" :data="auditRows">
      <el-table-column prop="title" :label="t('approvalCenter.audit.item')" min-width="220" />
      <el-table-column :label="t('approvalCenter.audit.currentStatus')" min-width="150"><template #default="{ row }">{{ auditStatus(row.status) }}</template></el-table-column>
      <el-table-column :label="t('approvalCenter.audit.applicationTime')" min-width="180"><template #default="{ row }">{{ auditTime(row.time) }}</template></el-table-column>
      <el-table-column :label="t('approvalCenter.action')" width="90"><template #default="{ $index }"><el-button link type="primary" @click="openAuditDetail(auditRows[$index])">{{ t('approvalCenter.audit.view') }}</el-button></template></el-table-column>
    </el-table>
    <el-pagination v-if="auditTotal > 20" v-model:current-page="auditPage" layout="prev, pager, next" :page-size="20" :total="auditTotal" @current-change="loadAudit" />
  </el-dialog>
  <el-dialog v-model="auditDetailDialog" :title="auditTitle" width="min(800px, 95vw)">
    <el-alert :closable="false" type="info" show-icon :title="t('approvalCenter.audit.historyHint')" />
    <p v-if="auditDetail?.description"><strong>{{ t('approvalCenter.audit.applicationDetails') }}</strong>{{ auditDetail.description }}</p>
    <h4>{{ t('approvalCenter.audit.reviewEvents') }}</h4>
    <el-table :data="auditDetail?.events ?? []">
      <el-table-column :label="t('approvalCenter.audit.time')" min-width="180"><template #default="{ row }">{{ auditTime(row.time) }}</template></el-table-column>
      <el-table-column :label="t('approvalCenter.audit.reviewer')" min-width="120"><template #default="{ row }">{{ row.actorName || row.actorId }}</template></el-table-column>
      <el-table-column :label="t('approvalCenter.audit.stage')" min-width="100"><template #default="{ row }">{{ row.stage ? auditStatus(row.stage) : '—' }}</template></el-table-column>
      <el-table-column :label="t('approvalCenter.audit.decision')" min-width="100"><template #default="{ row }">{{ auditStatus(row.action) }}</template></el-table-column>
      <el-table-column prop="comment" :label="t('approvalCenter.audit.comment')" min-width="180" />
    </el-table>
    <template v-if="auditDetail?.progress">
      <h4>{{ t('approvalCenter.audit.workflowInfo') }}</h4>
      <p v-if="auditDetail.progress.historyIncomplete">{{ t('approvalCenter.audit.incompleteWorkflow') }}</p>
      <ul><li v-for="(step, index) in auditDetail.progress.steps" :key="index">{{ progressLabel(step.kind) }} · {{ auditTime(step.time) }} <span v-if="step.comment"> · {{ step.comment }}</span></li></ul>
    </template>
  </el-dialog>
</template>
