<script setup lang="ts">
import { Plus, Refresh, Search } from "@element-plus/icons-vue"
import MoodleBatchDialogs from "../components/MoodleBatchDialogs.vue"
import TeachingTaskEditor from "../components/TeachingTaskEditor.vue"
import PublicTaskGenerator from "../components/PublicTaskGenerator.vue"
import { academicTermLabel, academicTermOptionClass } from "../../../utils/academicTerms"
import { useTeachingTasksPage } from '../composables/useTeachingTasksPage'

const {
  t, isSuperAdmin, isAcademicAdmin, canGeneratePublic, loading, rows, total, editor, generator,
  moodleDialog, moodleBatch, moodleSaving, moodleAvailable, moodleTeacherSync, moodleStudentSync,
  moodleTask, moodleUrl, selectedRows, terms, courses, majors, query, cursors, hasMore, nextPage,
  previousPage, resetCursor, statusLabels, availableClasses, manageableCourses, courseColleges,
  selectedDraftRows, selectedPublishedRows, moodleBatchLoading, moodleBatchTargets,
  moodleStudentTargets, syncMoodleStudentsBatch, createMoodleBatch, selectedClosedRows,
  responsibilityText, canManageRow, editMoodle, syncMoodleStudents, syncMoodleTeachers,
  createMoodle, copyMoodle, saveMoodle, rowSelectable, onTaskSelectionChanged, load, resetFilters,
  remove, publish, closeTask, unarchive, batchAction,
} = useTeachingTasksPage()
</script>

<template>
  <div class="page-stack">
    <MoodleBatchDialogs
      ref="moodleBatch"
      :terms="terms"
      :academic-term-id="query.academicTermId"
      :course-colleges="courseColleges"
      :manageable-courses="manageableCourses"
      :reload="load"
    />
    <el-dialog v-model="moodleDialog" :title="t('moodle.manage')" width="min(560px, 95vw)">
      <p>{{ t('moodle.hint') }}</p>
      <el-input v-model="moodleUrl" maxlength="2048" :placeholder="t('moodle.placeholder')" clearable />
      <template #footer>
        <el-button v-if="moodleStudentSync && moodleTask?.status === 'Published' && moodleTask?.moodleCourseUrl" :loading="moodleSaving" @click="syncMoodleStudents">{{ t('moodle.students') }}</el-button>
        <el-button v-if="moodleAvailable && moodleTask?.status === 'Published' && !moodleTask?.moodleCourseUrl" :loading="moodleSaving" @click="copyMoodle">{{ t('moodle.copy') }}</el-button>
        <el-button v-if="moodleTeacherSync && moodleTask?.status === 'Published' && moodleTask?.moodleCourseUrl" :loading="moodleSaving" @click="syncMoodleTeachers">{{ t('moodle.syncTeachers') }}</el-button>
        <el-button v-if="moodleAvailable && moodleTask?.status === 'Published' && !moodleTask?.moodleCourseUrl" :loading="moodleSaving" @click="createMoodle">{{ t('moodle.create') }}</el-button>
        <el-button @click="moodleDialog = false">{{ t('moodle.cancel') }}</el-button>
        <el-button type="primary" :loading="moodleSaving" @click="saveMoodle">{{ t('moodle.save') }}</el-button>
      </template>
    </el-dialog>
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.teachingCommission') }}</span>
        <h2>{{ t("dashboard.teacher.teachingTasks") }}</h2>
        <p>
          {{
            t(
              "teachingTaskTemplate.combineATermCourseInstructorsAndAdministrativeClassesIntoATeachingClassAvailableForSchedulingAndSelection",
            )
          }}
        </p>
      </div>
      <div class="page-actions">
        <el-button @click="moodleBatch?.openMoodleCourseExport()">{{ t('moodle.courseExport') }}</el-button>
        <el-button @click="moodleBatch?.openMoodleLinkBatch()">{{ t('moodle.batchLink') }}</el-button>
        <el-button v-if="isSuperAdmin || isAcademicAdmin" @click="moodleBatch?.openMoodleCategories()">{{ t('moodle.categoryMapping') }}</el-button>
        <el-button v-if="canGeneratePublic" @click="generator?.openGeneration()">{{
          t("teachingTaskTemplate.generateMergedPublicClasses")
        }}</el-button>
        <el-button type="primary" :icon="Plus" @click="editor?.openCreate()">{{
          t("teachingTaskTemplate.newTeachingTask")
        }}</el-button>
      </div>
    </section>

    <section class="task-summary">
      <div>
        <span>{{ t("personnel.currentResults") }}</span
        >{{ t("teachingTaskTemplate.countTeachingClasses", { count: total }) }}
      </div>
      <p>
        {{ responsibilityText }}
        {{
          t(
            "teachingTaskTemplate.publicationAlsoChecksInstructorQualificationsCapacityAndWeeksElectivesNeedNotBeLinkedToAdministrativeClasses",
          )
        }}
      </p>
    </section>

    <section class="data-card">
      <div class="filter-bar">
        <el-input
          v-model="query.keyword"
          :prefix-icon="Search"
          clearable
          :placeholder="
            t('teachingTaskTemplate.searchTaskNumberTeachingClassOrCourse')
          "
          @keyup.enter="
            resetCursor();
            load();
          "
        />
        <el-select
          v-model="query.academicTermId"
          clearable
          :placeholder="t('businessLabels.allTerms')"
        >
          <el-option
            v-for="item in terms"
            :key="item.id"
            :label="academicTermLabel(item)"
            :value="item.id"
            :class="academicTermOptionClass(item)"
          />
        </el-select>
        <el-select
          v-model="query.collegeId"
          clearable
          :placeholder="t('courses.allColleges')"
        >
          <el-option
            v-for="item in courseColleges"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="query.status"
          clearable
          :placeholder="t('businessLabels.allStatus')"
        >
          <el-option
            v-for="(label, value) in statusLabels"
            :key="value"
            :label="label"
            :value="value"
          />
        </el-select>
        <el-input
          v-model="query.teacherKeyword"
          :prefix-icon="Search"
          clearable
          :placeholder="t('batchBusiness.instructorNameOrEmployeeNumber')"
          @keyup.enter="
            resetCursor();
            load();
          "
        />
        <el-input
          v-model="query.classKeyword"
          :prefix-icon="Search"
          clearable
          :placeholder="t('batchBusiness.administrativeClassMajorOrClassCode')"
          @keyup.enter="
            resetCursor();
            load();
          "
        />
        <el-button
          type="primary"
          @click="
            resetCursor();
            load();
          "
          >{{ t("businessLabels.search") }}</el-button
        >
        <el-button :icon="Refresh" @click="resetFilters">{{
          t("businessLabels.reset")
        }}</el-button>
      </div>

      <div v-if="selectedRows.length" class="batch-action-bar">
        <div>
          <b>{{
            t("teachingTaskTemplate.countTeachingTasks", {
              count: selectedRows.length,
            })
          }}</b>
          <span>{{
            t(
              "teachingTaskTemplate.availableDraftDraftsPublishedPublishedArchivedArchived",
              {
                draft: selectedDraftRows.length,
                published: selectedPublishedRows.length,
                archived: selectedClosedRows.length,
              },
            )
          }}</span>
        </div>
        <div>
          <el-button :disabled="!moodleStudentTargets.length" :loading="moodleBatchLoading" @click="syncMoodleStudentsBatch">{{ t('moodle.studentsBatch') }}</el-button>
          <el-button :disabled="!moodleBatchTargets.length" :loading="moodleBatchLoading" @click="createMoodleBatch">{{ t('moodle.batchCreate') }}</el-button>
          <el-button
            type="success"
            plain
            :disabled="!selectedDraftRows.length"
            @click="batchAction('Publish', selectedDraftRows)"
          >
            {{
              t("teachingTaskTemplate.publishDraftsCount", {
                count: selectedDraftRows.length,
              })
            }}
          </el-button>
          <el-button
            type="danger"
            plain
            :disabled="!selectedDraftRows.length"
            @click="batchAction('Delete', selectedDraftRows)"
          >
            {{
              t("teachingTaskTemplate.deleteDraftsCount", {
                count: selectedDraftRows.length,
              })
            }}
          </el-button>
          <el-button
            type="warning"
            plain
            :disabled="!selectedPublishedRows.length"
            @click="batchAction('Archive', selectedPublishedRows)"
          >
            {{
              t("teachingTaskTemplate.archivePublishedCount", {
                count: selectedPublishedRows.length,
              })
            }}
          </el-button>
          <el-button
            type="primary"
            plain
            :disabled="!selectedClosedRows.length"
            @click="batchAction('Unarchive', selectedClosedRows)"
          >
            {{
              t("teachingTaskTemplate.restoreArchivedCount", {
                count: selectedClosedRows.length,
              })
            }}
          </el-button>
          <el-button
            type="danger"
            plain
            :disabled="!selectedClosedRows.length"
            @click="batchAction('Delete', selectedClosedRows)"
          >
            {{
              t("teachingTaskTemplate.deleteArchivedCount", {
                count: selectedClosedRows.length,
              })
            }}
          </el-button>
        </div>
      </div>

      <el-table
        v-loading="loading"
        :data="rows"
        class="data-table task-table"
        @selection-change="onTaskSelectionChanged"
      >
        <el-table-column
          type="selection"
          width="48"
          :selectable="rowSelectable"
        />
        <el-table-column
          :label="t('teachingTaskTemplate.taskNumber')"
          width="155"
          ><template #default="{ row }"
            ><span class="registry-number">{{ row.taskNumber }}</span></template
          ></el-table-column
        >
        <el-table-column
          :label="t('batchBusiness.teachingClassCourse')"
          min-width="230"
        >
          <template #default="{ row }">
            <div class="course-name">
              <b>{{ row.name }}</b>
              <span>{{ row.courseCode }} · {{ row.courseName }}</span>
              <small>{{
                ["GeneralRequired", "GeneralElective"].includes(
                  row.courseNature,
                )
                  ? t("teachingTaskTemplate.managedByUniversityAcademicAffairs")
                  : t("teachingTaskTemplate.managedByTheOfferingCollege")
              }}</small>
            </div>
          </template>
        </el-table-column>
        <el-table-column
          prop="termName"
          :label="t('batchBusiness.offeringTerm')"
          min-width="180"
        />
        <el-table-column
          :label="t('teachingTaskTemplate.instructors')"
          min-width="130"
          ><template #default="{ row }">{{
            row.teacherNames.join(t("academicPlanning.separator")) ||
            t("teachingTaskTemplate.notAssigned")
          }}</template></el-table-column
        >
        <el-table-column
          :label="t('businessLabels.administrativeClass')"
          min-width="150"
          ><template #default="{ row }">{{
            row.classNames.join(t("academicPlanning.separator")) ||
            t("teachingTaskTemplate.openEnrollment")
          }}</template></el-table-column
        >
        <el-table-column
          :label="t('teachingTaskTemplate.studentsCapacity')"
          width="105"
          ><template #default="{ row }"
            >{{ row.studentCount }} / {{ row.capacity }}</template
          ></el-table-column
        >
        <el-table-column :label="t('businessLabels.week')" width="105"
          ><template #default="{ row }">{{
            t("teachingTaskTemplate.weeksStartEnd", {
              start: row.startWeek,
              end: row.endWeek,
            })
          }}</template></el-table-column
        >
        <el-table-column
          :label="t('teachingTaskTemplate.regularPracticalHours')"
          width="135"
        >
          <template #default="{ row }"
            >{{ row.courseRegularScheduleHours }} /
            {{ row.coursePracticeHours }}</template
          >
        </el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="90"
          ><template #default="{ row }"
            ><span
              class="table-status"
              :class="{ off: row.status === 'Closed' }"
              >{{ statusLabels[row.status] }}</span
            ></template
          ></el-table-column
        >
        <el-table-column
          :label="t('businessLabels.actions')"
          width="280"
          fixed="right"
        >
          <template #default="{ row }">
            <el-button v-if="canManageRow(row)" link type="primary" @click="editMoodle(row)">{{ row.moodleCourseUrl ? t('moodle.linked') : t('moodle.manage') }}</el-button>
            <el-button
              v-if="canManageRow(row) && row.status === 'Draft'"
              link
              type="primary"
              @click="editor?.openEdit(row.id)"
              >{{ t("businessLabels.edit") }}</el-button
            >
            <el-button
              v-if="canManageRow(row) && row.status === 'Draft'"
              link
              type="success"
              @click="publish(row)"
              >{{ t("businessLabels.publish") }}</el-button
            >
            <el-button
              v-if="canManageRow(row) && row.status === 'Draft'"
              link
              type="danger"
              @click="remove(row)"
              >{{ t("businessLabels.delete") }}</el-button
            >
            <el-button
              v-if="canManageRow(row) && row.status === 'Published'"
              link
              type="warning"
              @click="closeTask(row)"
              >{{ t("archive.archive") }}</el-button
            >
            <el-button
              v-if="canManageRow(row) && row.status === 'Closed'"
              link
              type="primary"
              @click="unarchive(row)"
              >{{ t("baseData.unarchive") }}</el-button
            >
            <el-button
              v-if="canManageRow(row) && row.status === 'Closed'"
              link
              type="danger"
              @click="remove(row)"
              >{{ t("businessLabels.delete") }}</el-button
            >
            <span
              v-if="!canManageRow(row) && row.status !== 'Closed'"
              class="muted-action"
              >{{ t("teachingTaskTemplate.readOnly") }}</span
            >
            <span
              v-if="!canManageRow(row) && row.status === 'Closed'"
              class="muted-action"
              >{{ t("appUpdates.statuses.Archived") }}</span
            >
          </template>
        </el-table-column>
        <template #empty
          ><el-empty
            :description="
              t('teachingTaskTemplate.noTeachingTasksMatchTheFilters')
            "
        /></template>
      </el-table>
      <div class="pagination-bar">
        <span>{{
          t("teachingTaskTemplate.countTeachingClasses", { count: total })
        }}</span>
        <div v-if="cursors.length || hasMore" class="cursor-pager">
          <el-button
            :disabled="!cursors.length || loading"
            @click="previousPage"
            >{{ t("businessLabels.previous") }}</el-button
          ><span>{{
            t("teachingTaskTemplate.batchPage", { page: query.page })
          }}</span
          ><el-button
            type="primary"
            :disabled="!hasMore || loading"
            @click="nextPage"
            >{{ t("businessLabels.next") }}</el-button
          >
        </div>
      </div>
    </section>

    <TeachingTaskEditor
      ref="editor"
      :terms="terms"
      :courses="courses"
      :manageable-courses="manageableCourses"
      :course-colleges="courseColleges"
      :available-classes="availableClasses"
      :majors="majors"
      @saved="load"
    />
    <PublicTaskGenerator
      v-if="canGeneratePublic"
      ref="generator"
      :terms="terms"
      :academic-term-id="query.academicTermId"
      :courses="courses"
      :course-colleges="courseColleges"
      :available-classes="availableClasses"
      :majors="majors"
      @saved="load"
    />
  </div>
</template>
