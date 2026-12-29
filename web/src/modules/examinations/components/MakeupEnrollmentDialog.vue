<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { onBeforeUnmount, ref } from "vue";
import { Search } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();

interface Session {
  id: string;
  teachingTaskId: string;
  courseName: string;
  examDate: string;
  startPeriod: number;
  periodCount: number;
  enrolledCount?: number;
  studentCount: number;
}
defineProps<{
  dateOnlyText: (date: string) => string;
  periodLabel: (session: Session) => string;
}>();
const emit = defineEmits<{ enrolled: [] }>();
const saving = ref(false);
let request = 0;
onBeforeUnmount(() => { request++; });
const enrollmentDialog = ref(false);
const enrollmentSession = ref<Session | null>(null);
const eligibleStudents = ref<{ studentId: string }[]>([]);
const eligibleLoading = ref(false);
const selectedStudentIds = ref<string[]>([]);
function openEnrollment(session: Session) {
  request++;
  eligibleLoading.value = false;
  enrollmentSession.value = session;
  eligibleStudents.value = [];
  selectedStudentIds.value = [];
  enrollmentDialog.value = true;
}
async function loadEligibleStudents() {
  if (!enrollmentSession.value) return;
  const current = ++request;
  selectedStudentIds.value = [];
  eligibleLoading.value = true;
  try {
    const students = (
      await http.get("/makeup-exams/eligible-students", {
        params: { teachingTaskId: enrollmentSession.value.teachingTaskId },
      })
    ).data;
    if (current === request) eligibleStudents.value = students;
  } catch (error) {
    if (current === request) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (current === request) eligibleLoading.value = false;
  }
}
function onEnrollmentSelection(rows: { studentId: string }[]) {
  selectedStudentIds.value = rows.map((r) => r.studentId);
}
async function enrollSelectedStudents() {
  if (saving.value || eligibleLoading.value || !enrollmentSession.value || selectedStudentIds.value.length === 0) return;
  const current = ++request;
  const studentIds = [...selectedStudentIds.value];
  saving.value = true;
  try {
    await http.post(
      `/makeup-exams/sessions/${enrollmentSession.value.id}/enroll`,
      {
        studentIds,
      },
    );
    if (current !== request) return;
    ElMessage.success(
      t("examsScript.enrolled", { count: studentIds.length }),
    );
    enrollmentDialog.value = false;
    emit("enrolled");
  } catch (error) {
    if (current === request) ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ open: openEnrollment });
</script>

<template>
  <el-dialog
    v-model="enrollmentDialog"
    :title="t('examsTemplate.registerMakeupExamStudents')"
    width="700px"
  >
    <div v-if="enrollmentSession">
      <p>
        <b>{{ enrollmentSession.courseName }}</b> ·
        {{ dateOnlyText(enrollmentSession.examDate) }}
        {{ periodLabel(enrollmentSession) }}
      </p>
      <p style="margin-bottom: 12px">
        {{
          t("examsTemplate.currentlyRegisteredCount", {
            count:
              enrollmentSession.enrolledCount ??
              enrollmentSession.studentCount,
          })
        }}
      </p>
      <el-button
        type="primary"
        :icon="Search"
        @click="loadEligibleStudents"
        :loading="eligibleLoading"
        :disabled="saving"
        style="margin-bottom: 12px"
        >{{ t("examsTemplate.checkMakeupEligibility") }}</el-button
      >
      <el-table
        v-if="eligibleStudents.length"
        :data="eligibleStudents"
        @selection-change="onEnrollmentSelection"
        ref="enrollmentTable"
      >
        <el-table-column type="selection" width="40" />
        <el-table-column
          prop="studentNumber"
          :label="t('businessLabels.studentNumber')"
          width="120"
        />
        <el-table-column
          prop="name"
          :label="t('businessLabels.name')"
          width="80"
        />
        <el-table-column
          prop="className"
          :label="t('businessLabels.administrativeClass')"
          width="140"
        />
        <el-table-column
          :label="t('examsTemplate.makeupExamReason')"
          width="100"
        >
          <template #default="scope">
            <span>{{
              scope.row.reason === 1
                ? t("statisticsStatuses.fail")
                : scope.row.reason === 2
                  ? t("dashboard.student.examStatus.Absent")
                  : t("examsTemplate.approvedDeferral")
            }}</span>
          </template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.details')" min-width="120">
          <template #default="scope">
            <span
              v-if="scope.row.reason === 1 && scope.row.totalScore != null"
              >{{
                t("examsTemplate.originalScoreScore", {
                  score: scope.row.totalScore,
                })
              }}</span
            >
            <span v-else-if="scope.row.reason === 3">{{
              t("examsTemplate.deferralApproved")
            }}</span>
            <span v-else>{{
              t("studentCurriculum.examStatuses.Absent")
            }}</span>
          </template>
        </el-table-column>
      </el-table>
      <el-empty
        v-else-if="!eligibleLoading"
        :description="
          t(
            'examsTemplate.noStudentsInThisClassNeedAMakeupExamOrAllEligibleStudentsAreAlreadyRegistered',
          )
        "
      />
    </div>
    <template #footer>
      <el-button @click="enrollmentDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        @click="enrollSelectedStudents"
        :loading="saving"
        :disabled="eligibleLoading || !selectedStudentIds.length"
        >{{
          t("examsTemplate.registerCountSelectedStudents", {
            count: selectedStudentIds.length,
          })
        }}</el-button
      >
    </template>
  </el-dialog>
</template>

<style scoped>
.enrollment-header {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.enrollment-header p {
  margin: 0;
}
</style>
