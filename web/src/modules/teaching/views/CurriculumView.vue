<script setup lang="ts">
import CurriculumPlanDialogs from "../components/CurriculumPlanDialogs.vue"
import CurriculumModuleDialogs from "../components/CurriculumModuleDialogs.vue"
import CourseGroupDialog from "../components/CourseGroupDialog.vue"
import { Collection, CopyDocument, Plus, Promotion } from "@element-plus/icons-vue"
import { useCurriculumPage } from '../composables/useCurriculumPage'
import CurriculumFilters from '../components/CurriculumFilters.vue'

const {
  t, loading, detailLoading, plans, total, selected, majors, courses, courseGroups, planEditor,
  moduleEditor, groupEditor, detailView, query, cursors, hasMore, nextPage, previousPage,
  statusLabels, courseTypeLabels, isCollegeAdmin, canManageCourseGroups, maintenanceScope, isDraft,
  isPublished, canEdit, configuredCredits, semesterGroups, loadPlans, loadDetail, loadCourseGroups,
  confirmPublishedChange, publishPlan, deletePlan, deleteModule, deleteCourse, curriculumFilters,
} = useCurriculumPage()
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.programmeOfStudy') }}</span>
        <h2>{{ t("dashboard.admin.actions.curriculum.label") }}</h2>
        <p>
          {{
            t(
              "curriculumTemplate.collegesMaintainCourseStructuresByMajorAndEnrollmentYearControlledChangesToPublishedPlansTakeEffectImmediately",
            )
          }}
        </p>
      </div>
      <div class="page-intro-actions">
        <el-button
          v-if="canManageCourseGroups"
          :icon="Collection"
          @click="groupEditor?.openCourseGroups()"
          >{{ t("batchBusiness.courseGroup") }}</el-button
        >
        <el-button type="primary" :icon="Plus" @click="planEditor?.openPlan()">{{
          t("workflowBatch.newPlan")
        }}</el-button>
      </div>
    </section>

    <section
      class="maintenance-scope"
      :aria-label="t('batchBusiness.curriculumManagementScope')"
    >
      <div>
        <span>{{ t("curriculumTemplate.maintainingAuthority") }}</span>
        <b>{{
          isCollegeAdmin
            ? t("graduationClearance.roleOptions.college")
            : t("curriculumTemplate.universityAdministration")
        }}</b>
      </div>
      <div>
        <span>{{ t("curriculumTemplate.currentScope") }}</span>
        <b>{{ maintenanceScope }}</b>
      </div>
      <p>
        {{
          isCollegeAdmin
            ? t(
                "curriculumTemplate.createPreparePublishAndMaintainCurriculaForThisCollegeSMajors",
              )
            : t(
                "curriculumTemplate.viewPublishAndCoordinateCurriculumVersionsAcrossColleges",
              )
        }}
      </p>
    </section>

    <CurriculumFilters :state="curriculumFilters" />

    <div class="curriculum-workspace">
      <aside v-loading="loading" class="plan-list">
        <button
          v-for="plan in plans"
          :key="plan.id"
          type="button"
          :class="{ active: selected?.id === plan.id }"
          @click="loadDetail(plan.id)"
        >
          <span>{{
            t("curriculumTemplate.majorEnrolledGrade", {
              major: plan.majorName,
              grade: plan.effectiveGrade,
            })
          }}</span>
          <b>{{ plan.name }}</b>
          <small
            >{{ plan.version }} · {{ plan.courseCount }}
            {{ t("courses.coursesUnit") }}</small
          >
          <i :class="plan.status.toLowerCase()">{{
            statusLabels[plan.status]
          }}</i>
        </button>
        <el-empty
          v-if="!loading && plans.length === 0"
          :description="t('batchBusiness.noCurricula')"
          :image-size="70"
        />
        <div class="plan-pagination">
          <span>{{
            t("curriculumTemplate.countVersions", { count: total })
          }}</span>
          <div v-if="cursors.length || hasMore" class="cursor-pager">
            <el-button
              size="small"
              :disabled="!cursors.length || loading"
              @click="previousPage"
              >{{ t("businessLabels.previous") }}</el-button
            ><span>{{
              t("curriculumTemplate.batchPage", { page: query.page })
            }}</span
            ><el-button
              size="small"
              type="primary"
              :disabled="!hasMore || loading"
              @click="nextPage"
              >{{ t("businessLabels.next") }}</el-button
            >
          </div>
        </div>
      </aside>

      <main v-loading="detailLoading" class="plan-detail">
        <el-empty
          v-if="!selected"
          :description="t('batchBusiness.selectOrCreateACurriculum')"
        />
        <template v-else>
          <header class="plan-detail-head">
            <div>
              <span>{{ selected.collegeName }} / {{ selected.majorName }}</span>
              <h3>{{ selected.name }}</h3>
              <p>
                {{
                  t(
                    "curriculumTemplate.versionEnrollmentGradeYearsYearProgram",
                    {
                      version: selected.version,
                      grade: selected.effectiveGrade,
                      years: selected.schoolingYears,
                    },
                  )
                }}
              </p>
            </div>
            <div class="plan-actions">
              <el-button v-if="canEdit" @click="planEditor?.openPlan(selected)">{{
                t("businessLabels.edit")
              }}</el-button>
              <el-button :icon="CopyDocument" @click="planEditor?.openClone(selected)">{{
                t("curriculumTemplate.reviseAndCreateDraft")
              }}</el-button>
              <el-button
                v-if="isDraft"
                type="success"
                :icon="Promotion"
                @click="publishPlan"
                >{{ t("businessLabels.publish") }}</el-button
              >
              <el-button
                v-if="isDraft"
                type="danger"
                plain
                @click="deletePlan"
                >{{ t("businessLabels.delete") }}</el-button
              >
            </div>
          </header>

          <el-alert
            v-if="isPublished"
            class="published-edit-notice"
            type="warning"
            show-icon
            :closable="false"
            :title="
              t(
                'curriculumTemplate.thisPlanIsPublishedSavedChangesImmediatelyAffectStudentViewsAndGraduationAuditsMajorEnrollmentYearAndVersionCannotBeChanged',
              )
            "
          />

          <div class="plan-metrics">
            <div>
              <span>{{ t("curriculumTemplate.planStatus") }}</span
              ><b>{{ statusLabels[selected.status] }}</b>
            </div>
            <div>
              <span>{{ t("curriculumTemplate.totalCreditsRequired") }}</span
              ><b>{{ selected.totalCredits }}</b>
            </div>
            <div>
              <span>{{ t("curriculumTemplate.totalModuleCredits") }}</span
              ><b
                :class="{
                  warning: configuredCredits !== Number(selected.totalCredits),
                }"
                >{{ configuredCredits }}</b
              >
            </div>
            <div>
              <span>{{ t("curriculumTemplate.numberOfCourses") }}</span
              ><b>{{
                selected.modules.reduce(
                  (sum: number, item: any) => sum + item.courses.length,
                  0,
                )
              }}</b>
            </div>
          </div>

          <div class="module-toolbar">
            <div>
              <b>{{
                detailView === "structure"
                  ? t("curriculumTemplate.courseStructure")
                  : t("curriculumTemplate.semesterView")
              }}</b>
              <span>{{
                detailView === "structure"
                  ? t(
                      "curriculumTemplate.eachRequiredCourseMustBePassedUseGroupElectivesForOptionsSuchAsEnglishOrPhysicalEducationStudentsMustMeetTheModuleSMinimumCredits",
                    )
                  : t(
                      "curriculumTemplate.showCoursesByRecommendedSemesterIncludingCourseCountsCreditsAndHours",
                    )
              }}</span>
            </div>
            <div class="curriculum-view-actions">
              <el-radio-group
                v-model="detailView"
                size="small"
                :aria-label="t('batchBusiness.curriculumDisplay')"
              >
                <el-radio-button value="structure">{{
                  t("curriculumTemplate.courseStructure")
                }}</el-radio-button>
                <el-radio-button value="semester">{{
                  t("curriculumTemplate.semesterView")
                }}</el-radio-button>
              </el-radio-group>
              <el-button
                v-if="canEdit && detailView === 'structure'"
                :icon="Plus"
                @click="moduleEditor?.openModule()"
                >{{ t("curriculumTemplate.addModule") }}</el-button
              >
            </div>
          </div>

          <template v-if="detailView === 'structure'">
            <section
              v-for="module in selected.modules"
              :key="module.id"
              class="curriculum-module"
            >
              <header>
                <div>
                  <span>{{ module.code }}</span>
                  <h4>{{ module.name }}</h4>
                </div>
                <p>
                  {{
                    t(
                      "curriculumTemplate.minimumRequiredCreditsAssignedConfigured",
                      {
                        required: module.requiredCredits,
                        assigned: module.assignedCredits,
                      },
                    )
                  }}
                  <template
                    v-if="
                      module.courses.some(
                        (course: any) => course.type === 'Elective',
                      )
                    "
                  >
                    {{ t("curriculumTemplate.courseGroupOptions") }}
                  </template>
                </p>
                <div v-if="canEdit">
                  <el-button link type="primary" @click="moduleEditor?.openModule(module)">{{
                    t("businessLabels.edit")
                  }}</el-button>
                  <el-button link type="danger" @click="deleteModule(module)">{{
                    t("businessLabels.delete")
                  }}</el-button>
                  <el-button
                    size="small"
                    @click="moduleEditor?.openCourseGroupImport(module.id)"
                    >{{ t("curriculumTemplate.addFromCourseGroup") }}</el-button
                  >
                  <el-button
                    size="small"
                    :icon="Plus"
                    @click="moduleEditor?.openCourse(module.id)"
                    >{{ t("curriculumTemplate.addCourse") }}</el-button
                  >
                </div>
              </header>
              <el-table :data="module.courses" class="curriculum-course-table">
                <el-table-column
                  prop="courseCode"
                  :label="t('courses.code')"
                  width="115"
                />
                <el-table-column
                  :label="t('businessLabels.courseName')"
                  min-width="180"
                >
                  <template #default="{ row }"
                    ><b>{{ row.courseName }}</b></template
                  >
                </el-table-column>
                <el-table-column
                  :label="t('batchBusiness.category')"
                  width="80"
                >
                  <template #default="{ row }">{{
                    courseTypeLabels[row.type]
                  }}</template>
                </el-table-column>
                <el-table-column :label="t('courses.category')" width="100">
                  <template #default="{ row }">{{
                    row.categoryName || t("courses.uncategorized")
                  }}</template>
                </el-table-column>
                <el-table-column
                  prop="credits"
                  :label="t('businessLabels.credits')"
                  width="70"
                />
                <el-table-column
                  prop="totalHours"
                  :label="t('businessLabels.hours')"
                  width="70"
                />
                <el-table-column
                  :label="t('studentCurriculum.recommendedTerm')"
                  width="90"
                >
                  <template #default="{ row }">{{
                    t("curriculumTemplate.semesterSemester", {
                      semester: row.recommendedSemester,
                    })
                  }}</template>
                </el-table-column>
                <el-table-column
                  v-if="canEdit"
                  :label="t('businessLabels.actions')"
                  width="120"
                >
                  <template #default="{ row }">
                    <el-button
                      link
                      type="primary"
                      @click="moduleEditor?.openCourse(module.id, row)"
                      >{{ t("businessLabels.edit") }}</el-button
                    >
                    <el-button
                      link
                      type="danger"
                      @click="deleteCourse(module.id, row)"
                      >{{ t("businessLabels.remove") }}</el-button
                    >
                  </template>
                </el-table-column>
                <template #empty
                  ><el-empty
                    :description="
                      t('batchBusiness.noCoursesConfiguredInThisModule')
                    "
                    :image-size="54"
                /></template>
              </el-table>
            </section>
            <el-empty
              v-if="selected.modules.length === 0"
              :description="
                t('batchBusiness.createACourseModuleBeforeAddingCourses')
              "
            />
          </template>

          <section
            v-else
            class="semester-view"
            :aria-label="t('batchBusiness.courseSemesterSchedule')"
          >
            <article
              v-for="group in semesterGroups"
              :key="group.semester"
              class="semester-card"
            >
              <header>
                <div>
                  <span
                    >{{ t('displayLabels.semester') }}
                    {{ String(group.semester).padStart(2, "0") }}</span
                  >
                  <h4>
                    {{
                      t("curriculumTemplate.semesterSemester", {
                        semester: group.semester,
                      })
                    }}
                  </h4>
                </div>
                <b
                  >{{ group.courses.length }}
                  {{ t("studentCurriculum.courseUnit") }}</b
                >
              </header>
              <div class="semester-summary">
                <span>{{
                  t("curriculumTemplate.creditsCredits", {
                    credits: group.credits,
                  })
                }}</span>
                <span
                  >{{ group.totalHours }} {{ t("businessLabels.hours") }}</span
                >
              </div>
              <ul v-if="group.courses.length" class="semester-courses">
                <li v-for="course in group.courses" :key="course.id">
                  <div>
                    <span>{{ course.moduleName }}</span>
                    <b>{{ course.courseName }}</b>
                    <small
                      >{{ course.courseCode }} ·
                      {{ courseTypeLabels[course.type] }}</small
                    >
                  </div>
                  <strong
                    >{{ course.credits
                    }}<small>{{ t("businessLabels.credits") }}</small></strong
                  >
                </li>
              </ul>
              <p v-else class="semester-empty">
                {{ t("curriculumTemplate.noCoursesScheduledThisSemester") }}
              </p>
            </article>
          </section>
        </template>
      </main>
    </div>

    <CurriculumPlanDialogs
      ref="planEditor"
      :majors="majors"
      :confirm-published-change="confirmPublishedChange"
      @saved="loadPlans(false)"
    />

    <CurriculumModuleDialogs
      v-if="selected"
      :key="selected.id"
      ref="moduleEditor"
      :plan-id="selected.id"
      :module-count="selected.modules?.length ?? 0"
      :schooling-years="selected.schoolingYears"
      :courses="courses"
      :course-groups="courseGroups"
      :course-type-labels="courseTypeLabels"
      :confirm-published-change="confirmPublishedChange"
      @saved="selected?.id === $event && loadDetail($event)"
    />

    <CourseGroupDialog
      v-if="canManageCourseGroups"
      ref="groupEditor"
      :course-groups="courseGroups"
      :courses="courses"
      :load-course-groups="loadCourseGroups"
    />
  </div>
</template>
