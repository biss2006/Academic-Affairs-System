<script setup lang="ts">
import { ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import { apiErrorMessage } from "../../../api/http";
import { acceptsApprovalComment, submitReview, type PendingApproval } from "../api/approvalReviews";

const emit = defineEmits<{ reviewed: [item: PendingApproval] }>();
const { t } = useI18n();
const target = ref<PendingApproval>();
const approved = ref(false);
const comment = ref("");
const visible = ref(false);
const busy = ref(false);

function reset() {
  visible.value = false;
  target.value = undefined;
  comment.value = "";
}

function start(item: PendingApproval, approve: boolean) {
  if (busy.value || visible.value) return;
  target.value = item;
  approved.value = approve;
  comment.value = "";
  if (approve && !acceptsApprovalComment(item.type)) void submit();
  else visible.value = true;
}

async function submit() {
  const item = target.value;
  if (!item || busy.value) return;
  const text = comment.value.trim();
  if (!approved.value && !text) {
    ElMessage.warning(t("approvalBatch.enterTheReasonForRejection"));
    return;
  }
  busy.value = true;
  try {
    const saved = await submitReview(item, approved.value, text);
    if (!saved || target.value !== item) return;
    reset();
    ElMessage.success(approved.value ? t("approvalBatch.approved") : t("statusChanges.states.Rejected"));
    emit("reviewed", item);
  } catch (error) {
    if (target.value === item) ElMessage.error(apiErrorMessage(error));
  } finally {
    busy.value = false;
  }
}

defineExpose({ start, reset, busy });
</script>

<template>
  <el-dialog
    v-model="visible"
    :title="approved ? t('approvalCenter.approveTitle') : t('statusChanges.rejectTitle')"
    width="min(480px, calc(100vw - 24px))"
    :show-close="!busy"
    :close-on-click-modal="!busy"
    :close-on-press-escape="!busy"
    @close="reset"
  >
    <el-input v-model="comment" type="textarea" :rows="approved ? 4 : 3"
      :maxlength="target?.type === 'AttendanceAppeal' ? 300 : 500" show-word-limit :disabled="busy"
      :placeholder="approved ? t('approvalCenter.optionalReviewComment') : t('approvalBatch.enterTheReasonForRejection')" />
    <template #footer>
      <el-button :disabled="busy" @click="reset">{{ t("businessLabels.cancel") }}</el-button>
      <el-button :type="approved ? 'primary' : 'danger'" :loading="busy" @click="submit">
        {{ approved ? t("businessLabels.approve") : t("statusChanges.confirmReject") }}
      </el-button>
    </template>
  </el-dialog>
</template>
