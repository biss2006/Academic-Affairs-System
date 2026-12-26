<script setup lang="ts">
import { ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { projectNameLines } from "../projectNames";

type DraftProject = { id: string; code: string; name: string };
const { t } = useI18n();
const emit = defineEmits<{ saved: [] }>();
const batchRenameProjects = ref<DraftProject[]>([]);
const saving = ref(false);
const batchRenameDialog = ref(false);
const batchRenameProjectIds = ref<string[]>([]);
const batchRenameNames = ref("");

function open(projects: DraftProject[], ids: string[]) {
  batchRenameProjects.value = projects.filter(project => ids.includes(project.id));
  batchRenameProjectIds.value = batchRenameProjects.value.map(project => project.id);
  batchRenameNames.value = batchRenameProjects.value
    .map((project) => project.name)
    .join("\n");
  batchRenameDialog.value = true;
}

async function saveBatchRename() {
  const names = projectNameLines(batchRenameNames.value);
  if (names.length !== batchRenameProjectIds.value.length) {
    ElMessage.warning(
      t("experimentsScript.renameHelp", {
        count: batchRenameProjectIds.value.length,
      }),
    );
    return;
  }
  if (saving.value) return;
  saving.value = true;
  try {
    await http.put("/experiments/batch/names", {
      projectIds: batchRenameProjectIds.value,
      names,
    });
    ElMessage.success(t("experimentsScript.labProjectNamesUpdated"));
    batchRenameDialog.value = false;
    emit("saved");
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ open });
</script>

<template>
  <el-dialog
    v-model="batchRenameDialog"
    :title="t('experimentsTemplate.renameLabProjectsInBulk')"
    width="680px"
  >
    <el-alert
      :title="
        t('experimentsDynamic.renameHelp', {
          count: batchRenameProjects.length,
        })
      "
      type="info"
      :closable="false"
      show-icon
    />
    <ol class="batch-rename-preview">
      <li v-for="project in batchRenameProjects" :key="project.id">
        {{ project.code }} · {{ project.name }}
      </li>
    </ol>
    <el-input
      v-model="batchRenameNames"
      type="textarea"
      :rows="Math.min(12, Math.max(5, batchRenameProjects.length))"
      maxlength="12000"
      :placeholder="t('experimentsTemplate.oneLabProjectNamePerLine')"
    />
    <template #footer>
      <el-button @click="batchRenameDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" :loading="saving" @click="saveBatchRename">{{
        t("experimentsTemplate.saveNames")
      }}</el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.batch-rename-preview {
  max-height: 180px;
  margin: 14px 0;
  overflow: auto;
  padding: 10px 12px 10px 32px;
  border: 1px solid var(--line);
  background: #f8fbfc;
  color: #526b78;
  font-size: 12px;
  line-height: 1.8;
}
</style>
