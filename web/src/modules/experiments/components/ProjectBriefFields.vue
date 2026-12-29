<script setup lang="ts">
import { useI18n } from "vue-i18n";

const { t } = useI18n();
const description = defineModel<string>("description", { required: true });
const requirements = defineModel<string>("requirements", { required: true });
</script>

<template>
  <div class="form-section">
    <header>
      <span>{{ t('displayLabels.brief') }}</span
      ><b>{{
        t("experimentsTemplate.describeWhatStudentsShouldComplete")
      }}</b>
    </header>
    <el-form-item :label="t('experimentsTemplate.labContent')">
      <el-input
        v-model="description"
        type="textarea"
        :rows="3"
        maxlength="1000"
        show-word-limit
        :placeholder="
          t(
            'experimentsTemplate.describeLabObjectivesTasksAndDeliverables',
          )
        "
      />
    </el-form-item>
    <el-form-item
      :label="
        t('experimentsTemplate.attendanceAndPreparationRequirements')
      "
    >
      <el-input
        v-model="requirements"
        type="textarea"
        :rows="2"
        maxlength="1000"
        show-word-limit
        :placeholder="
          t(
            'experimentsTemplate.eGMaterialsSoftwareInstallationOrGroupingRequirements',
          )
        "
      />
    </el-form-item>
  </div>
</template>

<style scoped src="../projectForm.css"></style>
