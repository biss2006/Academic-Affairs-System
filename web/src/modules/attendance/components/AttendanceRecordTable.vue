<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed } from "vue";
import { formatServerTime } from "../composables/useCheckInClock";

const { t } = useI18n();
const props = defineProps<{
  canEdit: boolean;
  online: boolean;
  statusOptions: { value: string; label: string }[];
  normalizeStatus: (status: string | number) => string;
  statusLabel: (status: string | number) => string;
  methodLabel: (method: string | number) => string;
}>();
const records = defineModel<{ studentId: string; status: string | number; notes?: string }[]>("records", { required: true });

const counts = computed(() => {
  const totals: Record<string, number> = {};
  for (const record of records.value) {
    const status = props.normalizeStatus(record.status);
    totals[status] = (totals[status] ?? 0) + 1;
  }
  return totals;
});

function batchStatus(status: string) {
  if (!props.canEdit) return;
  for (const record of records.value) record.status = status;
}

const riskLabels = computed<Record<string, string>>(() => ({
  SharedDevice: t("teacherAttendanceScript.sharedDevice"),
  HighFrequency: t("teacherAttendanceScript.frequentAttempts"),
  RepeatedFailures: t("teacherAttendanceScript.repeatedFailures"),
  MissingDeviceId: t("teacherAttendanceScript.missingDeviceID"),
}));

function devicePlatformLabel(value: string | null | undefined) {
  if (value === "android") return "Android App";
  if (value === "ios") return "iOS App";
  if (value === "web") return t("teacherAttendanceScript.browser");
  return value || t("teacherAttendanceScript.unknownDevice");
}
</script>

<template>
  <div v-if="canEdit" class="batch-row">
    <span>{{ t("attendanceBatch.setInBulk") }}</span>
    <el-button size="small" @click="batchStatus('Present')">{{
      t("attendanceBatch.markAllPresent")
    }}</el-button>
    <el-button size="small" @click="batchStatus('Absent')">{{
      t("attendanceBatch.markAllAbsent")
    }}</el-button>
    <el-button size="small" @click="batchStatus('Late')">{{
      t("attendanceBatch.markAllLate")
    }}</el-button>
    <small>{{
      t(
        "teacherAttendanceTemplate.presentPresentAbsentAbsentLateLateLeaveLeaveExemptExcused",
        {
          present: counts.Present ?? 0,
          absent: counts.Absent ?? 0,
          late: counts.Late ?? 0,
          leave: counts.Leave ?? 0,
          excused: counts.Excused ?? 0,
        },
      )
    }}</small>
  </div>
  <el-table
    :data="records"
    class="data-table"
    size="small"
  >
    <el-table-column
      :label="t('businessLabels.studentNumber')"
      width="120"
    >
      <template #default="{ row }"
        ><span class="registry-number">{{
          row.studentNumber
        }}</span></template
      >
    </el-table-column>
    <el-table-column :label="t('businessLabels.name')" min-width="110">
      <template #default="{ row }">
        <span>{{ row.name }}</span>
        <el-tag
          v-if="row.isExempt"
          size="small"
          type="success"
          class="student-flag"
          >{{ t("attendanceBatch.exempt") }}</el-tag
        >
        <el-tag
          v-if="row.isDeferred"
          size="small"
          type="warning"
          class="student-flag"
          >{{ t("studentCurriculum.examStatuses.Deferred") }}</el-tag
        >
      </template>
    </el-table-column>
    <el-table-column
      :label="t('businessLabels.attendance')"
      width="110"
    >
      <template #default="{ row }">
        <el-select
          v-if="canEdit"
          v-model="row.status"
          size="small"
        >
          <el-option
            v-for="option in statusOptions"
            :key="option.value"
            :label="option.label"
            :value="option.value"
          />
        </el-select>
        <span v-else>{{ statusLabel(row.status) }}</span>
      </template>
    </el-table-column>
    <el-table-column
      v-if="online"
      :label="t('attendanceBatch.selfCheckIn')"
      min-width="250"
    >
      <template #default="{ row }">
        <div v-if="row.checkInAt" class="record-check-in">
          <b>{{ methodLabel(row.checkedInMethod) }}</b>
          <span>{{ formatServerTime(row.checkInAt) }}</span>
          <small v-if="row.checkInDistanceMeters !== null">
            {{
              t("teacherAttendanceTemplate.distanceMFromCheckInPoint", {
                distance: Math.round(row.checkInDistanceMeters),
              })
            }}
          </small>
          <small v-if="row.checkInAudit">
            {{ devicePlatformLabel(row.checkInAudit.devicePlatform) }}
            {{
              t("teacherAttendanceTemplate.deviceDevice", {
                device:
                  row.checkInAudit.deviceCode ||
                  t("teacherAttendanceTemplate.unknown"),
              })
            }}
          </small>
          <small v-if="row.checkInAudit?.ipAddress">
            {{ t('displayLabels.ip') }} {{ row.checkInAudit.ipAddress }}
            <template v-if="row.checkInAudit.sameIpStudentCount > 1">
              {{
                t(
                  "teacherAttendanceTemplate.countStudentsShareThisIP",
                  { count: row.checkInAudit.sameIpStudentCount },
                )
              }}
            </template>
          </small>
          <div v-if="row.riskFlags?.length" class="check-in-risks">
            <el-tag
              v-for="flag in row.riskFlags"
              :key="flag"
              size="small"
              type="danger"
              >{{ riskLabels[flag] || flag }}</el-tag
            >
          </div>
          <small v-if="row.failedAttemptCount">
            {{
              t(
                "teacherAttendanceTemplate.attemptsAttemptsFailedFailed",
                {
                  attempts: row.attemptCount,
                  failed: row.failedAttemptCount,
                },
              )
            }}
          </small>
        </div>
        <span v-else class="muted-cell">{{
          t("attendanceBatch.notCheckedIn")
        }}</span>
      </template>
    </el-table-column>
    <el-table-column :label="t('businessLabels.notes')" min-width="120">
      <template #default="{ row }">
        <el-input
          v-if="canEdit"
          v-model="row.notes"
          size="small"
          maxlength="300"
        />
        <span v-else>{{ row.notes || "—" }}</span>
      </template>
    </el-table-column>
  </el-table>
</template>

<style scoped>
.batch-row {
  padding: 8px 14px;
  display: flex;
  align-items: center;
  gap: 6px;
  border-bottom: 1px solid var(--line);
  background: var(--surface);
}
.batch-row > span {
  font-size: 11px;
  color: var(--muted);
}
.batch-row > small {
  margin-left: auto;
  font-size: 10px;
  color: var(--muted);
}
.student-flag {
  margin-left: 4px;
}
.record-check-in {
  display: grid;
  gap: 1px;
  line-height: 1.25;
}
.record-check-in b {
  color: #176b87;
  font-size: 10px;
}
.record-check-in span,
.record-check-in small,
.muted-cell {
  color: var(--muted);
  font-size: 10px;
}
.check-in-risks {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  margin-top: 3px;
}
.check-in-risks :deep(.el-tag) {
  height: 19px;
  font-size: 9px;
}
@media (max-width: 720px) {
  .batch-row {
    align-items: flex-start;
    flex-wrap: wrap;
  }
  .batch-row > small {
    width: 100%;
    margin-left: 0;
  }
}
</style>
