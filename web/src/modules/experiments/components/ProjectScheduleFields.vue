<script setup lang="ts">
import { useI18n } from "vue-i18n";
const { t } = useI18n();

defineProps<{ editing: boolean; correctingPublishedProject: boolean }>();
const arrangementMode = defineModel<string>("arrangementMode", { required: true });
const dates = defineModel<string[]>("dates", { required: true });
const selectionTimes = defineModel<string[]>("selectionTimes", { required: true });
</script>

<template>
  <div class="form-section">
    <header>
      <span>{{ t('displayLabels.route') }}</span
      ><b>{{ t("experimentsTemplate.chooseArrangementMode") }}</b>
    </header>
    <el-radio-group
      v-model="arrangementMode"
      class="mode-choice"
      :disabled="editing || correctingPublishedProject"
    >
      <el-radio-button value="Centralized">
        <b>{{ t("experimentsTemplate.scheduled") }}</b><small>{{
          t("experimentsTemplate.useThePublishedTimetableLabClass")
        }}</small>
      </el-radio-button>
      <el-radio-button value="SelfScheduled">
        <b>{{ t("experimentsTemplate.selfBooked") }}</b><small>{{
          t("experimentsTemplate.openMultipleSessionsForStudentsToBook")
        }}</small>
      </el-radio-button>
    </el-radio-group>
    <el-form-item
      :label="t('experimentsTemplate.projectOpenDates')"
      required
    >
      <el-date-picker
        v-model="dates"
        :disabled="correctingPublishedProject"
        type="daterange"
        value-format="YYYY-MM-DD"
        :range-separator="t('experimentsTemplate.to')"
        :start-placeholder="t('businessLabels.startDate')"
        :end-placeholder="t('businessLabels.endDate')"
      />
    </el-form-item>
    <el-form-item
      v-if="arrangementMode === 'SelfScheduled'"
      :label="t('experimentsTemplate.studentBookingPeriod')"
      required
    >
      <el-date-picker
        v-model="selectionTimes"
        :disabled="correctingPublishedProject"
        type="datetimerange"
        value-format="YYYY-MM-DDTHH:mm:ss"
        :range-separator="t('experimentsTemplate.to')"
        :start-placeholder="t('experimentsTemplate.bookingStarts')"
        :end-placeholder="t('experimentsTemplate.bookingEnds')"
      />
      <small class="form-help">{{
        t(
          "experimentsTemplate.studentsCanBookOneActiveSessionDuringThisPeriodAndMayBookAgainIfTheyWithdrawOrTheSessionIsCancelled",
        )
      }}</small>
    </el-form-item>
  </div>
</template>

<style scoped src="../projectForm.css"></style>
<style scoped>
.mode-choice {
  display: grid;
  grid-template-columns: 1fr 1fr;
  margin-bottom: 16px;
}
.mode-choice :deep(.el-radio-button__inner) {
  display: grid;
  gap: 5px;
  width: 100%;
  padding: 13px;
}
.mode-choice b {
  font-size: 13px;
}
.mode-choice small {
  font-size: 10px;
  font-weight: 400;
}
@media (max-width: 760px) {
  .mode-choice {
    grid-template-columns: 1fr;
  }
}
</style>
