<script setup lang="ts">
import ExperimentGradeWorkbench from "../components/ExperimentGradeWorkbench.vue";
import StudentExperimentResults from "../components/StudentExperimentResults.vue";
import CustomExportDialog from "../../../components/CustomExportDialog.vue";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, onBeforeUnmount, ref, watch } from "vue";
import {
  Download,
  EditPen,
  Plus,
  Refresh,
} from "@element-plus/icons-vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { downloadApiFile } from "../../../api/excel";
import { useAuthStore } from "../../../stores/auth";
import { useRoute } from "vue-router";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from "../../../utils/academicTerms";

const auth = useAuthStore();
const route = useRoute();
const isStudent = computed(() => auth.user?.roles.includes("Student") ?? false);
const canViewAllColleges = computed(
  () =>
    auth.user?.roles.some((role) =>
      ["SuperAdmin", "AcademicAdmin"].includes(role),
    ) ?? false,
);
const loading = ref(false);
const workbench = ref<InstanceType<typeof ExperimentGradeWorkbench>>();
const openedTargetSheetId = ref<string | undefined>();
const terms = ref<any[]>([]);
const colleges = ref<any[]>([]);
const termId = ref("");
const statusFilter = ref("");
const collegeId = ref("");
const projectKeyword = ref(
  typeof route.query.keyword === "string" ? route.query.keyword : "",
);
const projectPage = ref(1);
const projectPageSize = ref(20);
const courseTotal = ref(0);
const courses = ref<any[]>([]);
const studentResults = ref<any[]>([]);

const targetSheetId = computed(() => {
  const value = route.query.sheetId;
  return typeof value === "string" ? value : undefined;
});

const statusLabels = computed<Record<string, string>>(() => ({
  Draft: t("experimentGradesScript.enteringGrades"),
  Submitted: t("experimentGradesScript.awaitingReview"),
  Approved: t("experimentGradesScript.approved"),
  Published: t("experimentGradesScript.published"),
  Returned: t("experimentGradesScript.returned"),
}));
const statusTypes: Record<string, string> = {
  Draft: "info",
  Submitted: "warning",
  Approved: "success",
  Published: "primary",
  Returned: "danger",
};
const participationLabels = computed<Record<string, string>>(() => ({
  Pending: t("experimentGradesScript.pending"),
  Completed: t("experimentGradesScript.completed"),
  Absent: t("experimentGradesScript.absent"),
  Excused: t("experimentGradesScript.onLeave"),
  Makeup: t("experimentGradesScript.makeup"),
  Exempt: t("experimentGradesScript.exempt"),
}));
const modeLabels = computed<Record<string, string>>(() => ({
  Centralized: t("experimentGradesScript.scheduled"),
  SelfScheduled: t("experimentGradesScript.selfBooked"),
}));
const weekdayLabels = computed(() => [
  "",
  t("experimentGradesScript.mon"),
  t("experimentGradesScript.tue"),
  t("experimentGradesScript.wed"),
  t("experimentGradesScript.thu"),
  t("experimentGradesScript.fri"),
  t("experimentGradesScript.sat"),
  t("experimentGradesScript.sun"),
]);

function projectScheduleLabel(project: any) {
  const entry = project.scheduleEntry;
  if (!entry)
    return (
      modeLabels.value[project.arrangementMode] ??
      t("experimentGradesScript.notScheduled")
    );
  const week = project.scheduleWeek ?? "—";
  const endPeriod = entry.startPeriod + entry.periodCount - 1;
  const periods =
    entry.periodCount === 1
      ? t("experimentGradesScript.period", { start: entry.startPeriod })
      : t("experimentGradesScript.periods", {
          start: entry.startPeriod,
          end: endPeriod,
        });
  return t("experimentGradesScript.schedule", {
    week,
    day:
      weekdayLabels.value[entry.dayOfWeek] ??
      t("experimentGradesScript.weekday", { day: entry.dayOfWeek }),
    periods,
  });
}

let listRequest: AbortController | undefined;
onBeforeUnmount(() => listRequest?.abort());

async function load() {
  listRequest?.abort();
  const current = new AbortController();
  listRequest = current;
  loading.value = true;
  try {
    if (isStudent.value) {
      const { data } = await http.get("/experiment-grades/mine", { signal: current.signal });
      if (!current.signal.aborted) studentResults.value = data;
    } else {
      const locatingSheet = targetSheetId.value;
      const data = (
        await http.get("/experiment-grades/management", {
          signal: current.signal,
          params: {
            academicTermId: locatingSheet
              ? undefined
              : termId.value || undefined,
            status: locatingSheet ? undefined : statusFilter.value || undefined,
            collegeId: locatingSheet ? undefined : collegeId.value || undefined,
            keyword: locatingSheet
              ? undefined
              : projectKeyword.value.trim() || undefined,
            page: projectPage.value,
            pageSize: projectPageSize.value,
            sheetId: locatingSheet,
          },
        })
      ).data;
      if (current.signal.aborted) return;
      courses.value = data.items;
      courseTotal.value = data.total;
      projectPage.value = data.page;
      projectPageSize.value = data.pageSize;
      const targetProject =
        targetSheetId.value &&
        courses.value
          .flatMap((course: any) => course.projects)
          .find((project: any) => project.sheet?.id === targetSheetId.value);
      if (targetProject && openedTargetSheetId.value !== targetSheetId.value) {
        openedTargetSheetId.value = targetSheetId.value;
        await workbench.value?.openDetail(targetProject.sheet.id);
      }
    }
  } catch (error) {
    if (!current.signal.aborted) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (listRequest === current) loading.value = false;
  }
}

watch(targetSheetId, async () => {
  openedTargetSheetId.value = undefined;
  if (!isStudent.value) {
    projectPage.value = 1;
    await load();
  }
});

const exportDialog = ref<InstanceType<typeof CustomExportDialog>>();
const exportCourse = ref<any>();
async function openCourseExport(course: any) {
  try {
    const path = `/experiment-grades/teaching-tasks/${course.teachingTaskId}/export.xlsx`;
    const { data } = await http.get<string[]>(path, { params: { columnsOnly: true } });
    exportCourse.value = course;
    exportDialog.value?.open(data, t("experimentGradesScript.courseFile", { course: course.courseCode, task: course.taskNumber }));
  } catch (error) { ElMessage.error(apiErrorMessage(error)); }
}
async function exportCourseScores(columns: number[], filename: string, format: string) {
  const course = exportCourse.value;
  if (!course) return;
  try {
    await downloadApiFile(`/experiment-grades/teaching-tasks/${course.teachingTaskId}/export.xlsx`, filename,
      { params: { columns: columns.join(','), format } }, filename);
    ElMessage.success(t("experimentGradesScript.courseLabGradesExported"));
  } catch (error) { ElMessage.error(apiErrorMessage(error)); }
}


onMounted(async () => {
  if (!isStudent.value) {
    try {
      const requests: Promise<any>[] = [http.get("/base-data/terms")];
      if (canViewAllColleges.value)
        requests.push(http.get("/base-data/colleges"));
      const [termResponse, collegeResponse] = await Promise.all(requests);
      terms.value = termResponse.data;
      colleges.value = collegeResponse?.data ?? [];
      termId.value = defaultAcademicTermId(terms.value) ?? "";
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }
  await load();
});
</script>

<template>
  <main class="experiment-grade-page">
    <section class="page-intro grade-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.labAssessmentLedger') }}</span>
        <h2>
          {{
            isStudent
              ? t("experimentGradeTemplate.myLabGrades")
              : t("experimentGradeTemplate.labGradeManagement")
          }}
        </h2>
        <p v-if="isStudent">
          {{
            t(
              "workflowBatch.viewLabProjectsByCourseTheLabCourseScoreIsAWeightedAverageOfProjectsAndCanBeUsedInTheCourseGrade",
            )
          }}
        </p>
        <p v-else>
          {{
            t(
              "workflowBatch.createARubricForEachLabProjectPublishedResultsCanBeImportedIntoTheCourseGradeSheet",
            )
          }}
        </p>
      </div>
      <el-button :icon="Refresh" @click="load">{{
        t("businessLabels.refresh")
      }}</el-button>
    </section>

    <section
      v-if="!isStudent"
      class="assessment-flow"
      :aria-label="t('workflowBatch.labGradeWorkflow')"
    >
      <div>
        <span>{{ t('displayLabels.project') }}</span><b>{{ t("batchBusiness.labProject") }}</b
        ><small>{{ t("workflowBatch.scheduledSelfBooked") }}</small>
      </div>
      <i>→</i>
      <div>
        <span>{{ t('displayLabels.rubric') }}</span><b>{{ t("workflowBatch.independentScoring") }}</b
        ><small>{{ t("workflowBatch.practiceResultsReportStandards") }}</small>
      </div>
      <i>→</i>
      <div>
        <span>{{ t('displayLabels.publish') }}</span><b>{{ t("workflowBatch.reviewAndPublish") }}</b
        ><small>{{
          t("workflowBatch.studentAccessOptionalCourseImport")
        }}</small>
      </div>
    </section>

    <StudentExperimentResults
      v-if="isStudent"
      :loading="loading"
      :student-results="studentResults"
      :participation-labels="participationLabels"
      :mode-labels="modeLabels"
    />

    <template v-else>
      <section class="grade-toolbar">
        <el-select
          v-model="termId"
          clearable
          :placeholder="t('businessLabels.allTerms')"
          @change="
            projectPage = 1;
            load();
          "
        >
          <el-option
            v-for="term in terms"
            :key="term.id"
            :label="academicTermLabel(term)"
            :value="term.id"
            :class="academicTermOptionClass(term)"
          />
        </el-select>
        <el-select
          v-model="statusFilter"
          clearable
          :placeholder="t('workflowBatch.allGradeStatuses')"
          @change="
            projectPage = 1;
            load();
          "
        >
          <el-option
            v-for="(label, value) in statusLabels"
            :key="value"
            :label="label"
            :value="value"
          />
        </el-select>
        <el-select
          v-if="canViewAllColleges"
          v-model="collegeId"
          clearable
          filterable
          :placeholder="t('courses.allColleges')"
          @change="
            projectPage = 1;
            load();
          "
        >
          <el-option
            v-for="college in colleges"
            :key="college.id"
            :label="college.name"
            :value="college.id"
          />
        </el-select>
        <el-input
          v-model="projectKeyword"
          clearable
          :placeholder="
            t('workflowBatch.projectCourseTeachingClassOrInstructor')
          "
          @keyup.enter="
            projectPage = 1;
            load();
          "
          @clear="
            projectPage = 1;
            load();
          "
        />
        <el-button
          type="primary"
          @click="
            projectPage = 1;
            load();
          "
          >{{ t("businessLabels.search") }}</el-button
        >
      </section>

      <section v-loading="loading" class="grade-course-list">
        <article
          v-for="course in courses"
          :key="course.teachingTaskId"
          class="grade-course-card"
        >
          <header class="grade-course-head">
            <div>
              <span>{{ course.termName }} · {{ course.taskNumber }}</span>
              <h3>{{ course.courseCode }} · {{ course.courseName }}</h3>
              <small
                >{{
                  course.teacherNames.join("、") ||
                  t("experimentGradeTemplate.instructorToBeAssigned")
                }}
                · {{ course.collegeName }}</small
              >
            </div>
            <div class="course-rollup">
              <span>{{
                t("experimentGradeTemplate.countLabProjects", {
                  count: course.projectCount,
                })
              }}</span>
              <small v-if="course.sheetCount">{{
                t(
                  "experimentGradeTemplate.sheetsGradeSheetsScoredStudentsScored",
                  {
                    sheets: course.sheetCount,
                    scored: course.scoredCount,
                    students: course.studentCount,
                  },
                )
              }}</small>
              <small v-else>{{ t("workflowBatch.noGradeSheetYet") }}</small>
              <el-button
                v-if="course.sheetCount"
                type="primary"
                text
                :icon="Download"
                @click="openCourseExport(course)"
                >{{ t("workflowBatch.exportLabGrades") }}</el-button
              >
            </div>
          </header>
          <el-table
            :data="course.projects"
            size="small"
            class="course-project-table"
          >
            <el-table-column
              :label="t('batchBusiness.labProject')"
              min-width="260"
            >
              <template #default="{ row }">
                <div class="course-project-name">
                  <b>{{ row.code }} · {{ row.name }}</b>
                  <small>{{ projectScheduleLabel(row) }}</small>
                </div>
              </template>
            </el-table-column>
            <el-table-column
              :label="t('workflowBatch.gradeProgress')"
              min-width="190"
            >
              <template #default="{ row }">
                <div v-if="row.sheet" class="course-project-progress">
                  <el-tag
                    :type="statusTypes[row.sheet.status] as any"
                    size="small"
                    effect="plain"
                    >{{ statusLabels[row.sheet.status] }}</el-tag
                  >
                  <span>{{
                    t(
                      "experimentGradeTemplate.scoredStudentsScoredItemsItems",
                      {
                        scored: row.sheet.scoredCount,
                        students: row.sheet.studentCount,
                        items: row.sheet.itemCount,
                      },
                    )
                  }}</span>
                </div>
                <span v-else class="table-muted">{{
                  t("workflowBatch.noGradeSheetYet")
                }}</span>
              </template>
            </el-table-column>
            <el-table-column
              :label="t('businessLabels.actions')"
              width="130"
              align="right"
            >
              <template #default="{ row }">
                <el-button
                  v-if="row.sheet"
                  type="primary"
                  text
                  :icon="EditPen"
                  @click="workbench?.openDetail(row.sheet.id)"
                  >{{ t("workflowBatch.openGradeSheet") }}</el-button
                >
                <el-button
                  v-else
                  type="primary"
                  text
                  :icon="Plus"
                  :disabled="row.taskStatus !== 'Published'"
                  @click="workbench?.openCreate({ id: row.id, name: row.name })"
                  >{{ t("workflowBatch.createGradeSheet") }}</el-button
                >
              </template>
            </el-table-column>
          </el-table>
        </article>
        <el-empty
          v-if="!loading && !courses.length"
          :description="t('workflowBatch.noLabCoursesMatchTheFilters')"
        />
      </section>
      <el-pagination
        v-model:current-page="projectPage"
        v-model:page-size="projectPageSize"
        :total="courseTotal"
        :page-sizes="[10, 20, 50]"
        layout="total, sizes, prev, pager, next"
        @current-change="load"
        @size-change="
          projectPage = 1;
          load();
        "
      />
    </template>

    <ExperimentGradeWorkbench
      ref="workbench"
      :load="load"
      :project-schedule-label="projectScheduleLabel"
      :mode-labels="modeLabels"
      :status-labels="statusLabels"
      :status-types="statusTypes"
      :participation-labels="participationLabels"
    />
  </main>
  <CustomExportDialog ref="exportDialog" :hint="t('gradesScript.teachingClassExportHint')" @export="exportCourseScores" />
</template>

<style scoped>
.experiment-grade-page {
  --grade-blue: #245d82;
  --grade-teal: #168276;
  --grade-ink: #173041;
  display: grid;
  gap: 18px;
}
.grade-intro {
  align-items: flex-start;
}
.assessment-flow {
  display: grid;
  grid-template-columns: 1fr 48px 1fr 48px 1fr;
  align-items: stretch;
  border: 1px solid #d8e4e7;
  background: var(--surface);
}
.assessment-flow > div {
  padding: 15px 18px;
  display: grid;
  gap: 4px;
  border-top: 4px solid var(--grade-blue);
}
.assessment-flow > div:nth-of-type(2) {
  border-top-color: #4c778f;
}
.assessment-flow > div:nth-of-type(3) {
  border-top-color: var(--grade-teal);
}
.assessment-flow > div span {
  color: #66808c;
  font:
    700 10px/1.2 Consolas,
    monospace;
  letter-spacing: 0.08em;
}
.assessment-flow > div b {
  color: var(--grade-ink);
  font-size: 15px;
}
.assessment-flow > div small {
  color: var(--muted);
}
.assessment-flow > i {
  display: grid;
  place-items: center;
  color: #8aa0aa;
  font-style: normal;
  background: #f4f7f8;
}
.grade-toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10px;
}
.grade-toolbar .el-select {
  width: 220px;
}
.grade-toolbar .el-input {
  width: min(320px, 100%);
}
.grade-toolbar > span {
  margin-left: auto;
  color: var(--muted);
  font-size: 12px;
}
.grade-course-list {
  display: grid;
  gap: 10px;
  min-height: 180px;
}
.grade-course-card {
  overflow: hidden;
  border: 1px solid #d9e4e8;
  border-left: 4px solid var(--grade-blue);
  border-radius: var(--radius-card);
  background: var(--surface);
  box-shadow: var(--shadow-card);
}
.grade-course-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  padding: 10px 14px;
  background: #f3f7f8;
}
.grade-course-head > div:first-child {
  min-width: 0;
}
.grade-course-head span {
  color: #607b88;
  font:
    700 10px/1.3 Consolas,
    monospace;
}
.grade-course-head h3 {
  margin: 3px 0;
  color: var(--grade-ink);
  font-size: 15px;
}
.grade-course-head small {
  display: block;
  overflow: hidden;
  color: var(--muted);
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.course-rollup {
  display: grid;
  grid-template-columns: auto auto;
  align-items: baseline;
  column-gap: 5px;
  flex: none;
  text-align: right;
}
.course-rollup b {
  color: var(--grade-teal);
  font:
    750 22px/1 Consolas,
    monospace;
}
.course-rollup > span {
  color: #55707b;
  font: 600 11px/1.2 inherit;
}
.course-rollup small {
  grid-column: 1 / -1;
  margin-top: 3px;
  color: #70858d;
  font-size: 10px;
}
.course-project-table {
  width: 100%;
  --el-table-border-color: var(--table-border);
}
.course-project-table :deep(td.el-table__cell),
.course-project-table :deep(th.el-table__cell) {
  padding: 6px 0;
}
.course-project-table :deep(th.el-table__cell) {
  color: var(--table-header-text);
  background: var(--table-header-surface);
  font-size: 12px;
}
.course-project-name {
  display: grid;
  gap: 2px;
}
.course-project-name b {
  color: #294d5c;
  font-size: 12px;
}
.course-project-name small,
.course-project-progress {
  color: #6d838b;
  font-size: 10px;
}
.course-project-progress {
  display: flex;
  align-items: center;
  gap: 7px;
}
@media (max-width: 980px) {
  .grade-course-head {
    align-items: flex-start;
  }
}
@media (max-width: 700px) {
  .assessment-flow {
    grid-template-columns: 1fr;
  }
  .assessment-flow > i {
    display: none;
  }
  .grade-toolbar {
    align-items: stretch;
    flex-direction: column;
  }
  .grade-toolbar .el-select,
  .grade-toolbar .el-input {
    width: 100%;
  }
  .grade-toolbar > span {
    margin-left: 0;
  }
  .grade-course-head {
    align-items: stretch;
    flex-direction: column;
  }
  .course-rollup {
    align-self: flex-start;
    text-align: left;
  }
}
</style>
