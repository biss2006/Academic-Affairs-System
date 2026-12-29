<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { getDisplayLocale } from "../../../i18n";
import http, { apiErrorMessage } from "../../../api/http";
import { computed, ref } from "vue";
import { Warning } from "@element-plus/icons-vue";

const props = defineProps<{ records: any[]; loading: boolean }>();
const emit = defineEmits<{ refresh: [] }>();
const { t } = useI18n();
const appealDialog = ref(false);
const appealTarget = ref<any>(null);
const appealReason = ref("");

const statusLabels = computed<Record<string, string>>(() => ({
  Present: t("businessLabels.present"),
  Absent: t("businessLabels.absent"),
  Late: t("businessLabels.late"),
  Leave: t("businessLabels.leave"),
  Excused: t("attendanceBatch.exempt"),
}));
const statusColors: Record<
  string,
  "success" | "danger" | "warning" | "info" | undefined
> = {
  Present: "success",
  Absent: "danger",
  Late: "warning",
  Leave: "info",
  Excused: undefined,
};
const appealStatusLabels = computed<Record<string, string>>(() => ({
  None: "",
  Pending: t("studentAttendanceExtra.appealPending"),
  Approved: t("studentAttendanceExtra.approved"),
  Rejected: t("studentAttendanceExtra.rejected"),
}));

const courseGroups = computed(() => {
  const groups = new Map<string, any>();
  props.records.forEach((record: any) => {
    const key =
      record.teachingTaskId ?? `${record.courseCode}-${record.taskNumber}`;
    let group = groups.get(key);
    if (!group) {
      group = {
        key,
        courseCode: record.courseCode,
        courseName: record.courseName,
        taskNumber: record.taskNumber,
        teacherNames: [...record.teacherNames],
        records: [],
        presentCount: 0,
        absentCount: 0,
        lateCount: 0,
        leaveCount: 0,
        excusedCount: 0,
        requiredCount: 0,
        attendedCount: 0,
        attendanceRate: null,
        latestAt: 0,
      };
      groups.set(key, group);
    }
    group.records.push(record);
    group.latestAt = Math.max(
      group.latestAt,
      new Date(record.attendanceDate).getTime(),
    );
    const countKey = `${record.status.charAt(0).toLowerCase()}${record.status.slice(1)}Count`;
    if (countKey in group) group[countKey] += 1;
    if (record.status !== "Excused") group.requiredCount += 1;
    if (record.status === "Present" || record.status === "Late")
      group.attendedCount += 1;
  });
  return [...groups.values()]
    .map((group) => ({
      ...group,
      attendanceRate:
        group.requiredCount > 0
          ? Math.round((group.attendedCount * 1000) / group.requiredCount) / 10
          : null,
    }))
    .sort((a, b) => b.latestAt - a.latestAt);
});

function openAppeal(record: any) {
  appealTarget.value = record;
  appealReason.value = "";
  appealDialog.value = true;
}

async function submitAppeal() {
  if (!appealReason.value.trim()) {
    ElMessage.warning(t("attendanceBatch.enterAReasonForTheAppeal"));
    return;
  }
  try {
    await http.post("/attendance/records/appeal", {
      attendanceSheetId: appealTarget.value.attendanceSheetId,
      reason: appealReason.value,
    });
    appealDialog.value = false;
    ElMessage.success(t("attendanceBatch.appealSubmitted"));
    emit("refresh");
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}

function canAppeal(record: any) {
  return record.appealStatus === "None" || record.appealStatus === "Rejected";
}

function formatRate(value: number | null) {
  return value === null
    ? t("studentAttendanceExtra.notAvailable")
    : `${value.toFixed(1)}%`;
}

function rateTone(value: number | null) {
  if (value === null) return "neutral";
  if (value < 80) return "danger";
  if (value < 90) return "warning";
  return "good";
}

function recordDate(value: string) {
  const date = new Date(value);
  return {
    month: new Intl.DateTimeFormat(getDisplayLocale(), {
      month: "short",
    }).format(date),
    day: String(date.getDate()).padStart(2, "0"),
  };
}
</script>

<template>
  <section class="record-head">
    <div>
      <strong>{{ t("attendanceBatch.courseAttendanceRecords") }}</strong>
      <span>{{
        t(
          "attendanceBatch.attendanceRatesAreGroupedByCourseAndIncludeOnlyRecordsSubmittedByTeachers",
        )
      }}</span>
    </div>
    <span>{{
      t("studentAttendanceExtra.coursesCoursesSessionsAttendanceSessions", {
        courses: courseGroups.length,
        sessions: records.length,
      })
    }}</span>
  </section>

  <section v-loading="loading" class="course-archive">
    <article
      v-for="course in courseGroups"
      :key="course.key"
      class="course-record"
    >
      <header>
        <div class="course-identity">
          <span>{{ course.courseCode }} · {{ course.taskNumber }}</span>
          <h3>{{ course.courseName }}</h3>
          <small>{{
            course.teacherNames.join(t("academicPlanning.separator")) ||
            t("studentAttendanceExtra.teacherNotRecorded")
          }}</small>
        </div>
        <div class="course-rate" :class="rateTone(course.attendanceRate)">
          <span>{{ t("attendanceBatch.courseAttendanceRate") }}</span>
          <strong>{{ formatRate(course.attendanceRate) }}</strong>
          <small>{{
            t("studentAttendanceExtra.attendedRequiredSessionsAttended", {
              attended: course.attendedCount,
              required: course.requiredCount,
            })
          }}</small>
        </div>
      </header>

      <div class="course-summary">
        <div>
          <b>{{ course.records.length }}</b
          ><span>{{ t("attendanceBatch.attendanceSessions") }}</span>
        </div>
        <div class="present">
          <b>{{ course.presentCount }}</b
          ><span>{{ t("businessLabels.present") }}</span>
        </div>
        <div class="late">
          <b>{{ course.lateCount }}</b
          ><span>{{ t("businessLabels.late") }}</span>
        </div>
        <div class="absent">
          <b>{{ course.absentCount }}</b
          ><span>{{ t("businessLabels.absent") }}</span>
        </div>
        <div>
          <b>{{ course.leaveCount }}</b
          ><span>{{ t("businessLabels.leave") }}</span>
        </div>
        <div>
          <b>{{ course.excusedCount }}</b
          ><span>{{ t("attendanceBatch.exempt") }}</span>
        </div>
      </div>

      <div class="session-list">
        <div
          v-for="r in course.records"
          :key="r.attendanceSheetId"
          class="session-row"
        >
          <div class="session-date" aria-hidden="true">
            <span>{{ recordDate(r.attendanceDate).month }}</span>
            <strong>{{ recordDate(r.attendanceDate).day }}</strong>
          </div>
          <div class="session-info">
            <strong>{{ r.sheetName }}</strong>
            <span v-if="r.notes">{{ r.notes }}</span>
            <span v-else>{{
              t("attendanceBatch.noNotesForThisAttendanceSession")
            }}</span>
          </div>
          <div class="session-result">
            <el-tag :type="statusColors[r.status]" size="small">
              {{ statusLabels[r.status] }}
            </el-tag>
            <template v-if="r.appealStatus !== 'None'">
              <el-tag
                size="small"
                :type="
                  r.appealStatus === 'Pending'
                    ? 'warning'
                    : r.appealStatus === 'Approved'
                      ? 'success'
                      : 'danger'
                "
              >
                {{ appealStatusLabels[r.appealStatus] }}
              </el-tag>
              <span v-if="r.appealReviewComment" class="review-comment">
                {{ r.appealReviewComment }}
              </span>
            </template>
          </div>
          <el-button
            v-if="
              canAppeal(r) && (r.status === 'Absent' || r.status === 'Late')
            "
            size="small"
            type="warning"
            plain
            :icon="Warning"
            @click="openAppeal(r)"
            >{{ t("attendanceBatch.appeal") }}</el-button
          >
        </div>
      </div>
    </article>
    <el-empty
      v-if="!courseGroups.length"
      :description="t('attendanceBatch.noSubmittedCourseAttendanceRecords')"
    />
  </section>

  <el-dialog
    v-model="appealDialog"
    :title="t('attendanceBatch.attendanceAppeal')"
    width="500px"
  >
    <el-form label-position="top">
      <el-form-item :label="t('attendanceBatch.appealReason')" required>
        <el-input
          v-model="appealReason"
          type="textarea"
          :rows="4"
          maxlength="500"
          show-word-limit
          :placeholder="
            t('attendanceBatch.explainWhyYouAreDisputingThisAttendanceRecord')
          "
        />
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="appealDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" @click="submitAppeal">{{
        t("attendanceBatch.submitAppeal")
      }}</el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.record-head {
  padding: 11px 15px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  border: 1px solid var(--line);
  background: var(--surface-muted);
}
.record-head > div {
  display: grid;
  gap: 1px;
}
.record-head strong {
  color:var(--ink);
  font-size: 14px;
}
.record-head span {
  color: var(--muted);
  font-size: 10px;
}
.course-archive {
  display: grid;
  gap: 14px;
}
.course-record {
  overflow: hidden;
  border: 1px solid #d8e0e9;
  background: white;
}
.course-record > header {
  min-height: 104px;
  display: grid;
  grid-template-columns: minmax(0, 1fr) 176px;
  border-bottom: 1px solid var(--line);
}
.course-identity {
  padding: 18px 20px;
  display: grid;
  align-content: center;
  gap: 2px;
}
.course-identity > span {
  color: #176b87;
  font:
    700 10px/1.2 Consolas,
    monospace;
  letter-spacing: 0.03em;
}
.course-identity h3 {
  margin: 2px 0;
  color:var(--ink);
  font-size: 20px;
  line-height: 1.25;
}
.course-identity small {
  color: var(--muted);
  font-size: 10px;
}
.course-rate {
  padding: 14px 18px;
  display: grid;
  align-content: center;
  color: white;
  background: #17395e;
}
.course-rate > span {
  font-size: 9px;
  font-weight: 800;
  letter-spacing: 0.08em;
  opacity: 0.75;
}
.course-rate strong {
  margin: 3px 0;
  font:
    700 30px/1 "Arial Narrow",
    "Microsoft YaHei",
    sans-serif;
}
.course-rate small {
  font-size: 9px;
  opacity: 0.72;
}
.course-rate.good {
  background: #245f57;
}
.course-rate.warning {
  background: #8b5a18;
}
.course-rate.danger {
  background: #8d403d;
}
.course-rate.neutral {
  background: #526276;
}
.course-summary {
  display: grid;
  grid-template-columns: repeat(6, 1fr);
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.course-summary > div {
  min-width: 0;
  padding: 10px 12px;
  display: grid;
  gap: 2px;
  border-right: 1px solid var(--line);
}
.course-summary > div:last-child {
  border-right: none;
}
.course-summary b {
  color: var(--text-secondary);
  font:
    700 18px/1.1 "Arial Narrow",
    "Microsoft YaHei",
    sans-serif;
}
.course-summary span {
  color: var(--muted);
  font-size: 9px;
}
.course-summary .present b {
  color: #247261;
}
.course-summary .late b {
  color: #a66716;
}
.course-summary .absent b {
  color: #a9433e;
}
.session-list {
  display: grid;
}
.session-row {
  min-height: 68px;
  padding: 9px 14px;
  display: grid;
  grid-template-columns: 46px minmax(160px, 1fr) minmax(120px, auto) auto;
  align-items: center;
  gap: 12px;
  border-bottom: 1px solid var(--line);
}
.session-row:last-child {
  border-bottom: none;
}
.session-date {
  width: 42px;
  height: 46px;
  display: grid;
  align-content: center;
  justify-items: center;
  color: #17395e;
  border: 1px solid #cbd7e3;
  background: #f5f8fb;
}
.session-date span {
  font-size: 8px;
  font-weight: 700;
}
.session-date strong {
  font:
    700 19px/1 "Arial Narrow",
    sans-serif;
  font-variant-numeric: tabular-nums;
}
.session-info {
  min-width: 0;
  display: grid;
  gap: 3px;
}
.session-info strong {
  overflow: hidden;
  color: var(--text-secondary);
  font-size: 12px;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.session-info span,
.review-comment {
  overflow: hidden;
  color: var(--muted);
  font-size: 9px;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.session-result {
  min-width: 0;
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 6px;
  flex-wrap: wrap;
}
.review-comment {
  max-width: 150px;
}

@media (max-width: 720px) {
  .record-head {
    align-items: flex-start;
    flex-direction: column;
    gap: 5px;
  }
  .record-head > span {
    text-align: left;
  }
  .course-record > header {
    grid-template-columns: minmax(0, 1fr) 118px;
  }
  .course-identity {
    padding: 15px 13px;
  }
  .course-identity h3 {
    font-size: 17px;
  }
  .course-rate {
    padding: 12px;
  }
  .course-rate strong {
    font-size: 22px;
  }
  .course-summary {
    grid-template-columns: repeat(3, 1fr);
  }
  .course-summary > div:nth-child(3) {
    border-right: none;
  }
  .course-summary > div:nth-child(-n + 3) {
    border-bottom: 1px solid var(--line);
  }
  .session-row {
    grid-template-columns: 42px minmax(0, 1fr) auto;
    gap: 9px;
  }
  .session-result {
    grid-column: 2 / -1;
    justify-content: flex-start;
  }
  .session-row > .el-button {
    grid-column: 2 / -1;
    width: 100%;
  }
}
</style>
