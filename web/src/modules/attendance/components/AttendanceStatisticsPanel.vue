<script setup lang="ts">
import { Download, Search } from "@element-plus/icons-vue"
import { useAttendanceStatisticsPanel, type AttendanceStatisticsPanelProps, type StudentAttendance } from '../composables/useAttendanceStatisticsPanel'

const props = defineProps<AttendanceStatisticsPanelProps>()
const studentKeyword = defineModel<string>("studentKeyword", { required: true });
const classFilter = defineModel<string>("classFilter", { required: true });
const attentionFilter = defineModel<string>("attentionFilter", { required: true });
const {
  t, statistics, failed, retry, statisticsLoading, classOptions,
  filteredStudents, exportStatistics, distributionClass, formatRate, rateClass, statusShare,
} = useAttendanceStatisticsPanel(props, studentKeyword, classFilter, attentionFilter)
</script>

<template>
  <main class="attendance-statistics" v-loading="statisticsLoading">
    <el-empty
      v-if="!selectedTask"
      :description="
        t('attendanceBatch.selectATeachingClassToViewStatistics')
      "
    />
    <el-button v-else-if="failed" @click="retry++">{{ t("common.reload") }}</el-button>
    <template v-else-if="statistics">
      <header class="statistics-head">
        <div>
          <span>{{ t("attendanceBatch.courseAttendanceRecord") }}</span>
          <strong>{{ statistics.course.courseName }}</strong>
          <small
            >{{ statistics.course.courseCode }} ·
            {{ statistics.course.taskNumber }} ·
            {{ statistics.course.termName }}</small
          >
        </div>
        <el-button
          :icon="Download"
          type="primary"
          plain
          @click="exportStatistics"
        >
          {{ t("attendanceBatch.exportStatisticsToExcel") }}
        </el-button>
      </header>

      <section class="summary-ledger">
        <div class="rate-signal">
          <span>{{
            t("attendanceBatch.overallCourseAttendanceRate")
          }}</span>
          <strong>{{
            formatRate(statistics.summary.overallAttendanceRate)
          }}</strong>
          <small>{{
            t("attendanceBatch.presentAndLateBothCountAsAttendance")
          }}</small>
        </div>
        <div class="summary-facts">
          <div>
            <b>{{ statistics.summary.studentCount }}</b
            ><span>{{ t("attendanceBatch.students") }}</span>
          </div>
          <div>
            <b>{{ statistics.summary.submittedSheetCount }}</b
            ><span>{{ t("attendanceBatch.submittedSessions") }}</span>
          </div>
          <div>
            <b>{{ statistics.summary.perfectAttendanceCount }}</b
            ><span>{{
              t("attendanceBatch.studentsWithPerfectAttendance")
            }}</span>
          </div>
          <div>
            <b>{{ statistics.summary.abnormalStudentCount }}</b
            ><span>{{ t("attendanceBatch.studentsAbsentOrLate") }}</span>
          </div>
        </div>
        <div
          class="status-rail"
          :aria-label="t('attendanceBatch.attendanceStatusDistribution')"
        >
          <span
            v-for="item in statistics.statusDistribution"
            :key="item.status"
            :class="distributionClass(item.status)"
            :style="{ width: statusShare(item.count) }"
            :title="
              t('teacherAttendanceTemplate.labelCountRecords', {
                label: statusLabel(item.status),
                count: item.count,
              })
            "
          />
        </div>
        <p>
          {{
            t(
              "attendanceBatch.onlySubmittedSessionsAreCountedExemptStudentsAreExcludedFromRequiredAttendanceLeaveCountsAsRequiredButNotAttended",
            )
          }}
        </p>
      </section>

      <template v-if="statistics.summary.submittedSheetCount > 0">
        <section class="statistics-charts">
          <article>
            <header>
              <strong>{{
                t("teacherAttendanceTemplate.attendanceStatusDistribution")
              }}</strong>
              <span>{{
                t("teacherAttendanceTemplate.countRecordsTotal", {
                  count: statistics.summary.recordCount,
                })
              }}</span>
            </header>
            <div ref="statusChartEl" class="statistics-chart" />
          </article>
          <article>
            <header>
              <strong>{{
                t("teacherAttendanceTemplate.attendanceRateBySession")
              }}</strong>
              <span>{{
                t("teacherAttendanceTemplate.shownInAttendanceDateOrder")
              }}</span>
            </header>
            <div ref="trendChartEl" class="statistics-chart" />
          </article>
        </section>
      </template>
      <div v-else class="statistics-empty">
        <strong>{{
          t("teacherAttendanceTemplate.noStatisticsAvailableYet")
        }}</strong>
        <span>{{
          t(
            "teacherAttendanceTemplate.statusDistributionAndAttendanceTrendsAppearAfterTheFirstSheetIsSubmitted",
          )
        }}</span>
      </div>

      <section class="student-statistics">
        <header>
          <div>
            <strong>{{
              t("teacherAttendanceTemplate.studentAttendanceDetails")
            }}</strong>
            <span>{{
              t(
                "teacherAttendanceTemplate.showingShownTotalStudentsLowestAttendanceFirst",
                {
                  shown: filteredStudents.length,
                  total: statistics.students.length,
                },
              )
            }}</span>
          </div>
          <div class="student-filters">
            <el-input
              v-model="studentKeyword"
              :prefix-icon="Search"
              clearable
              :placeholder="t('batchBusiness.searchStudentNumberOrName')"
            />
            <el-select
              v-model="classFilter"
              clearable
              :placeholder="t('businessLabels.allClasses')"
            >
              <el-option
                v-for="name in classOptions"
                :key="name"
                :label="name"
                :value="name"
              />
            </el-select>
            <el-select
              v-model="attentionFilter"
              clearable
              :placeholder="t('batchBusiness.allStudents')"
            >
              <el-option
                :label="t('attendanceBatch.studentsAbsentOrLate')"
                value="abnormal"
              />
              <el-option
                :label="t('batchBusiness.attendanceBelow90')"
                value="below90"
              />
            </el-select>
          </div>
        </header>
        <el-table :data="filteredStudents" size="small" max-height="520">
          <el-table-column
            prop="studentNumber"
            :label="t('businessLabels.studentNumber')"
            width="128"
            fixed
          >
            <template #default="{ row }">
              <span class="registry-number">{{ row.studentNumber }}</span>
            </template>
          </el-table-column>
          <el-table-column
            prop="studentName"
            :label="t('businessLabels.name')"
            width="105"
            fixed
          />
          <el-table-column
            prop="className"
            :label="t('businessLabels.administrativeClass')"
            min-width="145"
            show-overflow-tooltip
          />
          <el-table-column
            :label="t('batchBusiness.attendanceRate')"
            min-width="180"
            sortable
            :sort-method="
              (a: StudentAttendance, b: StudentAttendance) =>
                (a.attendanceRate ?? 101) - (b.attendanceRate ?? 101)
            "
          >
            <template #default="{ row }">
              <div
                class="student-rate"
                :class="rateClass(row.attendanceRate)"
              >
                <div>
                  <span :style="{ width: `${row.attendanceRate ?? 0}%` }" />
                </div>
                <b>{{ formatRate(row.attendanceRate) }}</b>
              </div>
            </template>
          </el-table-column>
          <el-table-column
            prop="presentCount"
            :label="t('businessLabels.present')"
            width="72"
            sortable
          />
          <el-table-column
            prop="absentCount"
            :label="t('businessLabels.absent')"
            width="76"
            sortable
          >
            <template #default="{ row }">
              <el-tag v-if="row.absentCount" size="small" type="danger">{{
                row.absentCount
              }}</el-tag>
              <span v-else>0</span>
            </template>
          </el-table-column>
          <el-table-column
            prop="lateCount"
            :label="t('businessLabels.late')"
            width="76"
            sortable
          >
            <template #default="{ row }">
              <el-tag v-if="row.lateCount" size="small" type="warning">{{
                row.lateCount
              }}</el-tag>
              <span v-else>0</span>
            </template>
          </el-table-column>
          <el-table-column
            prop="leaveCount"
            :label="t('businessLabels.leave')"
            width="72"
            sortable
          />
          <el-table-column
            prop="excusedCount"
            :label="t('attendanceBatch.exempt')"
            width="72"
            sortable
          />
          <el-table-column
            prop="requiredCount"
            :label="t('batchBusiness.requiredAttendance')"
            width="72"
            sortable
          />
        </el-table>
      </section>
    </template>
  </main>
</template>
<style scoped src="./AttendanceStatisticsPanel.css"></style>
