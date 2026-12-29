<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { onBeforeUnmount, reactive, ref, watch } from "vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();
let disposed = false;
onBeforeUnmount(() => { disposed = true; });
const props = defineProps<{ termId: string; settings: Record<string, number> }>();
const optimizationSettings = reactive({
  teacherSameDayWeight: 120,
  classSameDayWeight: 100,
  classGapWeight: 240,
  consecutiveClassWeight: 60,
  earlyPeriodPenalty: 30,
  latePeriodPenalty: 30,
  roomCapacityWasteWeight: 1,
  coursePreferenceWeight: 180,
  teacherGapWeight: 90,
  dailyOverloadWeight: 180,
  crossCampusTransferWeight: 400,
  longBreakWeight: 350,
  dailyPeriodTarget: 6,
  classConsecutivePeriodTarget: 4,
  crossCampusTransferMinutes: 30,
  longBreakMinutes: 60,
  geneticPopulationSize: 32,
  geneticGenerationCount: 80,
  geneticMutationRatePercent: 12,
});
const schedulingPreferenceFields = [
  {
    field: "teacherGapWeight",
    label: "schedulesTemplate.teacherGapPenalty",
    hint: "schedulesTemplate.teacherGapHint",
    threshold: null,
  },
  {
    field: "consecutiveClassWeight",
    label: "schedulesTemplate.classConsecutiveCoursePenalty",
    hint: "schedulesTemplate.classConsecutiveCourseHint",
    threshold: {
      field: "classConsecutivePeriodTarget",
      label: "schedulesTemplate.classConsecutivePeriodTarget",
      min: 2,
      max: 30,
      defaultValue: 4,
    },
  },
  {
    field: "dailyOverloadWeight",
    label: "schedulesTemplate.dailyOverloadPenalty",
    hint: "schedulesTemplate.dailyOverloadHint",
    threshold: {
      field: "dailyPeriodTarget",
      label: "schedulesTemplate.dailyPeriodTarget",
      min: 2,
      max: 30,
      defaultValue: 6,
    },
  },
  {
    field: "crossCampusTransferWeight",
    label: "schedulesTemplate.crossCampusTransferPenalty",
    hint: "schedulesTemplate.crossCampusTransferHint",
    threshold: {
      field: "crossCampusTransferMinutes",
      label: "schedulesTemplate.crossCampusTransferMinutes",
      min: 1,
      max: 1440,
      defaultValue: 30,
    },
  },
  {
    field: "longBreakWeight",
    label: "schedulesTemplate.longBreakPenalty",
    hint: "schedulesTemplate.longBreakHint",
    threshold: {
      field: "longBreakMinutes",
      label: "schedulesTemplate.longBreakMinutes",
      min: 1,
      max: 1440,
      defaultValue: 60,
    },
  },
] as const;
const optimizationSaving = ref(false);
watch(() => props.settings, (value) => Object.assign(optimizationSettings, value), { immediate: true });

async function saveOptimizationSettings() {
  const selectedTerm = props.termId;
  if (optimizationSaving.value) return;
  try {
    optimizationSaving.value = true;
    const { data } = await http.put(
      `/schedules/optimization-settings/${selectedTerm}`,
      { ...optimizationSettings },
    );
    if (disposed || props.termId !== selectedTerm) return;
    Object.assign(optimizationSettings, data);
    ElMessage.success(t("schedulesScript.automaticSchedulingStrategySaved"));
  } catch (error) {
    if (!disposed) ElMessage.error(apiErrorMessage(error));
  } finally {
    optimizationSaving.value = false;
  }
}

</script>

<template>
  <div class="settings-lead">
    <div>
      <b>{{ t("schedulesTemplate.geneticAlgorithmStrategy") }}</b>
      <span>{{
        t(
          "schedulesTemplate.theGeneticAlgorithmSearchesForAGlobalScheduleWhileHonoringHardConstraintsHigherWeightsDiscourageTheCorrespondingSituationSetTo0ToDisableAPreference",
        )
      }}</span>
    </div>
    <el-button
      type="primary"
      :loading="optimizationSaving"
      @click="saveOptimizationSettings"
    >
      {{ t("schedulesTemplate.saveOptimizationSettings") }}
    </el-button>
  </div>
  <el-alert
    :title="
      t(
        'schedulesTemplate.theseSettingsApplyOnlyToFutureAutomaticSchedulingJobsAndDoNotChangeGeneratedOrPublishedSchedules',
      )
    "
    type="info"
    :closable="false"
    show-icon
  />
  <el-form
    label-position="top"
    class="optimization-form"
    :disabled="optimizationSaving"
  >
    <div class="form-grid">
      <el-form-item
        :label="t('schedulesTemplate.instructorSameDayPenalty')"
      >
        <el-input-number
          v-model="optimizationSettings.teacherSameDayWeight"
          :min="0"
          :max="10000"
        />
        <small class="field-hint">{{
          t(
            "schedulesTemplate.preferSpreadingAnInstructorSClassesAcrossDays",
          )
        }}</small>
      </el-form-item>
      <el-form-item :label="t('schedulesTemplate.classSameDayPenalty')">
        <el-input-number
          v-model="optimizationSettings.classSameDayWeight"
          :min="0"
          :max="10000"
        />
        <small class="field-hint">{{
          t(
            "schedulesTemplate.avoidConcentratingAnAdministrativeClassSCoursesOnOneDay",
          )
        }}</small>
      </el-form-item>
      <el-form-item :label="t('schedulesTemplate.classGapPenalty')">
        <el-input-number
          v-model="optimizationSettings.classGapWeight"
          :min="0"
          :max="10000"
        />
        <small class="field-hint">{{
          t(
            "schedulesTemplate.classGapHint",
          )
        }}</small>
      </el-form-item>
      <template
        v-for="{ field, label, hint, threshold } in schedulingPreferenceFields"
        :key="field"
      >
        <el-form-item :label="t(label)">
          <el-input-number
            v-model="optimizationSettings[field]"
            :min="0"
            :max="10000"
          />
          <small class="field-hint">{{ t(hint) }}</small>
        </el-form-item>
        <el-form-item v-if="threshold" :label="t(threshold.label)">
          <el-input-number
            v-model="optimizationSettings[threshold.field]"
            :min="threshold.min"
            :max="threshold.max"
            :precision="0"
            :value-on-clear="threshold.defaultValue"
          />
        </el-form-item>
      </template>
      <el-form-item :label="t('schedulesTemplate.firstPeriodPenalty')">
        <el-input-number
          v-model="optimizationSettings.earlyPeriodPenalty"
          :min="0"
          :max="10000"
        />
        <small class="field-hint">{{
          t(
            "schedulesTemplate.reduceTheLikelihoodOfUsingTheFirstPeriodWhenAlternativesExist",
          )
        }}</small>
      </el-form-item>
      <el-form-item :label="t('schedulesTemplate.lastPeriodPenalty')">
        <el-input-number
          v-model="optimizationSettings.latePeriodPenalty"
          :min="0"
          :max="10000"
        />
        <small class="field-hint">{{
          t(
            "schedulesTemplate.reduceTheLikelihoodOfUsingTheLastPeriodWhenAlternativesExist",
          )
        }}</small>
      </el-form-item>
      <el-form-item
        :label="t('schedulesTemplate.classroomCapacitySurplusWeight')"
      >
        <el-input-number
          v-model="optimizationSettings.roomCapacityWasteWeight"
          :min="0"
          :max="10000"
        />
        <small class="field-hint">{{
          t(
            "schedulesTemplate.preferAvailableClassroomsWhoseCapacityBetterFitsTheClassSize",
          )
        }}</small>
      </el-form-item>
      <el-form-item
        :label="t('schedulesTemplate.coursePreferenceWeight')"
      >
        <el-input-number
          v-model="optimizationSettings.coursePreferenceWeight"
          :min="0"
          :max="10000"
        />
        <small class="field-hint">{{
          t("schedulesTemplate.preferConfiguredCourseDaysAndPeriods")
        }}</small>
      </el-form-item>
      <el-form-item
        :label="t('schedulesTemplate.geneticAlgorithmPopulationSize')"
      >
        <el-input-number
          v-model="optimizationSettings.geneticPopulationSize"
          :min="12"
          :max="64"
        />
        <small class="field-hint">{{
          t(
            "schedulesTemplate.numberOfCandidatesPerGenerationHigherValuesBroadenTheSearchAndIncreaseRuntime",
          )
        }}</small>
      </el-form-item>
      <el-form-item
        :label="t('schedulesTemplate.geneticAlgorithmGenerations')"
      >
        <el-input-number
          v-model="optimizationSettings.geneticGenerationCount"
          :min="12"
          :max="160"
        />
        <small class="field-hint">{{
          t(
            "schedulesTemplate.moreGenerationsCanImproveTheScheduleButIncreaseRuntime",
          )
        }}</small>
      </el-form-item>
      <el-form-item
        :label="t('schedulesTemplate.geneticAlgorithmMutationRate')"
      >
        <el-input-number
          v-model="optimizationSettings.geneticMutationRatePercent"
          :min="1"
          :max="50"
        />
        <small class="field-hint">{{
          t(
            "schedulesTemplate.percentageOfSessionsRandomlyChangedPerGenerationToEscapeLocalOptima",
          )
        }}</small>
      </el-form-item>
    </div>
  </el-form>
</template>
