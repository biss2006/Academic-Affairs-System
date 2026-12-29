<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ref } from "vue";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import type { JobBacklog } from "../types/operations";

const props = defineProps<{
  backlog: JobBacklog;
  canManageOperations: boolean;
  formatTime: (value?: string) => string;
  loadSummary: () => Promise<void>;
}>();
const { t } = useI18n();
const recoveryBusy = ref(false);

async function recoverExpired() {
  if (recoveryBusy.value || !props.canManageOperations || !props.backlog.expiredLeases) return;
  recoveryBusy.value = true;
  try {
    await ElMessageBox.confirm(
      t("operationsBatch.recoverConfirm"),
      t("operationsBatch.recoverExpired"),
      {
        type: "warning",
        confirmButtonText: t("operationsBatch.confirmRecovery"),
        cancelButtonText: t("businessLabels.cancel"),
      },
    );
    if (!props.canManageOperations || !props.backlog.expiredLeases) return;
    const { data: count } = await http.post<number>("/operations/jobs/recover-expired");
    ElMessage.success(t("operationsBatch.recovered", { count }));
    await props.loadSummary();
  } catch (error) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    recoveryBusy.value = false;
  }
}
</script>

<template>
  <section class="queue-status">
    <div>
      <h3>{{ t("operationsBatch.queueTitle") }}</h3>
      <p>{{ t("operationsBatch.queueCounts", {
        pending: backlog.pending,
        deferred: backlog.deferredPending ?? 0,
        publishing: backlog.publishing,
        published: backlog.published,
        processing: backlog.processing,
        expired: backlog.expiredLeases,
      }) }}</p>
      <p v-if="backlog.nextRetryAt">
        {{ t("operationsBatch.nextRetry", { time: formatTime(backlog.nextRetryAt) }) }}
      </p>
    </div>
    <el-button
      v-if="canManageOperations && backlog.expiredLeases > 0"
      type="warning"
      plain
      :loading="recoveryBusy"
      @click="recoverExpired"
    >{{ t("operationsBatch.recoverExpired") }}</el-button>
  </section>
</template>

<style scoped>
.queue-status {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 16px 20px;
  border: 1px solid var(--el-border-color-light);
  border-radius: 12px;
  background: var(--el-bg-color);
}
.queue-status h3 { margin: 0; font-size: 16px; }
.queue-status p { margin: 6px 0 0; line-height: 1.6; color: var(--el-text-color-regular); }
</style>
