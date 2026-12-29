<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { onBeforeUnmount, ref } from "vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";

import type { SchedulePeriod } from "../types/period";

const { t } = useI18n();
let disposed = false;
onBeforeUnmount(() => { disposed = true; });
const timeSlots = defineModel<SchedulePeriod[]>({ required: true });
const { termId, reload } = defineProps<{
  termId: string;
  reload: () => Promise<void>;
}>();
const saving = ref(false);

function initializeTimeSlots() {
  const defaults = [
    ["08:00", "08:45"],
    ["08:55", "09:40"],
    ["10:00", "10:45"],
    ["10:55", "11:40"],
    ["14:00", "14:45"],
    ["14:55", "15:40"],
    ["16:00", "16:45"],
    ["16:55", "17:40"],
    ["19:00", "19:45"],
    ["19:55", "20:40"],
  ];
  timeSlots.value = defaults.map(([startsAt, endsAt], index) => ({
    periodNumber: index + 1,
    name: t('businessDefaults.schedules.period', { number: index + 1 }),
    startsAt,
    endsAt,
    isEnabled: true,
  }));
}

function addTimeSlot() {
  const last = timeSlots.value.at(-1);
  timeSlots.value.push({
    periodNumber: (last?.periodNumber ?? 0) + 1,
    name: t('businessDefaults.schedules.period', { number: (last?.periodNumber ?? 0) + 1 }),
    startsAt: "08:00",
    endsAt: "08:45",
    isEnabled: true,
  });
}

async function saveTimeSlots() {
  if (saving.value) return;
  const term = termId;
  saving.value = true;
  try {
    await http.put(`/schedules/time-slots/${term}`, timeSlots.value.map(slot => ({ ...slot })));
    if (disposed || term !== termId) return;
    ElMessage.success(t("schedulesScript.teachingTimeSlotsSaved"));
    await reload();
  } catch (error) {
    if (!disposed) ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

</script>

<template>
  <div class="settings-lead">
    <div>
      <b>{{ t("schedulesTemplate.periodTimetable") }}</b>
      <span>{{
        t(
          "schedulesTemplate.periodStartAndEndTimesAndAvailabilityForThisTermAutomaticSchedulingUsesEnabledPeriodsOnly",
        )
      }}</span>
    </div>
    <div>
      <el-button
        v-if="!timeSlots.length"
        :disabled="saving" @click="initializeTimeSlots"
        >{{ t("schedulesTemplate.loadStandardPeriods") }}</el-button
      >
      <el-button :disabled="saving" @click="addTimeSlot">{{
        t("schedulesTemplate.addPeriod")
      }}</el-button>
      <el-button type="primary" :loading="saving" @click="saveTimeSlots">{{
        t("schedulesTemplate.saveTimetable")
      }}</el-button>
    </div>
  </div>
  <el-table v-loading="saving" :data="timeSlots" class="settings-table">
    <el-table-column :label="t('attendanceBatch.period')" width="100">
      <template #default="{ row }"
        ><el-input-number
          v-model="row.periodNumber"
          :min="1"
          :max="30"
          controls-position="right"
      /></template>
    </el-table-column>
    <el-table-column :label="t('baseData.name')" min-width="130">
      <template #default="{ row }"
        ><el-input v-model="row.name"
      /></template>
    </el-table-column>
    <el-table-column :label="t('schedulesTemplate.start')" width="130">
      <template #default="{ row }"
        ><el-time-select
          v-model="row.startsAt"
          start="06:00"
          step="00:05"
          end="23:00"
      /></template>
    </el-table-column>
    <el-table-column :label="t('schedulesTemplate.end')" width="130">
      <template #default="{ row }"
        ><el-time-select
          v-model="row.endsAt"
          start="06:00"
          step="00:05"
          end="23:00"
      /></template>
    </el-table-column>
    <el-table-column
      :label="t('schedulesTemplate.availableForScheduling')"
      width="90"
    >
      <template #default="{ row }"
        ><el-switch v-model="row.isEnabled"
      /></template>
    </el-table-column>
    <el-table-column width="60">
      <template #default="{ $index }"
        ><el-button
          link
          type="danger"
          @click="timeSlots.splice($index, 1)"
          >{{ t("businessLabels.remove") }}</el-button
        ></template
      >
    </el-table-column>
  </el-table>
</template>
