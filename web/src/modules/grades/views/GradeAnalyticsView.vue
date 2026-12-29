<script setup lang="ts">
import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";
import GradeRefreshDialog from "../components/GradeRefreshDialog.vue";
import AnalyticsDiscussion from "../components/AnalyticsDiscussion.vue";
import { formatScore as number } from "../composables/useGradeCharts";
import ClassAnalyticsCharts from "../components/ClassAnalyticsCharts.vue";
const { t } = useI18n();
import {
  computed,
  onMounted,
  reactive,
  ref,
} from "vue";
import {
  Download,
  Refresh,
  Search,
  Setting,
} from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";
import { downloadApiFile } from "../../../api/excel";
import {
  academicTermLabel,
  defaultAcademicTermId,
} from "../../../utils/academicTerms";
import { useAuthStore } from "../../../stores/auth";

import AnalyticsList from "../components/AnalyticsList.vue";
import CourseAnalyticsDetails from "../components/CourseAnalyticsDetails.vue";
import type { ClassReport, HistoryMetric, TeachingClassItem, CourseOverviewItem, CourseReport } from "../types/analytics";

const terms = ref<any[]>([]);
const colleges = ref<any[]>([]);
const auth = useAuthStore();
const canManageSchedule = computed(
  () =>
    auth.user?.roles.some((role) =>
      ["SuperAdmin", "AcademicAdmin"].includes(role),
    ) ?? false,
);
const canViewCourseOverview = computed(
  () =>
    auth.user?.roles.some((role) =>
      ["SuperAdmin", "AcademicAdmin", "CollegeAdmin", "Leader"].includes(role),
    ) ?? false,
);
const analysisMode = ref<"classes" | "courses">("classes");
const classes = ref<TeachingClassItem[]>([]);
const selected = ref<TeachingClassItem>();
const report = ref<ClassReport>();
const termId = ref<string>();
const keyword = ref("");
const collegeId = ref<string>();
const teacherKeyword = ref("");
const riskOnly = ref(false);
const page = ref(1);
const total = ref(0);
const courses = ref<CourseOverviewItem[]>([]);
const selectedCourse = ref<CourseOverviewItem>();
const courseReport = ref<CourseReport>();
const courseTotal = ref(0);
const coursePage = ref(1);
const courseReportLoading = ref(false);
const courseExporting = ref(false);
const pageSize = 12;
const loading = ref(false);
const reportLoading = ref(false);
const exporting = ref(false);
const refreshDialog = ref<InstanceType<typeof GradeRefreshDialog>>();
const historyMetric = ref<HistoryMetric>("average");
const draftContent = reactive<Record<string, string>>({});
const draftAnonymous = reactive<Record<string, boolean>>({});
const discussionRevision = ref(0);
const reportedCourseId = ref<string>();
let classReportRequest = 0;
let courseReportRequest = 0;

const summary = computed(() => report.value?.summary);
const commentCourseId = computed(() =>
  analysisMode.value === "courses"
    ? reportedCourseId.value
    : report.value?.courseId,
);
const commentCourseName = computed(() =>
  analysisMode.value === "courses"
    ? selectedCourse.value?.courseName
    : report.value?.courseName,
);

async function loadClasses(reset = false) {
  if (reset) page.value = 1;
  loading.value = true;
  try {
    const data = (
      await http.get("/grade-analytics/teaching-classes", {
        params: {
          academicTermId: termId.value,
          keyword: keyword.value.trim() || undefined,
          collegeId: collegeId.value,
          teacherKeyword: teacherKeyword.value.trim() || undefined,
          riskOnly: riskOnly.value || undefined,
          page: page.value,
          pageSize,
        },
      })
    ).data;
    classes.value = data.items;
    total.value = data.total;
    const retained = classes.value.find(
      (item) => item.gradeSheetId === selected.value?.gradeSheetId,
    );
    selected.value = retained ?? classes.value[0];
    if (selected.value) await loadReport(selected.value);
    else {
      report.value = undefined;
      classReportRequest++;
      reportLoading.value = false;
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    loading.value = false;
  }
}

async function loadCourses(reset = false) {
  if (reset) coursePage.value = 1;
  loading.value = true;
  try {
    const data = (
      await http.get("/grade-analytics/courses", {
        params: {
          academicTermId: termId.value,
          keyword: keyword.value.trim() || undefined,
          collegeId: collegeId.value,
          riskOnly: riskOnly.value || undefined,
          page: coursePage.value,
          pageSize,
        },
      })
    ).data;
    courses.value = data.items;
    courseTotal.value = data.total;
    selectedCourse.value =
      courses.value.find(
        (item) => item.courseId === selectedCourse.value?.courseId,
      ) ?? courses.value[0];
    if (selectedCourse.value) await loadCourseReport(selectedCourse.value);
    else {
      courseReport.value = undefined;
      reportedCourseId.value = undefined;
      courseReportRequest++;
      courseReportLoading.value = false;
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    loading.value = false;
  }
}

async function loadCourseReport(item = selectedCourse.value) {
  if (!item) return;
  if (reportedCourseId.value !== item.courseId) {
    reportedCourseId.value = undefined;
    courseReport.value = undefined;
  }
  selectedCourse.value = item;
  const request = ++courseReportRequest;
  courseReportLoading.value = true;
  try {
    const result = (
      await http.get<CourseReport>(`/grade-analytics/courses/${item.courseId}`, {
        params: { academicTermId: termId.value },
      })
    ).data;
    if (request !== courseReportRequest) return;
    courseReport.value = result;
    reportedCourseId.value = item.courseId;
    discussionRevision.value++;
  } catch (error) {
    if (request === courseReportRequest) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (request === courseReportRequest) courseReportLoading.value = false;
  }
}

async function exportCourseWordReport() {
  if (!selectedCourse.value) return;
  courseExporting.value = true;
  try {
    await downloadApiFile(
      `/grade-analytics/courses/${selectedCourse.value.courseId}/report.docx`,
      t("gradeAnalyticsScript.courseReport", {
        code: selectedCourse.value.courseCode,
      }),
      { params: { academicTermId: termId.value } },
    );
    ElMessage.success(
      t("gradeAnalyticsScript.courseWideGradeAnalysisWordReportExported"),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    courseExporting.value = false;
  }
}

async function switchAnalysisMode(mode: "classes" | "courses") {
  analysisMode.value = mode;
  if (mode === "courses") await loadCourses(true);
  else await loadClasses(true);
}

function reloadCurrent(reset = true) {
  if (analysisMode.value === "courses") return loadCourses(reset);
  return loadClasses(reset);
}

function resetFilters() {
  termId.value = defaultAcademicTermId(terms.value);
  collegeId.value = undefined;
  keyword.value = "";
  teacherKeyword.value = "";
  riskOnly.value = false;
  reloadCurrent(true);
}

async function loadReport(item = selected.value) {
  if (!item) return;
  if (selected.value?.gradeSheetId !== item.gradeSheetId) {
    report.value = undefined;
  }
  selected.value = item;
  const request = ++classReportRequest;
  reportLoading.value = true;
  try {
    const result = (
      await http.get<ClassReport>(`/grade-analytics/teaching-classes/${item.gradeSheetId}`)
    ).data;
    if (request !== classReportRequest) return;
    report.value = result;
    discussionRevision.value++;
  } catch (error) {
    if (request === classReportRequest) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (request === classReportRequest) reportLoading.value = false;
  }
}

async function refreshStatistics() {
  if (!selected.value) {
    await loadClasses();
    return;
  }
  reportLoading.value = true;
  try {
    await http.post(
      `/grade-analytics/teaching-classes/${selected.value.gradeSheetId}/refresh`,
    );
    ElMessage.success(t("gradeAnalyticsScript.statisticsRefreshSubmitted"));
    window.setTimeout(() => loadClasses(), 900);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
    reportLoading.value = false;
  }
}

async function exportWordReport() {
  if (!selected.value) return;
  exporting.value = true;
  try {
    await downloadApiFile(
      `/grade-analytics/teaching-classes/${selected.value.gradeSheetId}/report.docx`,
      t("gradeAnalyticsScript.classReport", {
        code: selected.value.courseCode,
        task: selected.value.taskNumber,
      }),
    );
    ElMessage.success(t("gradeAnalyticsScript.gradeAnalysisReportExported"));
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    exporting.value = false;
  }
}

onMounted(async () => {
  try {
    const [termResponse, collegeResponse] = await Promise.all([
      http.get("/base-data/terms"),
      http.get("/base-data/colleges"),
    ]);
    terms.value = termResponse.data;
    colleges.value = collegeResponse.data;
    termId.value = defaultAcademicTermId(terms.value);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
  await loadClasses(true);
});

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

<style scoped>
.grade-analytics {
  --blue: #204f87;
}
.analytics-intro {
  align-items: flex-end;
}
.analysis-mode {
  margin-top: -6px;
}
.filter-bar {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
  align-items: center;
  padding: 16px 18px;
  background: var(--surface-muted);
  border: 1px solid var(--line);
}
.filter-bar > :deep(.el-input) {
  width: min(100%, 280px);
}
.filter-bar > :deep(.el-checkbox) {
  margin-right: 4px;
}
.analytics-shell {
  display: grid;
  grid-template-columns: 292px minmax(0, 1fr);
  gap: 18px;
  align-items: start;
}
.analysis-canvas {
  min-width: 0;
}
.report-heading {
  display: flex;
  justify-content: space-between;
  gap: 20px;
  padding: 22px 24px;
  color: #fff;
  background: var(--ink);
}
.report-heading span {
  color: #b9c9da;
  font:
    11px Consolas,
    monospace;
}
.report-heading h3 {
  margin: 7px 0 5px;
  font-size: 24px;
}
.report-heading p {
  margin: 0;
  color: #cbd5e1;
  font-size: 12px;
}
.sample-stamp {
  display: flex;
  flex-direction: column;
  min-width: 94px;
  justify-content: center;
  padding-left: 22px;
  border-left: 1px solid rgb(255 255 255 / 20%);
}
.report-actions {
  display: flex;
  align-items: center;
  gap: 18px;
}
.sample-stamp b {
  font:
    700 34px/1 Consolas,
    monospace;
}
.sample-stamp span {
  margin-top: 5px;
  color: #b9c9da;
  font-size: 11px;
}
.kpi-strip {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  background: var(--surface);
  border: 1px solid var(--line);
  border-top: 0;
}
.kpi-strip article {
  min-height: 112px;
  padding: 17px 20px;
  border-right: 1px solid var(--line);
  border-bottom: 1px solid var(--line);
}
.kpi-strip article:nth-child(3n) {
  border-right: 0;
}
.kpi-strip span,
.kpi-strip small {
  display: block;
  color: var(--muted);
}
.kpi-strip span {
  font-size: 11px;
  font-weight: 700;
}
.kpi-strip strong {
  display: block;
  margin: 10px 0 7px;
  overflow-wrap: anywhere;
  color: var(--ink);
  font:
    700 24px/1 Consolas,
    monospace;
}
.kpi-strip small {
  font-size: 10px;
}
.date-metric {
  font-size: 17px !important;
}
@media (max-width: 1180px) {
  .analytics-shell {
    grid-template-columns: 240px minmax(0, 1fr);
  }
}
@media (max-width: 820px) {
  .filter-bar {
    display: grid;
    grid-template-columns: 1fr;
  }
  .filter-bar :deep(.el-select) {
    width: 100% !important;
  }
  .analytics-shell {
    grid-template-columns: 1fr;
  }
  .kpi-strip {
    grid-template-columns: repeat(2, 1fr);
  }
  .kpi-strip article:nth-child(3n) {
    border-right: 1px solid var(--line);
  }
  .kpi-strip article:nth-child(2n) {
    border-right: 0;
  }
}
@media (max-width: 520px) {
  .report-heading {
    flex-direction: column;
  }
  .report-actions {
    width: 100%;
    align-items: stretch;
    flex-direction: column-reverse;
  }
  .sample-stamp {
    padding: 14px 0 0;
    border: 0;
    border-top: 1px solid rgb(255 255 255 / 20%);
  }
  .kpi-strip {
    grid-template-columns: 1fr;
  }
  .kpi-strip article {
    border-right: 0 !important;
  }
}
</style>
