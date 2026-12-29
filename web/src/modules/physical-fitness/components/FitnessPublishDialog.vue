<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed } from "vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { CircleCheck } from "@element-plus/icons-vue";
import { specialRecordCount, type BatchSummary } from "../records";

const { t } = useI18n();
const publishDialog = defineModel<boolean>({ required: true });
const saving = defineModel<boolean>("saving", { required: true });
const { batchId, summary, refreshRecords } = defineProps<{
  batchId: string;
  summary?: BatchSummary;
  refreshRecords: (id: string) => Promise<void>;
}>();
const specialCount = computed(() => specialRecordCount(summary));

async function publish() {
  if (saving.value || !summary?.totalCount) return;
  const id = batchId;
  saving.value = true;
  try {
    await http.post(`/physical-fitness/batches/${id}/publish`);
    publishDialog.value = false;
    ElMessage.success(
      t("physicalFitnessScript.fitnessResultsPublishedAndAvailableToStudents"),
    );
    await refreshRecords(id);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}
</script>

<template>
  <el-dialog
    v-model="publishDialog"
    :title="t('batchBusiness.publishFitnessTestResults')"
    width="min(500px, 94vw)"
    ><div class="publish-confirm">
      <CircleCheck />
      <div>
        <h3>{{ t("fitnessTemplate.publishThisBatchToStudents") }}</h3>
        <p>
          {{
            t(
              "fitnessTemplate.thisPublicationIncludesTotalRecordsScoredScoredAndSpecialWithSpecialStatus",
              {
                total: summary?.totalCount ?? 0,
                scored: summary?.scoredCount ?? 0,
                special: specialCount,
              },
            )
          }}
        </p>
        <small>{{
          t(
            "fitnessTemplate.correctionsReturnTheBatchToDraftReviewAndRepublishAfterward",
          )
        }}</small>
      </div>
    </div>
    <template #footer
      ><el-button @click="publishDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="success" :loading="saving" @click="publish">{{
        t("businessLabels.confirmPublish")
      }}</el-button></template
    ></el-dialog
  >
</template>

<style scoped>
.publish-confirm {
  display: flex;
  gap: 15px;
}
.publish-confirm > svg {
  width: 34px;
  flex: 0 0 auto;
  color: #329268;
}
.publish-confirm h3 {
  margin: 2px 0 8px;
}
.publish-confirm p {
  line-height: 1.6;
}
.publish-confirm small {
  color: var(--muted);
}
</style>
