<script setup lang="ts">
import AttendanceTaskList from "../components/AttendanceTaskList.vue";
import { useAttendanceSelection } from "../composables/useAttendanceSelection";
import AttendanceRecordTable from "../components/AttendanceRecordTable.vue";
import AttendanceSheetDialog from "../components/AttendanceSheetDialog.vue";
import { getDisplayLocale } from "../../../i18n";
import { serverUtcTime, useCheckInClock } from "../composables/useCheckInClock";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, ref } from "vue";
import {
  Check,
  Clock,
  Download,
  Grid,
  Plus,
  Refresh,
  Search,
  Upload,
  Warning,
} from "@element-plus/icons-vue";
import AttendanceStatisticsPanel from "../components/AttendanceStatisticsPanel.vue";
import CheckInQrDialog from "../components/CheckInQrDialog.vue";
import http, { apiErrorMessage } from "../../../api/http";
import { downloadApiFile, importExcel } from "../../../api/excel";
import {
  academicTermLabel,
  academicTermOptionClass,
} from "../../../utils/academicTerms";

const {
  loading, detailLoading, terms, tasks,
  sheets, selectedTask, selectedSheet, sheetDetail,
  termId, taskKeyword, taskClassKeyword, taskPage,
  taskPageSize, taskTotal, sheetKeyword, sheetStatus,
  sheetMethod, sheetPage, sheetPageSize, sheetTotal,
  studentKeyword, classFilter, attentionFilter, changeTaskPage,
  loadTasks, selectTask, resetTaskFilters, resetSheetFilters,
  loadSheets, selectSheet,
} = useAttendanceSelection();

const sheetEditor = ref<InstanceType<typeof AttendanceSheetDialog>>();
const eligibilityDialog = ref(false);
const eligibilityRows = ref<any[]>([]);
const qrDialog = ref<InstanceType<typeof CheckInQrDialog>>();
const { now, remainingTime } = useCheckInClock();
const fileInput = ref<HTMLInputElement>();
const activeMode = ref<"rollcall" | "statistics">("rollcall");

const statusOptions = computed(() => [
  { value: "Present", label: t("teacherAttendanceScript.present") },
  { value: "Absent", label: t("teacherAttendanceScript.absent") },
  { value: "Late", label: t("teacherAttendanceScript.late") },
  { value: "Leave", label: t("teacherAttendanceScript.leave") },
  { value: "Excused", label: t("teacherAttendanceScript.excused") },
]);
const numericStatusNames: Record<number, string> = {
  1: "Present",
  2: "Absent",
  3: "Late",
  4: "Leave",
  5: "Excused",
};
const statusLabels = computed<Record<string, string>>(() =>
  Object.fromEntries(
    statusOptions.value.map((item) => [item.value, item.label]),
  ),
);

async function loadEligibility() {
  try {
    eligibilityRows.value = (await http.get(`/attendance/tasks/${selectedTask.value.id}/exam-eligibility`)).data;
    eligibilityDialog.value = true;
  } catch (error) { ElMessage.error(apiErrorMessage(error)); }
}

async function reviewEligibility(row: any, cancelled: boolean) {
  try {
    const result = await ElMessageBox.prompt(
      t(cancelled ? 'examEligibility.cancelPrompt' : 'examEligibility.exemptPrompt', { name: row.name }),
      t('examEligibility.confirm'), { inputType: 'textarea', inputValidator: (value: string) => !!value?.trim() || t('examEligibility.commentRequired') });
    await http.put(`/attendance/tasks/${selectedTask.value.id}/exam-eligibility/${row.studentId}`, { cancelled, comment: result.value });
    await loadEligibility();
    ElMessage.success(t('examEligibility.saved'));
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)); }
}

async function changePeriodCount() {
  try {
    const result = await ElMessageBox.prompt(t('examEligibility.periodPrompt'), t('examEligibility.editPeriods'), {
      inputValue: String(sheetDetail.value.sheet.periodCount), inputPattern: /^(?:[1-9]|1\d|2[0-4])$/, inputErrorMessage: t('examEligibility.periodError'),
    });
    await http.put(`/attendance/sheets/${selectedSheet.value.id}/period-count`, { periodCount: Number(result.value) });
    await selectSheet(selectedSheet.value);
    await loadSheets();
    ElMessage.success(t('examEligibility.saved'));
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)); }
}

async function onSheetCreated(data: { id: string; checkInMethod: string }) {
  const task = selectedTask.value;
  await selectTask(task);
  if (selectedTask.value?.id !== task.id) return;
  const sheet = sheets.value.find((item) => item.id === data.id);
  if (!sheet) return;
  await selectSheet(sheet);
  if (data.checkInMethod === "QrCode" && selectedSheet.value?.id === data.id)
    await qrDialog.value?.show();
}

function isOnlineMethod(method: string | number) {
  return (
    method === "QrCode" || method === "Location" || method === 2 || method === 3
  );
}

function methodLabel(method: string | number) {
  if (method === "QrCode" || method === 2)
    return t("teacherAttendanceScript.qrCodeCheckIn");
  if (method === "Location" || method === 3)
    return t("teacherAttendanceScript.locationCheckIn");
  return t("teacherAttendanceScript.teacherRollCall");
}

function isQrCode(method: string | number) {
  return method === "QrCode" || method === 2;
}

function isCheckInOpen(sheet: any) {
  if (!sheet || !isDraft(sheet.status) || !isOnlineMethod(sheet.checkInMethod))
    return false;
  const start = serverUtcTime(sheet.checkInStartsAt);
  const end = serverUtcTime(sheet.checkInEndsAt);
  return start <= now.value && now.value < end;
}

function remainingLabel(sheet: { checkInEndsAt?: string }) {
  if (!sheet?.checkInEndsAt) return "";
  const time = remainingTime(sheet.checkInEndsAt);
  return time
    ? t("teacherAttendanceScript.countdown", time)
    : t("teacherAttendanceScript.checkInHasEnded");
}

async function closeCheckIn() {
  if (!sheetDetail.value?.sheet) return;
  try {
    await ElMessageBox.confirm(
      t(
        "teacherAttendanceScript.afterEndingCheckInStudentsCanNoLongerCheckInByQRCodeOrLocationTeachersCanStillAdjustTheList",
      ),
      t("teacherAttendanceScript.endCheckInEarly"),
      {
        type: "warning",
        confirmButtonText: t("teacherAttendanceScript.endCheckIn"),
        cancelButtonText: t("teacherAttendanceScript.continueCheckIn"),
      },
    );
    await http.post(
      `/attendance/sheets/${sheetDetail.value.sheet.id}/close-check-in`,
    );
    ElMessage.success(t("teacherAttendanceScript.checkInHasEnded"));
    qrDialog.value?.close();
    await selectTask(selectedTask.value);
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function saveRecords() {
  if (!sheetDetail.value) return;
  try {
    await http.put(`/attendance/sheets/${sheetDetail.value.sheet.id}/records`, {
      records: sheetDetail.value.sheet.records.map((record: any) => ({
        studentId: record.studentId,
        status: record.status,
        notes: record.notes,
      })),
    });
    ElMessage.success(t("attendanceBatch.attendanceRecordsSaved"));
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function submitSheet() {
  try {
    await http.post(`/attendance/sheets/${sheetDetail.value.sheet.id}/submit`);
    ElMessage.success(t("attendanceBatch.attendanceSheetSubmitted"));
    await selectTask(selectedTask.value);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function removeSheet(sheet: any) {
  try {
    await ElMessageBox.confirm(
      t("teacherAttendanceScript.deleteQuestion", { name: sheet.name }),
      t("teacherAttendanceScript.deleteAttendanceSheet"),
      {
        type: "warning",
        confirmButtonText: t("teacherAttendanceScript.delete"),
        cancelButtonText: t("teacherAttendanceScript.cancel"),
      },
    );
    await http.delete(`/attendance/sheets/${sheet.id}`);
    ElMessage.success(t("attendanceBatch.attendanceSheetDeleted"));
    await selectTask(selectedTask.value);
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

function chooseImportFile() {
  fileInput.value?.click();
}

async function handleImport(event: Event) {
  const input = event.target as HTMLInputElement;
  const file = input.files?.[0];
  input.value = "";
  if (!file || !sheetDetail.value) return;
  try {
    const { data } = await importExcel(
      `/attendance/sheets/${sheetDetail.value.sheet.id}/import`,
      file,
    );
    ElMessage.success(
      t("teacherAttendanceScript.updated", { count: data.updated }),
    );
    await selectSheet(selectedSheet.value);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function exportSheet() {
  if (!selectedSheet.value) return;
  try {
    await downloadApiFile(
      `/attendance/sheets/${selectedSheet.value.id}/export.xlsx`,
      t("teacherAttendanceScript.sheetFile", {
        name: selectedSheet.value.name,
      }),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function normalizeStatus(status: string | number) {
  return typeof status === "number" ? numericStatusNames[status] : status;
}

function statusLabel(status: string | number) {
  return (
    statusLabels.value[normalizeStatus(status)] ??
    t("teacherAttendanceScript.unknown")
  );
}

function isSubmitted(status: string | number) {
  return normalizeStatus(status) === "Submitted" || status === 2;
}

function isDraft(status: string | number) {
  return normalizeStatus(status) === "Draft" || status === 1;
}

</script>

<template>
  <div class="page-stack attendance-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.attendance') }}</span>
        <h2>{{ t("dashboard.admin.actions.attendance.label") }}</h2>
        <p>
          {{
            t(
              "attendanceBatch.takeAttendanceAndMonitorEachStudentSAttendanceInThisCourse",
            )
          }}
        </p>
      </div>
      <el-button :icon="Refresh" @click="() => loadTasks()">{{
        t("businessLabels.refresh")
      }}</el-button>
    </section>

    <section class="attendance-toolbar">
      <el-input
        v-model="taskKeyword"
        clearable
        :placeholder="t('attendanceBatch.courseTaskNumberOrTeachingClass')"
        @keyup.enter="loadTasks(true)"
        @clear="loadTasks(true)"
      />
      <el-select
        v-model="termId"
        clearable
        :placeholder="t('businessLabels.allTerms')"
        @change="loadTasks(true)"
      >
        <el-option
          v-for="term in terms"
          :key="term.id"
          :label="academicTermLabel(term)"
          :value="term.id"
          :class="academicTermOptionClass(term)"
        />
      </el-select>
      <el-input
        v-model="taskClassKeyword"
        clearable
        :placeholder="t('attendanceBatch.administrativeClassMajorOrClassCode')"
        @keyup.enter="loadTasks(true)"
        @clear="loadTasks(true)"
      />
      <el-button :icon="Search" @click="loadTasks(true)">{{
        t("businessLabels.search")
      }}</el-button>
      <el-button :icon="Refresh" @click="resetTaskFilters">{{
        t("businessLabels.reset")
      }}</el-button>
      <span>{{
        t("teacherAttendanceTemplate.countTeachingClasses", {
          count: taskTotal,
        })
      }}</span>
      <el-radio-group v-model="activeMode" class="mode-switch" size="small">
        <el-radio-button value="rollcall">{{
          t("attendanceBatch.attendanceRecords")
        }}</el-radio-button>
        <el-radio-button value="statistics">{{
          t("attendanceBatch.courseStatistics")
        }}</el-radio-button>
      </el-radio-group>
      <el-button v-if="selectedTask" size="small" @click="loadEligibility">{{ t('examEligibility.title') }}</el-button>
    </section>

    <section
      class="attendance-workspace"
      :class="{ 'statistics-mode': activeMode === 'statistics' }"
      v-loading="loading"
    >
      <AttendanceTaskList
        :tasks="tasks"
        :selected-task="selectedTask"
        :task-total="taskTotal"
        :task-page="taskPage"
        :task-page-size="taskPageSize"
        @select="selectTask"
        @page="changeTaskPage"
      />

      <template v-if="activeMode === 'rollcall'">
        <main class="attendance-detail">
          <template v-if="!selectedTask">
            <el-empty :description="t('teacherRoster.selectTask')" />
          </template>
          <template v-else>
            <header class="attendance-subhead">
              <div>
                <strong>{{ selectedTask.courseName }}</strong>
                <span>{{
                  t("teacherAttendanceTemplate.taskCountStudents", {
                    task: selectedTask.taskNumber,
                    count: selectedTask.studentCount,
                  })
                }}</span>
              </div>
              <el-button
                type="primary"
                :icon="Plus"
                :disabled="selectedTask.status !== 'Published'"
                @click="sheetEditor?.open()"
                >{{ t("attendanceBatch.newAttendanceSheet") }}</el-button
              >
            </header>
            <div class="attendance-sheet-filters">
              <el-input
                v-model="sheetKeyword"
                clearable
                :placeholder="t('attendanceBatch.attendanceSheetNameOrNotes')"
                @keyup.enter="loadSheets(true)"
                @clear="loadSheets(true)"
              />
              <el-select
                v-model="sheetStatus"
                clearable
                :placeholder="t('businessLabels.allStatus')"
                @change="loadSheets(true)"
              >
                <el-option :label="t('businessLabels.draft')" value="Draft" />
                <el-option
                  :label="t('attendanceBatch.submitted')"
                  value="Submitted"
                />
              </el-select>
              <el-select
                v-model="sheetMethod"
                clearable
                :placeholder="t('otherExams.allMetrics')"
                @change="loadSheets(true)"
              >
                <el-option
                  :label="t('attendanceBatch.teacherRollCall')"
                  value="Manual"
                />
                <el-option
                  :label="t('attendanceBatch.qrCheckIn')"
                  value="QrCode"
                />
                <el-option
                  :label="t('attendanceBatch.locationCheckIn')"
                  value="Location"
                />
              </el-select>
              <el-button :icon="Search" @click="loadSheets(true)">{{
                t("businessLabels.filter")
              }}</el-button>
              <el-button :icon="Refresh" @click="resetSheetFilters">{{
                t("businessLabels.reset")
              }}</el-button>
            </div>
            <div class="attendance-sheet-list">
              <button
                v-for="sheet in sheets"
                :key="sheet.id"
                type="button"
                :class="{ active: selectedSheet?.id === sheet.id }"
                @click="selectSheet(sheet)"
              >
                <div>
                  <b>
                    {{ sheet.name }}
                    <span
                      v-if="isOnlineMethod(sheet.checkInMethod)"
                      class="method-mark"
                      >{{ methodLabel(sheet.checkInMethod) }}</span
                    >
                  </b>
                  <span>{{
                    new Date(sheet.attendanceDate).toLocaleDateString(
                      getDisplayLocale(),
                    )
                  }}</span>
                </div>
                <div class="sheet-stats">
                  <span
                    v-if="isOnlineMethod(sheet.checkInMethod)"
                    class="checked-in"
                    >{{ t("studentAttendanceExtra.checkedIn") }}
                    {{ sheet.checkedInCount }}</span
                  >
                  <span class="present"
                    >{{ t("businessLabels.present") }}
                    {{ sheet.presentCount }}</span
                  >
                  <span class="absent" v-if="sheet.absentCount"
                    >{{ t("businessLabels.absent") }}
                    {{ sheet.absentCount }}</span
                  >
                  <span class="late" v-if="sheet.lateCount"
                    >{{ t("businessLabels.late") }} {{ sheet.lateCount }}</span
                  >
                  <span class="leave" v-if="sheet.leaveCount"
                    >{{ t("businessLabels.leave") }}
                    {{ sheet.leaveCount }}</span
                  >
                </div>
                <i>{{
                  isSubmitted(sheet.status)
                    ? t("experimentGradeTemplate.submitted")
                    : t("adjustmentBatch.draft")
                }}</i>
                <el-button
                  v-if="isDraft(sheet.status)"
                  link
                  type="danger"
                  size="small"
                  @click.stop="removeSheet(sheet)"
                  >{{ t("businessLabels.delete") }}</el-button
                >
              </button>
              <el-empty
                v-if="!sheets.length"
                :description="
                  t(
                    'attendanceBatch.noAttendanceSheetsYetUseTheButtonAboveToCreateOne',
                  )
                "
              />
            </div>
            <el-pagination
              v-if="sheetTotal > sheetPageSize"
              small
              background
              layout="total, prev, pager, next"
              :current-page="sheetPage"
              :page-size="sheetPageSize"
              :total="sheetTotal"
              @current-change="
                (page: number) => {
                  sheetPage = page;
                  loadSheets();
                }
              "
            />
          </template>
        </main>

        <aside
          v-if="sheetDetail"
          class="attendance-panel"
          v-loading="detailLoading"
        >
          <header>
            <div>
              <strong>{{ sheetDetail.sheet.name }}</strong>
              <span
                >{{ sheetDetail.sheet.courseCode }} ·
                {{ sheetDetail.sheet.taskNumber }}</span
              >
              <small>
                {{
                  new Date(sheetDetail.sheet.attendanceDate).toLocaleDateString(
                    getDisplayLocale(),
                  )
                }}
                · {{ methodLabel(sheetDetail.sheet.checkInMethod) }} ·
                {{
                  isSubmitted(sheetDetail.sheet.status)
                    ? t("experimentGradeTemplate.submitted")
                    : t("adjustmentBatch.draft")
                }}
              </small>
            </div>
            <div class="panel-actions">
              <el-button v-if="sheetDetail.canManagePeriods" size="small" @click="changePeriodCount">{{ t('examEligibility.periodEdit', { count: sheetDetail.sheet.periodCount }) }}</el-button>
              <el-button
                v-if="
                  sheetDetail.canEdit &&
                  isQrCode(sheetDetail.sheet.checkInMethod)
                "
                size="small"
                :icon="Grid"
                @click="qrDialog?.show()"
                >{{ t("attendanceBatch.showCheckInCode") }}</el-button
              >
              <el-button
                v-if="sheetDetail.canEdit && isCheckInOpen(sheetDetail.sheet)"
                size="small"
                type="warning"
                plain
                @click="closeCheckIn"
                >{{ t("attendanceBatch.endEarly") }}</el-button
              >
              <el-button
                v-if="sheetDetail.canEdit"
                size="small"
                :icon="Upload"
                @click="chooseImportFile"
                >{{ t("attendanceBatch.importExcel") }}</el-button
              >
              <input
                ref="fileInput"
                class="visually-hidden"
                type="file"
                accept=".xlsx"
                @change="handleImport"
              />
              <el-button size="small" :icon="Download" @click="exportSheet">{{
                t("teacherRoster.export")
              }}</el-button>
              <el-button
                v-if="sheetDetail.canEdit"
                type="primary"
                size="small"
                :icon="Check"
                @click="saveRecords"
                >{{ t("businessLabels.save") }}</el-button
              >
              <el-button
                v-if="sheetDetail.canEdit"
                type="success"
                size="small"
                @click="submitSheet"
                >{{ t("businessLabels.submit") }}</el-button
              >
            </div>
          </header>
          <div
            v-if="isOnlineMethod(sheetDetail.sheet.checkInMethod)"
            class="check-in-console"
            :class="{ open: isCheckInOpen(sheetDetail.sheet) }"
          >
            <div class="check-in-signal">
              <span />
              {{
                isCheckInOpen(sheetDetail.sheet)
                  ? t("teacherAttendanceTemplate.checkInInProgress")
                  : t("studentAttendanceExtra.checkInEnded")
              }}
            </div>
            <strong>
              {{ sheetDetail.sheet.checkedInCount }}
              <small>{{
                t("teacherAttendanceTemplate.countStudentsCheckedIn", {
                  count: sheetDetail.sheet.records.length,
                })
              }}</small>
            </strong>
            <p>
              <Clock />
              {{ remainingLabel(sheetDetail.sheet) }}
              <template v-if="sheetDetail.sheet.locationRadiusMeters">
                {{
                  t(
                    "teacherAttendanceTemplate.validWithinRadiusMOfTheCheckInPoint",
                    { radius: sheetDetail.sheet.locationRadiusMeters },
                  )
                }}
              </template>
            </p>
            <p
              v-if="sheetDetail.sheet.riskSummary?.riskStudentCount"
              class="risk-summary"
            >
              <Warning />
              {{
                t(
                  "teacherAttendanceTemplate.riskStudentsHaveCheckInRiskSignalsIncludingSharedSharingDevices",
                  {
                    risk: sheetDetail.sheet.riskSummary.riskStudentCount,
                    shared:
                      sheetDetail.sheet.riskSummary.sharedDeviceStudentCount,
                  },
                )
              }}
            </p>
          </div>
          <AttendanceRecordTable
            v-model:records="sheetDetail.sheet.records"
            :can-edit="sheetDetail.canEdit"
            :online="isOnlineMethod(sheetDetail.sheet.checkInMethod)"
            :status-options="statusOptions"
            :normalize-status="normalizeStatus"
            :status-label="statusLabel"
            :method-label="methodLabel"
          />
        </aside>
      </template>

      <AttendanceStatisticsPanel
        v-else
        v-model:student-keyword="studentKeyword"
        v-model:class-filter="classFilter"
        v-model:attention-filter="attentionFilter"
        :selected-task="selectedTask"
        :normalize-status="normalizeStatus"
        :status-label="statusLabel"
      />
    </section>

    <el-dialog v-model="eligibilityDialog" :title="t('examEligibility.title')" width="900px">
      <p>{{ t('examEligibility.explanation') }}</p>
      <el-table :data="eligibilityRows" max-height="500">
        <el-table-column prop="studentNumber" :label="t('businessLabels.studentNumber')" width="125" />
        <el-table-column prop="name" :label="t('businessLabels.name')" width="100" />
        <el-table-column prop="className" :label="t('businessLabels.administrativeClass')" min-width="120" />
        <el-table-column :label="t('examEligibility.hours')" width="175"><template #default="{ row }">{{ row.absentPeriods }} / {{ row.leavePeriods }} / {{ row.totalHours }}</template></el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="130"><template #default="{ row }">{{ t(row.cancelled === true ? 'examEligibility.cancelled' : row.cancelled === false ? 'examEligibility.exempted' : row.eligibleForReview ? 'examEligibility.pending' : 'examEligibility.normal') }}</template></el-table-column>
        <el-table-column :label="t('businessLabels.actions')" width="180"><template #default="{ row }"><el-button v-if="row.eligibleForReview && row.cancelled !== true" link type="danger" @click="reviewEligibility(row, true)">{{ t('examEligibility.cancel') }}</el-button><el-button v-if="row.eligibleForReview || row.cancelled === true" link type="primary" @click="reviewEligibility(row, false)">{{ t('examEligibility.restore') }}</el-button></template></el-table-column>
      </el-table>
    </el-dialog>
    <AttendanceSheetDialog
      v-if="selectedTask"
      :key="selectedTask.id"
      ref="sheetEditor"
      :task-id="selectedTask.id"
      @created="onSheetCreated"
    />
    <CheckInQrDialog
      ref="qrDialog"
      :sheet="sheetDetail?.sheet"
      :open="isCheckInOpen(sheetDetail?.sheet)"
      :now="now"
      @end="closeCheckIn"
    />
  </div>
</template>

<style scoped>
.attendance-toolbar {
  min-height: 56px;
  padding: 10px 16px;
  display: flex;
  align-items: center;
  gap: 12px;
  border: 1px solid var(--line);
  background: var(--surface-muted);
}
.attendance-toolbar .el-input,
.attendance-toolbar .el-select {
  width: 220px;
}
.attendance-toolbar > span {
  color: var(--muted);
  font-size: 12px;
}
.mode-switch {
  margin-left: auto;
}
.attendance-workspace {
  display: grid;
  grid-template-columns: 260px minmax(0, 1fr) 420px;
  min-height: 500px;
  border: 1px solid var(--line);
  background: white;
}
.attendance-workspace.statistics-mode {
  grid-template-columns: 260px minmax(0, 1fr);
}
.attendance-detail {
  display: flex;
  flex-direction: column;
  min-width: 0;
  border-right: 1px solid var(--line);
}
.attendance-subhead {
  padding: 14px 18px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.attendance-subhead strong {
  font-size: 15px;
}
.attendance-subhead span {
  color: var(--muted);
  font-size: 11px;
  display: block;
}
.attendance-sheet-list {
  flex: 1;
  overflow-y: auto;
}
.attendance-sheet-filters {
  display: flex;
  gap: 8px;
  padding: 10px 14px;
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.attendance-sheet-filters .el-input {
  flex: 1;
  min-width: 140px;
}
.attendance-sheet-filters .el-select {
  width: 115px;
}
.attendance-detail :deep(.el-pagination) {
  justify-content: center;
  padding: 10px;
  border-top: 1px solid var(--line);
}
.attendance-sheet-list > button {
  width: 100%;
  padding: 12px 16px;
  border: none;
  border-bottom: 1px solid var(--line);
  background: none;
  cursor: pointer;
  text-align: left;
  display: grid;
  gap: 6px;
  transition: background 0.15s;
}
.attendance-sheet-list > button:hover {
  background: var(--surface-muted);
}
.attendance-sheet-list > button.active {
  padding-left: 13px;
  color: var(--indigo);
  background: var(--selection-surface);
  border-left: 3px solid var(--selection-border);
}
.attendance-sheet-list > button > div {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
}
.attendance-sheet-list > button b {
  font-size: 14px;
}
.attendance-sheet-list > button span {
  color: var(--muted);
  font-size: 11px;
}
.method-mark {
  margin-left: 5px;
  padding: 2px 5px;
  color: #176b87 !important;
  font-size: 9px !important;
  font-weight: 700;
  vertical-align: middle;
  border: 1px solid #b9d5dc;
  background: #edf7f8;
}
.attendance-sheet-list > button i {
  color: var(--indigo);
  font-size: 10px;
  font-weight: 700;
  font-style: normal;
}
.sheet-stats {
  display: flex;
  gap: 8px;
  flex-wrap: wrap;
}
.sheet-stats span {
  font-size: 10px !important;
  font-weight: 700;
}
.sheet-stats .present {
  color: #2d8975;
}
.sheet-stats .checked-in {
  color: #176b87;
}
.sheet-stats .absent {
  color: #b34e48;
}
.sheet-stats .late {
  color: #c78724;
}
.sheet-stats .leave {
  color: #79579a;
}
.attendance-panel {
  overflow-y: auto;
  max-height: 720px;
}
.attendance-panel > header {
  padding: 14px 16px;
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.attendance-panel > header strong {
  font-size: 15px;
  display: block;
}
.attendance-panel > header span {
  color: var(--muted);
  font-size: 10px;
}
.attendance-panel > header small {
  color: var(--indigo);
  font-size: 10px;
  display: block;
}
.panel-actions {
  display: flex;
  gap: 6px;
  margin-top: 8px;
  flex-wrap: wrap;
}
.check-in-console {
  padding: 13px 15px;
  display: grid;
  gap: 4px;
  color:var(--muted);
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.check-in-console.open {
  color: #d8f4ec;
  border-color: #21506d;
  background: #17395e;
}
.check-in-signal {
  display: flex;
  align-items: center;
  gap: 7px;
  font-size: 10px;
  font-weight: 800;
  letter-spacing: 0.08em;
}
.check-in-signal > span {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: #94a3b8;
}
.check-in-console.open .check-in-signal > span {
  background: #4fe0b1;
  box-shadow: 0 0 0 4px rgba(79, 224, 177, 0.14);
}
.check-in-console > strong {
  color:var(--ink);
  font:
    700 30px/1.1 "Arial Narrow",
    "Microsoft YaHei",
    sans-serif;
}
.check-in-console.open > strong {
  color: white;
}
.check-in-console > strong small {
  font-size: 11px;
  font-weight: 500;
}
.check-in-console > p {
  margin: 0;
  display: flex;
  align-items: center;
  gap: 5px;
  font-size: 10px;
}
.check-in-console > p svg {
  width: 12px;
}
.risk-summary {
  color: #ffdbb0 !important;
  font-weight: 700;
}
@media (prefers-reduced-motion: reduce) {
  .attendance-sheet-list > button {
    transition: none;
  }
}

@media (max-width: 1100px) {
  .attendance-workspace,
  .attendance-workspace.statistics-mode {
    grid-template-columns: 1fr;
  }
  .attendance-detail {
    border-right: none;
  }
  .attendance-sheet-list {
    max-height: 240px;
  }
  .attendance-panel {
    max-height: 440px;
  }
}

@media (max-width: 720px) {
  .attendance-toolbar {
    align-items: stretch;
    flex-wrap: wrap;
  }
  .attendance-toolbar .el-input,
  .attendance-toolbar .el-select {
    width: 100%;
  }
  .attendance-sheet-filters {
    flex-wrap: wrap;
  }
  .attendance-sheet-filters .el-input,
  .attendance-sheet-filters .el-select {
    width: 100%;
    flex-basis: 100%;
  }
  .attendance-toolbar > span {
    align-self: center;
  }
  .mode-switch {
    margin-left: auto;
  }
}
</style>
