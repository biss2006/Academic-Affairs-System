<script setup lang="ts">
import { computed, reactive, ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import AttachmentPicker from "../../../components/AttachmentPicker.vue";
import { safe } from "../api/safe";
import { saveDeclaration } from "../api/declarations";
import type { DeclarationBatch, StudentDeclaration } from "../types/declarations";

const props = defineProps<{
  batches: DeclarationBatch[];
  collectingBatches: DeclarationBatch[];
  load: () => Promise<void>;
}>();
const { t } = useI18n();
const saving = ref(false);
const declarationDialog = ref(false);
const declarationAttachments = ref<File[]>([]);
const editingDeclarationId = ref("");
const declarationForm = reactive({
  batchId: "",
  ruleId: "",
  title: "",
  occurredOn: "",
  evidenceDescription: "",
  evidenceUrl: "",
});
const declarationRules = computed(
  () =>
    props.batches.find((x) => x.id === declarationForm.batchId)?.rules ?? [],
);

function openDeclaration(row?: StudentDeclaration) {
  if (saving.value) return;
  declarationAttachments.value = [];
  editingDeclarationId.value = row?.id ?? "";
  Object.assign(
    declarationForm,
    row
      ? {
          batchId: row.comprehensiveAssessmentBatchId,
          ruleId: row.comprehensiveAssessmentRuleId,
          title: row.title,
          occurredOn: row.occurredOn,
          evidenceDescription: row.evidenceDescription ?? "",
          evidenceUrl: row.evidenceUrl ?? "",
        }
      : {
          batchId: props.collectingBatches[0]?.id ?? "",
          ruleId: "",
          title: "",
          occurredOn: "",
          evidenceDescription: "",
          evidenceUrl: "",
        },
  );
  declarationDialog.value = true;
}
async function createDeclaration() {
  if (saving.value) return;
  if (
    !declarationForm.evidenceDescription.trim() &&
    !declarationForm.evidenceUrl.trim() &&
    !declarationAttachments.value.length && !editingDeclarationId.value
  )
    return ElMessage.warning(
      t("assessmentScript.enterADescriptionOrALinkToEvidence"),
    );
  saving.value = true;
  await safe(async () => {
    await saveDeclaration(editingDeclarationId.value, declarationForm, declarationAttachments.value);
    declarationDialog.value = false;
    ElMessage.success(
      editingDeclarationId.value
        ? t("assessmentScript.evidenceDraftUpdated")
        : t("assessmentScript.evidenceDraftSaved"),
    );
    await props.load();
  });
  saving.value = false;
}

defineExpose({ openDeclaration });
</script>

<template>
  <el-dialog
    v-model="declarationDialog"
    :title="
      editingDeclarationId
        ? t('assessmentTemplate.editEvidenceSubmission')
        : t('assessmentTemplate.submitBonusPointEvidence')
    "
    width="620px"
    ><el-form label-width="100px"
      ><el-form-item :label="t('batchBusiness.assessmentBatch')"
        ><el-select
          v-model="declarationForm.batchId"
          @change="declarationForm.ruleId = ''"
          :disabled="Boolean(editingDeclarationId)"
          style="width: 100%"
          ><el-option
            v-for="x in collectingBatches"
            :key="x.id"
            :label="x.name"
            :value="x.id" /></el-select></el-form-item
      ><el-form-item :label="t('batchBusiness.itemRule')"
        ><el-select v-model="declarationForm.ruleId" style="width: 100%"
          ><el-option
            v-for="x in declarationRules"
            :key="x.id"
            :label="
              t('assessmentTemplate.categoryLevelScorePoints', {
                category: x.category,
                level: x.level,
                score: x.score,
              })
            "
            :value="x.id" /></el-select></el-form-item
      ><el-form-item :label="t('batchBusiness.itemName')"
        ><el-input v-model="declarationForm.title" /></el-form-item
      ><el-form-item :label="t('batchBusiness.dateOfOccurrence')"
        ><el-date-picker
          v-model="declarationForm.occurredOn"
          type="date"
          value-format="YYYY-MM-DD" /></el-form-item
      ><el-form-item :label="t('batchBusiness.evidenceDescription')"
        ><el-input
          v-model="declarationForm.evidenceDescription"
          type="textarea"
          :rows="3"
          :placeholder="
            t(
              'assessmentTemplate.evidenceDetailsCertificateNumberOrInformationForReview',
            )
          " /></el-form-item
      ><el-form-item :label="t('batchBusiness.evidenceLink')"
        ><el-input
          v-model="declarationForm.evidenceUrl"
          :placeholder="
            t(
              'assessmentTemplate.httpHTTPSLinkToInstitutionalMaterialsOrTrustedEvidence',
            )
          " /></el-form-item
      ><el-form-item v-if="declarationDialog" :label="t('assessmentTemplate.editEvidenceAttachments')">
        <AttachmentPicker policy-endpoint="/approval-attachments/policy/AssessmentDeclaration" @change="declarationAttachments = $event" />
      </el-form-item><el-alert
        type="info"
        :closable="false"
        :title="
          t('assessmentTemplate.evidenceRequired')
        " /></el-form
    ><template #footer
      ><el-button @click="declarationDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button
        type="primary"
        :loading="saving"
        @click="createDeclaration"
        >{{ t("workflowBatch.saveDraft") }}</el-button
      ></template
    ></el-dialog
  >
</template>
