<script setup lang="ts">
import ExperimentGradeWorkbench from "../components/ExperimentGradeWorkbench.vue"
import StudentExperimentResults from "../components/StudentExperimentResults.vue"
import CustomExportDialog from "../../../components/CustomExportDialog.vue"
import { Download, EditPen, Plus, Refresh } from "@element-plus/icons-vue"
import { academicTermLabel, academicTermOptionClass } from "../../../utils/academicTerms"
import { useExperimentGradesPage } from '../composables/useExperimentGradesPage'

const {
  t, isStudent, canViewAllColleges, loading, workbench, terms, colleges, termId, statusFilter,
  collegeId, projectKeyword, projectPage, projectPageSize, courseTotal, courses, studentResults,
  statusLabels, statusTypes, participationLabels, modeLabels, projectScheduleLabel, load,
  openCourseExport, exportCourseScores,
} = useExperimentGradesPage()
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
<style scoped src="./ExperimentGradesView.css"></style>
