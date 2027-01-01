<script setup lang="ts">
import AttendanceTaskList from "../components/AttendanceTaskList.vue"
import AttendanceRecordTable from "../components/AttendanceRecordTable.vue"
import AttendanceSheetDialog from "../components/AttendanceSheetDialog.vue"
import { getDisplayLocale } from "../../../i18n"
import { Check, Clock, Download, Grid, Plus, Refresh, Search, Upload, Warning } from "@element-plus/icons-vue"
import AttendanceStatisticsPanel from "../components/AttendanceStatisticsPanel.vue"
import CheckInQrDialog from "../components/CheckInQrDialog.vue"
import { academicTermLabel, academicTermOptionClass } from "../../../utils/academicTerms"
import { useTeacherAttendancePage } from '../composables/useTeacherAttendancePage'

const {
  t, loading, detailLoading, terms, tasks, sheets, selectedTask, selectedSheet, sheetDetail,
  termId, taskKeyword, taskClassKeyword, taskPage, taskPageSize, taskTotal, sheetKeyword,
  sheetStatus, sheetMethod, sheetPage, sheetPageSize, sheetTotal, studentKeyword, classFilter,
  attentionFilter, changeTaskPage, loadTasks, selectTask, resetTaskFilters, resetSheetFilters,
  loadSheets, selectSheet, sheetEditor, eligibilityDialog, eligibilityRows, qrDialog, now,
  activeMode, statusOptions, loadEligibility, reviewEligibility, changePeriodCount,
  onSheetCreated, isOnlineMethod, methodLabel, isQrCode, isCheckInOpen, remainingLabel,
  closeCheckIn, saveRecords, submitSheet, removeSheet, chooseImportFile, handleImport, exportSheet,
  normalizeStatus, statusLabel, isSubmitted, isDraft,
} = useTeacherAttendancePage()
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
<style scoped src="./TeacherAttendanceView.css"></style>
