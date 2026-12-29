<script setup lang="ts">
import { useI18n } from "vue-i18n";
interface CourseResult {
  teachingTaskId: string;
  termName: string;
  taskNumber: string;
  courseCode: string;
  courseName: string;
  publishedProjectCount: number;
  experimentCourseScore: number | null;
  projects: object[];
}

defineProps<{
  studentResults: CourseResult[];
  loading: boolean;
  participationLabels: Record<string, string>;
  modeLabels: Record<string, string>;
}>();
const { t } = useI18n();

function projectScoreTone(result: { totalScore?: number | null; isPassed?: boolean }) {
  if (result.totalScore == null) return "is-pending";
  return result.isPassed ? "is-passed" : "is-failed";
}
</script>

<template>
  <section v-loading="loading" class="student-course-results">
    <article
      v-for="course in studentResults"
      :key="course.teachingTaskId"
      class="student-course-result"
    >
      <header class="student-course-head">
        <div>
          <span>{{ course.termName }} · {{ course.taskNumber }}</span>
          <h3>{{ course.courseCode }} · {{ course.courseName }}</h3>
          <p>
            {{
              t(
                "experimentGradeTemplate.countPublishedLabProjectsWeightedByProjectContribution",
                { count: course.publishedProjectCount },
              )
            }}
          </p>
        </div>
        <div
          class="course-score-seal"
          :class="{ 'has-score': course.experimentCourseScore != null }"
        >
          <span>{{ t("workflowBatch.labCourseScore") }}</span>
          <strong>{{ course.experimentCourseScore ?? "—" }}</strong>
          <small>{{
            course.experimentCourseScore == null
              ? t("experimentGradeTemplate.gradesIncomplete")
              : t("experimentGradeTemplate.weightedAverage")
          }}</small>
        </div>
      </header>
      <el-table
        :data="course.projects"
        class="student-grade-table"
        size="small"
      >
        <el-table-column type="expand" width="44">
          <template #default="{ row }">
            <div
              class="student-grade-detail"
              :class="projectScoreTone(row)"
            >
              <div class="result-facts">
                <span
                  >{{ t("workflowBatch.participationStatus")
                  }}<b>{{
                    participationLabels[row.participationStatus]
                  }}</b></span
                >
                <span
                  >{{ t("workflowBatch.passingThreshold")
                  }}<b>{{ row.passScore }}</b></span
                >
                <span
                  >{{ t("workflowBatch.labAttempt")
                  }}<b>{{ row.attemptNumber }}</b></span
                >
                <span
                  >{{ t("workflowBatch.submissionStatus")
                  }}<b>{{
                    row.isLate
                      ? t("experimentGradeTemplate.late")
                      : row.submittedAt
                        ? t("experimentGradeTemplate.submitted")
                        : t("experimentGradeTemplate.notRecorded")
                  }}</b></span
                >
              </div>
              <div class="result-rubric">
                <div
                  v-for="item in row.items"
                  :key="item.experimentGradeItemId"
                >
                  <span>{{ item.name }} · {{ item.weight }}%</span>
                  <b>{{ item.score ?? "—" }}</b>
                  <small v-if="item.comment">{{ item.comment }}</small>
                </div>
              </div>
              <p v-if="row.safetyViolation" class="safety-alert">
                {{
                  t(
                    "workflowBatch.aSafetyViolationWasRecordedThisLabReceivesZeroUnderTheRules",
                  )
                }}
              </p>
              <p v-if="row.teacherComment" class="teacher-comment">
                {{ row.teacherComment }}
              </p>
            </div>
          </template>
        </el-table-column>
        <el-table-column
          :label="t('batchBusiness.labProject')"
          min-width="220"
        >
          <template #default="{ row }">
            <div class="student-grade-project">
              <b>{{ row.projectCode }} · {{ row.projectName }}</b>
              <small
                >{{ modeLabels[row.arrangementMode] }} ·
                {{
                  t("experimentGradeTemplate.contributionWeightWeight", {
                    weight: row.contributionWeight,
                  })
                }}</small
              >
            </div>
          </template>
        </el-table-column>
        <el-table-column
          :label="t('workflowBatch.componentScores')"
          min-width="300"
        >
          <template #default="{ row }">
            <div class="rubric-inline">
              <span
                v-for="item in row.items"
                :key="item.experimentGradeItemId"
              >
                {{ item.name }} <b>{{ item.score ?? "—" }}</b>
              </span>
            </div>
          </template>
        </el-table-column>
        <el-table-column
          :label="t('workflowBatch.participationStatus')"
          width="100"
          align="center"
        >
          <template #default="{ row }">{{
            participationLabels[row.participationStatus]
          }}</template>
        </el-table-column>
        <el-table-column
          :label="t('workflowBatch.projectScore')"
          width="100"
          align="center"
        >
          <template #default="{ row }">
            <strong class="project-total" :class="projectScoreTone(row)">{{
              row.totalScore ?? "—"
            }}</strong>
          </template>
        </el-table-column>
        <el-table-column
          :label="t('businessLabels.result')"
          width="88"
          align="center"
        >
          <template #default="{ row }">
            <el-tag
              v-if="row.totalScore != null"
              :type="row.isPassed ? 'success' : 'danger'"
              size="small"
            >
              {{
                row.isPassed
                  ? t("experimentGradeTemplate.passed")
                  : t("experimentGradeTemplate.notPassed")
              }}
            </el-tag>
            <span v-else class="table-muted">{{
              t("workflowBatch.incomplete")
            }}</span>
          </template>
        </el-table-column>
      </el-table>
    </article>
    <el-empty
      v-if="!loading && !studentResults.length"
      :description="t('workflowBatch.noPublishedLabGrades')"
    />
  </section>
</template>

<style scoped>
.student-course-results {
  display: grid;
  gap: 12px;
  min-height: 180px;
}
.student-course-result {
  overflow: hidden;
  border: 1px solid #cfdee3;
  background: var(--surface);
}
.student-course-head {
  min-height: 76px;
  padding: 11px 14px 11px 18px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 18px;
  border-left: 5px solid var(--grade-blue);
  background: #edf4f6;
}
.student-course-head > div:first-child {
  min-width: 0;
}
.student-course-head span {
  color: #617b87;
  font:
    700 10px/1.3 Consolas,
    monospace;
  letter-spacing: 0.05em;
}
.student-course-head h3 {
  margin: 4px 0;
  color: var(--grade-ink);
  font-size: 16px;
}
.student-course-head p {
  margin: 0;
  color: #647b85;
  font-size: 11px;
}
.course-score-seal {
  min-width: 132px;
  display: grid;
  grid-template-columns: auto auto;
  align-items: center;
  gap: 2px 12px;
  padding: 7px 11px;
  border-left: 1px solid #cbdade;
  text-align: right;
}
.course-score-seal span {
  grid-column: 1;
  color: #59717d;
  font: 600 11px/1.2 inherit;
  letter-spacing: 0;
}
.course-score-seal strong {
  grid-column: 2;
  grid-row: 1 / span 2;
  color: #768b94;
  font:
    750 28px/1 Consolas,
    monospace;
}
.course-score-seal.has-score strong {
  color: var(--grade-teal);
}
.course-score-seal small {
  grid-column: 1;
  color: var(--muted);
  font-size: 10px;
}
.student-grade-table {
  --el-table-border-color: var(--table-border);
  --el-table-header-bg-color: var(--table-header-surface);
  width: 100%;
}
.student-grade-table :deep(th.el-table__cell) {
  padding: 7px 0;
  color: var(--table-header-text);
  background: var(--table-header-surface);
  font-size: 12px;
}
.student-grade-table :deep(td.el-table__cell) {
  padding: 8px 0;
}
.student-grade-project {
  display: grid;
  gap: 3px;
}
.student-grade-project b {
  color: var(--grade-ink);
  font-size: 12px;
}
.student-grade-project small {
  color: #6a8089;
  font-size: 10px;
}
.rubric-inline {
  display: flex;
  flex-wrap: wrap;
  gap: 4px 10px;
}
.rubric-inline span {
  color: #6a7f88;
  font-size: 10px;
}
.rubric-inline b {
  color: #294e5d;
  font-size: 11px;
}
.project-total {
  font:
    750 15px/1 Consolas,
    monospace;
  color: #74858c;
}
.project-total.is-passed {
  color: var(--grade-teal);
}
.project-total.is-failed {
  color: #b5543d;
}
.student-grade-detail {
  padding: 12px 16px 14px;
  background: #f7faf9;
}
.result-facts {
  padding: 12px 18px;
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: 8px;
  background: #f5f8f8;
}
.result-facts span {
  display: grid;
  gap: 3px;
  color: #758991;
  font-size: 10px;
}
.result-facts b {
  color: #365762;
  font-size: 12px;
}
.result-rubric {
  padding: 14px 18px;
  display: grid;
  gap: 8px;
}
.result-rubric > div {
  padding: 8px 10px;
  display: grid;
  grid-template-columns: 1fr auto;
  gap: 4px 10px;
  border-left: 3px solid #9cb6bb;
  background: #f7f9f9;
}
.result-rubric span {
  color: #58727c;
  font-size: 12px;
}
.result-rubric b {
  color: var(--grade-ink);
}
.result-rubric small {
  grid-column: 1 / -1;
  color: var(--muted);
}
.safety-alert,
.teacher-comment {
  margin: 0 18px 15px;
  padding: 10px 12px;
  font-size: 12px;
}
.safety-alert {
  color: #8e382b;
  background: #fff0ed;
}
.teacher-comment {
  color: #49686e;
  background: #eef6f4;
}
:global(.experiment-grade-drawer .el-drawer__body) {
  padding: 0;
}
@media (max-width: 700px) {
  .student-course-head {
    align-items: stretch;
    flex-direction: column;
  }
  .course-score-seal {
    width: auto;
    padding-top: 12px;
    grid-template-columns: auto auto;
    gap: 8px;
    border-top: 1px solid var(--line);
    border-left: 0;
  }
  .result-facts {
    grid-template-columns: repeat(2, 1fr);
  }
}
</style>
