<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { projectNameLines } from "../projectNames";

const { t } = useI18n();
defineProps<{ arrangementMode: string }>();
const nameMode = defineModel<string>("nameMode", { required: true });
const name = defineModel<string>("name", { required: true });
const projectCount = defineModel<number>("projectCount", { required: true });
const projectNames = defineModel<string>("projectNames", { required: true });
</script>

<template>
  <el-form-item
    :label="t('experimentsTemplate.projectNamingMethod')"
    required
  >
    <el-radio-group v-model="nameMode">
      <el-radio-button value="Sequence">{{
        t("experimentsTemplate.generateSequenceNumbers")
      }}</el-radio-button>
      <el-radio-button value="InputNames">{{
        t("experimentsTemplate.pasteNamesOnePerLine")
      }}</el-radio-button>
    </el-radio-group>
  </el-form-item>
  <el-form-item
    v-if="nameMode === 'Sequence'"
    :label="t('experimentsTemplate.projectNamePrefix')"
    required
  >
    <el-input
      v-model="name"
      maxlength="116"
      :placeholder="
        t(
          'experimentsTemplate.eGDatabaseLabGeneratesDatabaseLab01DatabaseLab02',
        )
      "
    />
  </el-form-item>
  <el-form-item
    v-if="
      arrangementMode === 'SelfScheduled' &&
      nameMode === 'Sequence'
    "
    :label="t('experimentsTemplate.numberOfProjects')"
    required
  >
    <el-input-number
      v-model="projectCount"
      :min="1"
      :max="100"
    />
    <small class="form-help">{{
      t("experimentsDynamic.projectCount", {
        count: projectCount,
      })
    }}</small>
  </el-form-item>
  <el-form-item
    v-else
    :label="t('experimentsTemplate.labProjectNames')"
    required
  >
    <el-input
      v-model="projectNames"
      type="textarea"
      :rows="6"
      maxlength="120000"
      :placeholder="
        t(
          'experimentsTemplate.oneNamePerLinePasteDirectlyFromExcelNamesCorrespondToTheGeneratedOrder',
        )
      "
    />
    <small class="form-help">{{
      t("experimentsDynamic.nameCount", {
        count: projectNameLines(projectNames).length,
      })
    }}</small>
  </el-form-item>
</template>

<style scoped src="../projectForm.css"></style>
