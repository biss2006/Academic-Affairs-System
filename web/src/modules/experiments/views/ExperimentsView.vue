<script setup lang="ts">
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, ref } from "vue";
import { Calendar, Plus, Refresh } from "@element-plus/icons-vue";
import ProjectList from "../components/ProjectList.vue";
import { useProjectQuery } from "../composables/useProjectQuery";
import { useAuthStore } from "../../../stores/auth";
import {
  academicTermLabel,
  academicTermOptionClass,
} from "../../../utils/academicTerms";
import BatchSessionDialog from "../components/BatchSessionDialog.vue";
import ProjectDialog from "../components/ProjectDialog.vue";
import SessionDialog from "../components/SessionDialog.vue";
const batchSessions = ref<InstanceType<typeof BatchSessionDialog>>();
const projectEditor = ref<InstanceType<typeof ProjectDialog>>();

const auth = useAuthStore();
const isStudent = computed(() => auth.user?.roles.includes("Student") ?? false);
const {
  loading, terms, termId, projects, projectGroups, total, page, pageSize, selectedProjectIds,
  options, modeFilter, statusFilter, offeringCollegeId, courseKeyword, classKeyword,
  teacherKeyword, taskKeyword, load, searchTaskOptions, changePage, changePageSize,
} = useProjectQuery(isStudent);
const sessionEditor = ref<InstanceType<typeof SessionDialog>>();
function instructorsForProject(projectId: string) {
  const taskId = projects.value.find(project => project.id === projectId)?.teachingTaskId;
  return options.value.teachers.filter(
    teacher => teacher.teachingTaskId === projectId || teacher.teachingTaskId === taskId,
  );
}
</script>

<template>
  <div class="page-stack experiment-page">
    <section class="page-intro experiment-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.laboratoryOperations') }}</span>
        <h2>
          {{
            isStudent
              ? t("experimentsDynamic.myLabs")
              : t("experimentsDynamic.manage")
          }}
        </h2>
        <p v-if="isStudent">
          {{
            t(
              "experimentsTemplate.viewScheduledLabClassesOrSelectAnAvailableTimeForYourAssignedLabProject",
            )
          }}
        </p>
        <p v-else>
          {{
            t(
              "experimentsTemplate.scheduledLabsUseThePublishedTimetableOnlySelfBookedLabsRequireSessionsHere",
            )
          }}
        </p>
      </div>
      <div class="intro-actions">
        <el-button v-if="!isStudent" :icon="Calendar" @click="batchSessions?.open()">
          {{ t("experimentsTemplate.openSessionsInBulk") }}
        </el-button>
        <el-button
          v-if="!isStudent"
          type="primary"
          :icon="Plus"
          @click="projectEditor?.openCreateProject()"
        >
          {{ t("experimentsTemplate.setUpLabTasksInBulk") }}
        </el-button>
        <el-button :icon="Refresh" @click="load">{{
          t("businessLabels.refresh")
        }}</el-button>
      </div>
    </section>

    <section
      v-if="!isStudent"
      class="lab-rail"
      :aria-label="t('experimentsTemplate.labArrangementModes')"
    >
      <article class="rail-lane centralized">
        <span class="rail-code">{{
          t("experimentsTemplate.fixedScheduled")
        }}</span>
        <b>{{ t("experimentsTemplate.scheduledClass") }}</b>
        <p>
          {{
            t(
              "experimentsTemplate.theEntireClassAttendsAtTheScheduledTimeAndLaboratory",
            )
          }}
        </p>
      </article>
      <div class="rail-switch" aria-hidden="true"><i /><i /></div>
      <article class="rail-lane flexible">
        <span class="rail-code">{{
          t("experimentsTemplate.openSelfBooked")
        }}</span>
        <b>{{ t("experimentsTemplate.openBooking") }}</b>
        <p>
          {{
            t(
              "experimentsTemplate.studentsChooseAnAvailableSessionForTheSameLabContentWithOneBookingPerProject",
            )
          }}
        </p>
      </article>
    </section>

    <section class="experiment-toolbar">
      <el-select
        v-model="termId"
        clearable
        :placeholder="t('businessLabels.allTerms')"
        @change="searchTaskOptions"
      >
        <el-option
          v-for="term in terms"
          :key="term.id"
          :label="academicTermLabel(term)"
          :value="term.id"
          :class="academicTermOptionClass(term)"
        />
      </el-select>
      <template v-if="!isStudent">
        <el-select
          v-model="offeringCollegeId"
          clearable
          filterable
          :placeholder="t('courses.college')"
          @change="searchTaskOptions"
        >
          <el-option
            v-for="college in options.colleges"
            :key="college.collegeId"
            :label="college.collegeName"
            :value="college.collegeId"
          />
        </el-select>
        <el-input
          v-model="courseKeyword"
          clearable
          :placeholder="t('experimentsTemplate.courseNameOrCode')"
          @keyup.enter="searchTaskOptions"
          @clear="searchTaskOptions"
        />
        <el-input
          v-model="classKeyword"
          clearable
          :placeholder="t('batchBusiness.teachingClass')"
          @keyup.enter="searchTaskOptions"
          @clear="searchTaskOptions"
        />
        <el-input
          v-model="teacherKeyword"
          clearable
          :placeholder="t('batchBusiness.instructor')"
          @keyup.enter="searchTaskOptions"
          @clear="searchTaskOptions"
        />
        <el-input
          v-model="taskKeyword"
          clearable
          :placeholder="t('experimentsTemplate.teachingTaskNumber')"
          @keyup.enter="searchTaskOptions"
          @clear="searchTaskOptions"
        />
        <el-select
          v-model="modeFilter"
          clearable
          :placeholder="t('experimentsTemplate.allArrangementModes')"
          @change="changePage(1)"
        >
          <el-option
            :label="t('experimentsTemplate.scheduled')"
            value="Centralized"
          />
          <el-option
            :label="t('experimentsTemplate.selfBooked')"
            value="SelfScheduled"
          />
        </el-select>
        <el-select
          v-model="statusFilter"
          clearable
          :placeholder="t('businessLabels.allStatus')"
          @change="changePage(1)"
        >
          <el-option :label="t('businessLabels.draft')" value="Draft" />
          <el-option
            :label="t('evaluationBatch.inProgress')"
            value="Published"
          />
          <el-option :label="t('graduationClearance.closed')" value="Closed" />
        </el-select>
      </template>
      <span class="result-note">{{
        isStudent
          ? t("experimentsDynamic.studentCount", {
              courses: projectGroups.length,
              projects: total,
            })
          : t("experimentsDynamic.classCount", { count: total })
      }}</span>
    </section>

    <ProjectList
      v-model="selectedProjectIds"
      :projects="projects"
      :project-groups="projectGroups"
      :is-student="isStudent"
      :loading="loading"
      :load="load"
      @create="projectEditor?.openCreateProject()"
      @edit="projectEditor?.openEditProject($event)"
      @correct="projectEditor?.openCorrectPublishedProject($event)"
      @schedule="sessionEditor?.openSession($event)"
    />

    <el-pagination
      v-if="!isStudent && total > pageSize"
      class="experiment-pagination"
      background
      layout="total, sizes, prev, pager, next"
      :current-page="page"
      :page-size="pageSize"
      :page-sizes="[10, 20, 50, 100]"
      :total="total"
      @current-change="changePage"
      @size-change="changePageSize"
    />

    <ProjectDialog
      ref="projectEditor"
      v-model:offering-college-id="offeringCollegeId"
      v-model:course-keyword="courseKeyword"
      :options="options"
      @search="searchTaskOptions"
      @saved="load"
    />

    <SessionDialog
      ref="sessionEditor"
      :projects="projects"
      :periods="options.periods"
      :experiment-classrooms="options.classrooms"
      :instructors-for-project="instructorsForProject"
      @saved="load"
    />

    <BatchSessionDialog
      ref="batchSessions"
      :projects="projects"
      :periods="options.periods"
      :experiment-classrooms="options.classrooms"
      :instructors-for-project="instructorsForProject"
      @saved="load"
    />
  </div>
</template>

<style scoped src="./experiments.css"></style>
