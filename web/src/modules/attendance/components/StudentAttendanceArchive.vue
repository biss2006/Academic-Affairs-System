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

<style scoped src="./StudentAttendanceArchive.css"></style>
