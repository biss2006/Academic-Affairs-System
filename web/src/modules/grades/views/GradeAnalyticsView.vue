<script setup lang="ts">
import { getDisplayLocale } from "../../../i18n"
import GradeRefreshDialog from "../components/GradeRefreshDialog.vue"
import AnalyticsDiscussion from "../components/AnalyticsDiscussion.vue"
import { formatScore as number } from "../composables/useGradeCharts"
import ClassAnalyticsCharts from "../components/ClassAnalyticsCharts.vue"
import { Download, Refresh, Search, Setting } from "@element-plus/icons-vue"
import { academicTermLabel } from "../../../utils/academicTerms"
import AnalyticsList from "../components/AnalyticsList.vue"
import CourseAnalyticsDetails from "../components/CourseAnalyticsDetails.vue"
import { useGradeAnalyticsPage } from '../composables/useGradeAnalyticsPage'

const {
  t, terms, colleges, canManageSchedule, canViewCourseOverview, analysisMode, classes, selected,
  report, termId, keyword, collegeId, teacherKeyword, riskOnly, page, total, courses,
  selectedCourse, courseReport, courseTotal, coursePage, courseReportLoading, courseExporting,
  pageSize, loading, reportLoading, exporting, refreshDialog, historyMetric, draftContent,
  draftAnonymous, discussionRevision, summary, commentCourseId, commentCourseName, loadClasses,
  loadCourses, loadCourseReport, exportCourseWordReport, switchAnalysisMode, reloadCurrent,
  resetFilters, loadReport, refreshStatistics, exportWordReport,
} = useGradeAnalyticsPage()
</script>

<template>
  <div class="page-stack grade-analytics">
    <section class="page-intro analytics-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.teachingClassAnalytics') }}</span>
        <h2>{{ t("workflowBatch.teachingClassGradeAnalysis") }}</h2>
        <p>
          {{
            t(
              "workflowBatch.compareThisTeachingClassWithOtherClassesStudentGroupsAndHistoricalResultsOnlyPublishedGradesAreIncluded",
            )
          }}
        </p>
      </div>
      <div class="intro-actions">
        <el-button
          v-if="canManageSchedule"
          :icon="Setting"
          @click="refreshDialog?.open()"
          >{{ t("workflowBatch.scheduledRefreshSettings") }}</el-button
        >
        <el-button :icon="Refresh" @click="refreshStatistics">{{
          t("workflowBatch.recalculateThisTeachingClass")
        }}</el-button>
      </div>
    </section>

    <el-radio-group
      v-if="canViewCourseOverview"
      v-model="analysisMode"
      class="analysis-mode"
      @change="switchAnalysisMode(analysisMode)"
    >
      <el-radio-button value="classes">{{
        t("workflowBatch.teachingClassAnalysis")
      }}</el-radio-button>
      <el-radio-button value="courses">{{
        t("workflowBatch.courseWideAnalysis")
      }}</el-radio-button>
    </el-radio-group>

    <GradeRefreshDialog v-if="canManageSchedule" ref="refreshDialog" />

    <section class="filter-bar">
      <el-select
        v-model="termId"
        clearable
        :placeholder="t('businessLabels.allTerms')"
        style="width: 240px"
        @change="reloadCurrent(true)"
      >
        <el-option
          v-for="term in terms"
          :key="term.id"
          :label="academicTermLabel(term)"
          :value="term.id"
        />
      </el-select>
      <el-select
        v-model="collegeId"
        clearable
        :placeholder="t('courses.allColleges')"
        style="width: 190px"
        @change="reloadCurrent(true)"
      >
        <el-option
          v-for="college in colleges"
          :key="college.id"
          :label="college.name"
          :value="college.id"
        />
      </el-select>
      <el-input
        v-model="keyword"
        clearable
        :placeholder="
          analysisMode === 'courses'
            ? t('gradeAnalysisTemplate.courseNameOrCode')
            : t('gradeAnalysisTemplate.courseOrTeachingClassNameOrNumber')
        "
        :prefix-icon="Search"
        @keyup.enter="reloadCurrent(true)"
      />
      <el-input
        v-if="analysisMode === 'classes'"
        v-model="teacherKeyword"
        clearable
        :placeholder="t('batchBusiness.instructorNameOrEmployeeNumber')"
        :prefix-icon="Search"
        @keyup.enter="loadClasses(true)"
        @clear="loadClasses(true)"
      />
      <el-checkbox v-model="riskOnly" @change="reloadCurrent(true)">{{
        t(
          analysisMode === "courses"
            ? "gradeAnalysisTemplate.showFlaggedCoursesOnly"
            : "gradeAnalysisTemplate.showFlaggedClassesOnly",
        )
      }}</el-checkbox>
      <el-button type="primary" @click="reloadCurrent(true)">{{
        t("businessLabels.search")
      }}</el-button>
      <el-button :icon="Refresh" @click="resetFilters">{{
        t("businessLabels.reset")
      }}</el-button>
    </section>

    <section v-if="analysisMode === 'classes'" class="analytics-shell">
      <AnalyticsList
        v-model:page="page"
        :title="t('workflowBatch.availableTeachingClasses')"
        :items="classes"
        :selected-id="selected?.gradeSheetId"
        :loading="loading"
        :total="total"
        :page-size="pageSize"
        @select-class="loadReport"
        @paginate="loadClasses()"
      />

      <main class="analysis-canvas" v-loading="reportLoading">
        <el-empty
          v-if="!selected"
          :description="t('workflowBatch.selectATeachingClassToViewAnalysis')"
        />
        <el-alert
          v-else-if="report?.isRefreshing"
          type="info"
          :closable="false"
          :title="
            t(
              'workflowBatch.statisticsForThisTeachingClassAreBeingGeneratedRefreshLater',
            )
          "
        />
        <template v-else-if="report && summary">
          <header class="report-heading">
            <div>
              <span
                >{{ report.courseCode }} · {{ report.taskNumber }} ·
                {{ report.termName }}</span
              >
              <h3>{{ report.courseName }}</h3>
              <p>
                {{
                  t("gradeAnalysisTemplate.nameDataUpdatedTime", {
                    name: report.taskName,
                    time: new Date(summary.calculatedAt).toLocaleString(
                      getDisplayLocale(),
                    ),
                  })
                }}
              </p>
            </div>
            <div class="report-actions">
              <el-button
                type="primary"
                plain
                :icon="Download"
                :loading="exporting"
                @click="exportWordReport"
                >{{ t("workflowBatch.exportWordReport") }}</el-button
              >
              <div class="sample-stamp">
                <b>{{ summary.studentCount }}</b
                ><span>{{ t("workflowBatch.validGrades") }}</span>
              </div>
            </div>
          </header>

          <section class="kpi-strip">
            <article>
              <span>{{ t("courseStats.average") }}</span
              ><strong>{{ number(summary.averageScore) }}</strong
              ><small>{{ t("workflowBatch.allValidGrades") }}</small>
            </article>
            <article>
              <span>{{ t("workflowBatch.median") }}</span
              ><strong>{{ number(summary.medianScore) }}</strong
              ><small>{{ t("workflowBatch.lessSensitiveToOutliers") }}</small>
            </article>
            <article>
              <span>{{ t("workflowBatch.standardDeviation") }}</span
              ><strong>{{ number(summary.standardDeviation, 2) }}</strong
              ><small>{{
                t("workflowBatch.aHigherValueIndicatesMoreDispersedScores")
              }}</small>
            </article>
            <article>
              <span>{{ t("workflowBatch.highestLowest") }}</span
              ><strong
                >{{ number(summary.highestScore) }} /
                {{ number(summary.lowestScore) }}</strong
              ><small>{{
                t("gradeAnalysisTemplate.scoreRangeValue", {
                  value: number(summary.highestScore - summary.lowestScore),
                })
              }}</small>
            </article>
            <article>
              <span>{{ t("courseStats.passRate") }}</span
              ><strong>{{ number(summary.passRate) }}%</strong
              ><small
                >{{ summary.passedCount }} / {{ summary.studentCount }}
                {{ t("graduationAudits.people") }}</small
              >
            </article>
            <article>
              <span>{{ t("workflowBatch.excellentRate") }}</span
              ><strong>{{ number(summary.excellentRate) }}%</strong
              ><small>{{
                t("gradeAnalysisTemplate.countStudentsScoredAtLeast90", {
                  count: summary.excellentCount,
                })
              }}</small>
            </article>
          </section>

          <ClassAnalyticsCharts v-model="historyMetric" :report="report" />
        </template>
      </main>
    </section>

    <section v-else class="analytics-shell course-overview-shell">
      <AnalyticsList
        v-model:page="coursePage"
        :title="t('workflowBatch.availableCourses')"
        :items="courses"
        :selected-id="selectedCourse?.courseId"
        :loading="loading"
        :total="courseTotal"
        :page-size="pageSize"
        @select-course="loadCourseReport"
        @paginate="loadCourses()"
      />

      <main class="analysis-canvas" v-loading="courseReportLoading">
        <el-empty
          v-if="!selectedCourse"
          :description="t('workflowBatch.selectACourseToViewOverallAnalysis')"
        />
        <template v-else-if="courseReport?.summary">
          <header class="report-heading">
            <div>
              <span
                >{{ courseReport.summary.courseCode }} ·
                {{ courseReport.summary.collegeName }}</span
              >
              <h3>
                {{
                  t("gradeAnalysisTemplate.nameCourseWideAnalysis", {
                    name: courseReport.summary.courseName,
                  })
                }}
              </h3>
              <p>
                {{
                  t(
                    "gradeAnalysisTemplate.coversTermsTermsAndClassesTeachingClassesOnlyPublishedGradesAreIncluded",
                    {
                      terms: courseReport.summary.termCount,
                      classes: courseReport.summary.teachingClassCount,
                    },
                  )
                }}
              </p>
            </div>
            <div class="report-actions">
              <el-button
                type="primary"
                plain
                :icon="Download"
                :loading="courseExporting"
                @click="exportCourseWordReport"
                >{{ t("workflowBatch.exportWordReport") }}</el-button
              >
              <div class="sample-stamp">
                <b>{{ courseReport.summary.studentCount }}</b
                ><span>{{ t("workflowBatch.validGrades") }}</span>
              </div>
            </div>
          </header>
          <section class="kpi-strip">
            <article>
              <span>{{ t("courseStats.average") }}</span
              ><strong>{{ number(courseReport.summary.averageScore) }}</strong
              ><small>{{ t("workflowBatch.weightedByStudentCount") }}</small>
            </article>
            <article>
              <span>{{ t("courseStats.passRate") }}</span
              ><strong>{{ number(courseReport.summary.passRate) }}%</strong
              ><small
                >{{ courseReport.summary.passedCount }} /
                {{ courseReport.summary.studentCount }}
                {{ t("graduationAudits.people") }}</small
              >
            </article>
            <article>
              <span>{{ t("workflowBatch.excellentRate") }}</span
              ><strong>{{ number(courseReport.summary.excellentRate) }}%</strong
              ><small>{{
                t("gradeAnalysisTemplate.countStudentsScoredAtLeast90", {
                  count: courseReport.summary.excellentCount,
                })
              }}</small>
            </article>
            <article>
              <span>{{ t("workflowBatch.highestLowest") }}</span
              ><strong
                >{{ number(courseReport.summary.highestScore) }} /
                {{ number(courseReport.summary.lowestScore) }}</strong
              ><small>{{
                t("gradeAnalysisTemplate.scoreRangeValue", {
                  value: number(
                    courseReport.summary.highestScore -
                      courseReport.summary.lowestScore,
                  ),
                })
              }}</small>
            </article>
            <article>
              <span>{{ t("workflowBatch.teachingClasses") }}</span
              ><strong>{{ courseReport.summary.teachingClassCount }}</strong
              ><small>{{ t("workflowBatch.teachingClassesOffered") }}</small>
            </article>
            <article>
              <span>{{ t("workflowBatch.dataUpdated") }}</span
              ><strong class="date-metric">{{
                new Date(courseReport.summary.calculatedAt).toLocaleDateString(
                  getDisplayLocale(),
                )
              }}</strong
              ><small>{{
                t("workflowBatch.basedOnTheMostRecentRefresh")
              }}</small>
            </article>
          </section>
          <CourseAnalyticsDetails :course-report="courseReport" />
        </template>
      </main>
    </section>

    <AnalyticsDiscussion
      v-if="commentCourseId"
      :key="commentCourseId"
      :course-id="commentCourseId"
      :course-name="commentCourseName"
      :revision="discussionRevision"
      v-model:content="draftContent[commentCourseId]"
      v-model:anonymous="draftAnonymous[commentCourseId]"
    />
  </div>
</template>
<style scoped src="./GradeAnalyticsView.css"></style>
