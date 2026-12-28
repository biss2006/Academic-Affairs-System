<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { ref } from "vue";
import { Plus } from "@element-plus/icons-vue";
import { safe } from "../api/safe";
import AssessmentSchemeDialog from "./AssessmentSchemeDialog.vue";
import type { AssessmentScheme } from "../types/assessment";

const { t } = useI18n();
const props = defineProps<{ schemes: AssessmentScheme[] }>();
const emit = defineEmits<{ saved: [] }>();
const editor = ref<InstanceType<typeof AssessmentSchemeDialog>>();

function withDraft(id: string, action: (scheme: AssessmentScheme) => void) {
  const scheme = props.schemes.find(item => item.id === id);
  if (scheme && (scheme.status === "Draft" || scheme.status === 1)) action(scheme);
}

async function publishScheme(row: AssessmentScheme) {
  await safe(async () => {
    await http.post(`/comprehensive-assessments/schemes/${row.id}/publish`);
    ElMessage.success(t("assessmentScript.schemePublishedAndVersionLocked"));
    emit("saved");
  });
}
async function deleteScheme(row: AssessmentScheme) {
  try {
    await ElMessageBox.confirm(
      t("assessmentScript.deleteScheme", {
        name: row.name,
        version: row.version,
      }),
      t("assessmentScript.deleteDraftScheme"),
      {
        type: "warning",
        confirmButtonText: t("assessmentScript.delete"),
        confirmButtonClass: "el-button--danger",
      },
    );
    await http.delete(`/comprehensive-assessments/schemes/${row.id}`);
    ElMessage.success(t("assessmentScript.draftSchemeDeleted"));
    emit("saved");
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}
</script>

<template>
  <section class="panel">
    <div class="title">
      <div>
        <h2>{{ t("batchBusiness.assessmentPlan") }}</h2>
        <p>
          {{
            t(
              "assessmentTemplate.publishedVersionsAreLockedCreateANewVersionForNewRulesHistoricalResultsCannotBeOverwritten",
            )
          }}
        </p>
      </div>
      <el-button type="primary" :icon="Plus" @click="editor?.newScheme()">{{
        t("workflowBatch.newPlan")
      }}</el-button>
    </div>
    <el-table :data="schemes"
      ><el-table-column
        prop="name"
        :label="t('batchBusiness.plan')"
        min-width="200"
      /><el-table-column
        prop="version"
        :label="t('appUpdates.version')"
        width="80"
      /><el-table-column
        prop="collegeName"
        :label="t('equivalency.scope')"
      /><el-table-column
        :label="t('batchBusiness.dimensionsAndWeights')"
        min-width="300"
        ><template #default="{ row }"
          ><el-tag
            v-for="x in row.dimensions"
            :key="x.id"
            class="dimension-tag"
            >{{ x.name }} {{ x.weight }}%</el-tag
          ></template
        ></el-table-column
      ><el-table-column :label="t('businessLabels.status')" width="100"
        ><template #default="{ row }">{{
          row.status === "Published" || row.status === 2
            ? t("teachingMonitoring.published")
            : t("adjustmentBatch.draft")
        }}</template></el-table-column
      ><el-table-column :label="t('businessLabels.actions')" width="190"
        ><template #default="{ row }"
          ><template v-if="row.status === 'Draft' || row.status === 1"
            ><el-button link @click="withDraft(row.id, draft => editor?.editScheme(draft))">{{
              t("businessLabels.edit")
            }}</el-button
            ><el-button link type="primary" @click="withDraft(row.id, publishScheme)">{{
              t("businessLabels.publish")
            }}</el-button
            ><el-button link type="danger" @click="withDraft(row.id, deleteScheme)">{{
              t("businessLabels.delete")
            }}</el-button></template
          ></template
        ></el-table-column
      ></el-table
    >
  </section>

  <AssessmentSchemeDialog ref="editor" @saved="emit('saved')" />
</template>

<style scoped>
.dimension-tag {
  margin: 2px;
}
</style>
<style scoped src="../panel.css"></style>
