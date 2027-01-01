<script setup lang="ts">
import ExamRosterDrawer from "../components/ExamRosterDrawer.vue"
import MakeupEnrollmentDialog from "../components/MakeupEnrollmentDialog.vue"
import MakeupScoreDialog from "../components/MakeupScoreDialog.vue"
import { Plus, Promotion, Refresh, Setting, MagicStick } from "@element-plus/icons-vue"
import ExamPlanDialog from "../components/ExamPlanDialog.vue"
import ExamSessionDialog from "../components/ExamSessionDialog.vue"
import { useMakeupExamsPage } from '../composables/useMakeupExamsPage'
import PersonalMakeupSessions from '../components/PersonalMakeupSessions.vue'

const {
  t, isManager, isTeacher, plans, selected, terms, tasks, rooms, buildings, timeSlots,
  timeText, dateOnlyText, periodLabel, loading, arrangeLoading, arrangementJob,
  arrangementJobRunning, arrangementProgress, planEditor, sessionEditor, teachers, roster,
  enrollment, selectedSessionIds, sessionFilter, statusLabels, filteredSessions, load, selectPlan,
  removeSession, selectFilteredSessions, clearSessionSelection, toggleSessionSelection,
  autoArrange, publishPlan, archivePlan, autoJobId, autoJobStatus, autoJobProgress, autoJobMessage,
  startAutoCreate, personalMakeupSessions,
} = useMakeupExamsPage()
</script>

<template>
  <div class="page-stack exam-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.makeUpExamination') }}</span>
        <h2>
          {{
            isManager
              ? t("examsTemplate.makeupExamScheduling")
              : isTeacher
                ? t("examsTemplate.makeupExamInvigilation")
                : t("examsTemplate.myMakeupExams")
          }}
        </h2>
        <p>
          {{
            isManager
              ? t(
                  "examsTemplate.scheduleMakeupExamsForStudentsWhoFailedMissedAnExamOrReceivedAnApprovedDeferralRegisterCandidatesAndEnterScores",
                )
              : t("examsTemplate.viewThePublishedMakeupExamSchedule")
          }}
        </p>
      </div>
      <el-button
        v-if="isManager"
        type="primary"
        :icon="Plus"
        @click="planEditor?.openPlan()"
        >{{ t("examsTemplate.newMakeupExamPlan") }}</el-button
      >
      <el-button v-else :icon="Refresh" @click="load">{{
        t("workflowBatch.refreshSchedule")
      }}</el-button>
    </section>

    <template v-if="isManager">
      <section class="exam-plan-strip">
        <button
          v-for="plan in plans"
          :key="plan.id"
          :class="{
            active: selected?.id === plan.id,
            'historical-record': !plan.termIsCurrent && !plan.termIsArchived,
            'archived-record': plan.termIsArchived,
          }"
          @click="selectPlan(plan.id)"
        >
          <span>{{ plan.termName }}</span><b>{{ plan.name }}</b>
          <small>{{
            t("examsTemplate.countSessions", { count: plan.sessionCount })
          }}</small><i>{{ statusLabels[plan.status] }}</i>
        </button>
      </section>
      <section v-if="selected" class="exam-board" v-loading="loading">
        <header>
          <div>
            <span>{{ t('displayLabels.makeUpExamTimeline') }}</span>
            <h3>{{ selected.name }}</h3>
            <p>
              {{
                t("examsTemplate.termCountMakeupExamSessions", {
                  term: selected.termName,
                  count: selected.sessions.length,
                })
              }}
            </p>
          </div>
          <div class="exam-actions">
            <el-button
              v-if="selected.status === 'Draft'"
              :icon="MagicStick"
              type="success"
              :disabled="arrangementJobRunning"
              @click="startAutoCreate"
              >{{ t("examsTemplate.generateAutomatically") }}</el-button
            >
            <el-button
              v-if="selected.status === 'Draft'"
              @click="autoArrange('rooms')"
              :loading="arrangeLoading"
              :disabled="
                arrangementJobRunning ||
                ['Queued', 'Running'].includes(autoJobStatus ?? '')
              "
              >{{ t("workflowBatch.assignExamRooms") }}</el-button
            >
            <el-button
              v-if="selected.status === 'Draft'"
              @click="autoArrange('invigilators')"
              :loading="arrangeLoading"
              :disabled="
                arrangementJobRunning ||
                ['Queued', 'Running'].includes(autoJobStatus ?? '')
              "
              >{{ t("workflowBatch.assignInvigilators") }}</el-button
            >
            <el-button
              v-if="selected.status === 'Draft'"
              :icon="Setting"
              @click="autoArrange('all')"
              :loading="arrangeLoading"
              :disabled="
                arrangementJobRunning ||
                ['Queued', 'Running'].includes(autoJobStatus ?? '')
              "
              >{{ t("workflowBatch.completeAll") }}</el-button
            >
            <el-button
              v-if="selected.status === 'Draft'"
              :icon="Plus"
              :disabled="arrangementJobRunning"
              @click="sessionEditor?.openSession()"
              >{{ t("workflowBatch.scheduleSessionsInBulk") }}</el-button
            >
            <el-button
              v-if="selected.status === 'Draft'"
              type="primary"
              :icon="Promotion"
              :disabled="arrangementJobRunning"
              @click="publishPlan"
              >{{ t("workflowBatch.publishPlan") }}</el-button
            >
            <el-button
              v-if="selected.status === 'Published'"
              type="info"
              @click="archivePlan"
              >{{ t("archive.archive") }}</el-button
            >
          </div>
        </header>
        <el-alert
          v-if="arrangementJob"
          :title="
            arrangementJob.status === 'Failed'
              ? t('examsTemplate.backgroundSchedulingFailed')
              : arrangementJob.status === 'Succeeded'
                ? t('examsTemplate.backgroundSchedulingCompleted')
                : t('examsTemplate.schedulingMakeupExamsInTheBackground')
          "
          :type="
            arrangementJob.status === 'Failed'
              ? 'error'
              : arrangementJob.status === 'Succeeded'
                ? 'success'
                : 'info'
          "
          :closable="false"
          show-icon
          style="margin-bottom: 16px"
        >
          <template #default>
            <p>
              {{
                arrangementJob.errorMessage ||
                arrangementJob.resultMessage ||
                arrangementJob.currentStep ||
                t("examsTemplate.waitingForTheBackgroundTask")
              }}
            </p>
            <el-progress
              v-if="arrangementJobRunning"
              :percentage="arrangementProgress"
              :show-text="false"
              :stroke-width="6"
              :indeterminate="arrangementJob.status === 'Running'"
            />
          </template>
        </el-alert>
        <div
          v-if="
            autoJobId &&
            autoJobStatus !== 'Succeeded' &&
            autoJobStatus !== 'Failed'
          "
          style="margin-bottom: 16px"
        >
          <el-alert :title="autoJobMessage" type="info" :closable="false">
            <template #default>
              <el-progress :percentage="autoJobProgress" :stroke-width="8" />
            </template>
          </el-alert>
        </div>
        <div class="exam-filter-bar">
          <el-input
            v-model="sessionFilter.keyword"
            clearable
            :placeholder="
              t('batchBusiness.filterByCourseCourseNumberOrTeachingClassNumber')
            "
          />
          <el-select
            v-model="sessionFilter.allocation"
            clearable
            :placeholder="t('batchBusiness.allAssignmentStatuses')"
          >
            <el-option
              :label="t('batchBusiness.awaitingExamRoomAssignment')"
              value="room"
            />
            <el-option
              :label="t('batchBusiness.invigilatorsStillNeeded')"
              value="invigilator"
            />
            <el-option
              :label="t('batchBusiness.assignmentComplete')"
              value="complete"
            />
          </el-select>
          <span>{{
            t("examsTemplate.showingShownTotalSessions", {
              shown: filteredSessions.length,
              total: selected.sessions.length,
            })
          }}</span>
          <template v-if="selected.status === 'Draft'">
            <el-button link type="primary" @click="selectFilteredSessions">{{
              t("workflowBatch.selectFilteredResults")
            }}</el-button>
            <el-button link @click="clearSessionSelection">{{
              t("workflowBatch.clearSelection")
            }}</el-button>
            <el-tag v-if="selectedSessionIds.length" type="info">{{
              t("examsTemplate.countSelected", {
                count: selectedSessionIds.length,
              })
            }}</el-tag>
          </template>
        </div>
        <div class="exam-timeline">
          <article
            v-for="session in filteredSessions"
            :key="session.id"
            :class="{ unassigned: !session.classroomId }"
          >
            <time>
              <el-checkbox
                v-if="selected.status === 'Draft'"
                :model-value="selectedSessionIds.includes(session.id)"
                @change="toggleSessionSelection(session.id, Boolean($event))"
                >{{ t("batchBusiness.select") }}</el-checkbox
              >
              <b>{{ dateOnlyText(session.examDate) }}</b>
              <span>{{ periodLabel(session) }}</span>
            </time>
            <div>
              <span>{{ session.courseCode }} · {{ session.taskNumber }}</span>
              <h4>{{ session.courseName }}</h4>
              <p>
                <template v-if="session.classroomId"
                  >{{ session.buildingName }} · {{ session.classroomName }} ·
                  {{
                    t("examsTemplate.capacitySeats", {
                      capacity: session.classroomCapacity,
                    })
                  }}</template
                >
                <template v-else
                  ><el-tag size="small" type="warning">{{
                    t("batchBusiness.awaitingExamRoomAssignment")
                  }}</el-tag></template
                >
                · {{ session.enrolledCount ?? session.studentCount ?? 0 }}
                {{ t("graduationAudits.people") }}
                <template v-if="session.requiredBuildingName">{{
                  t("examsTemplate.restrictedToBuilding", {
                    building: session.requiredBuildingName,
                  })
                }}</template>
                <template v-if="session.requiredInvigilatorCount > 1">{{
                  t("examsTemplate.countInvigilators", {
                    count: session.requiredInvigilatorCount,
                  })
                }}</template>
              </p>
            </div>
            <div class="exam-staff">
              <span>{{ t("workflowBatch.invigilation") }}</span>
              <b>{{
                session.invigilatorNames.length
                  ? session.invigilatorNames.join(
                      t("academicPlanning.separator"),
                    )
                  : t("examsTemplate.toBeAssigned")
              }}</b>
              <small
                >{{ timeText(session.startsAt) }}—{{
                  timeText(session.endsAt)
                }}</small
              >
            </div>
            <div class="exam-row-actions">
              <el-button link type="primary" @click="roster?.open(session.id)">{{
                t("batchBusiness.candidateList")
              }}</el-button>
              <el-button
                v-if="selected.status === 'Draft'"
                link
                type="success"
                @click="enrollment?.open(session)"
                >{{ t("examsTemplate.registerCandidates") }}</el-button
              >
              <el-button
                v-if="selected.status === 'Draft'"
                link
                type="primary"
                @click="sessionEditor?.openSession(session)"
                >{{ t("businessLabels.edit") }}</el-button
              >
              <el-button
                v-if="selected.status === 'Draft'"
                link
                type="danger"
                @click="removeSession(session)"
                >{{ t("businessLabels.remove") }}</el-button
              >
            </div>
          </article>
          <el-empty
            v-if="!selected.sessions.length"
            :description="
              t(
                'examsTemplate.noMakeupSessionsScheduledSelectScheduleSessionsInBulkToBegin',
              )
            "
          />
          <el-empty
            v-else-if="!filteredSessions.length"
            :description="t('examsTemplate.noMakeupSessionsMatchTheFilters')"
          />
        </div>
      </section>
    </template>

    <PersonalMakeupSessions :state="personalMakeupSessions" />

    <!-- Plan Dialog -->
    <ExamPlanDialog v-if="isManager" ref="planEditor" makeup :terms="terms" :reload="load" />
    <ExamSessionDialog
      v-if="isManager && selected"
      :key="selected.id"
      ref="sessionEditor"
      makeup
      :selected="selected"
      :tasks="tasks"
      :rooms="rooms"
      :buildings="buildings"
      :initial-teachers="teachers"
      :time-slots="timeSlots"
      :reload="() => selectPlan(selected.id)"
    />

    <ExamRosterDrawer ref="roster" :key="'roster-' + selected?.id" makeup />
    <MakeupEnrollmentDialog
      v-if="selected"
      :key="'enroll-' + selected.id"
      ref="enrollment"
      :date-only-text="dateOnlyText"
      :period-label="periodLabel"
      @enrolled="selectPlan(selected.id)"
    />
    <MakeupScoreDialog ref="scoreEditor" :date-only-text="dateOnlyText" @saved="load" />
  </div>
</template>
<style scoped>
.exam-actions {
  display: flex;
  gap: 8px;
  flex-wrap: wrap;
  justify-content: flex-end;
}
.exam-filter-bar {
  display: flex;
  align-items: center;
  gap: 10px;
}
.exam-filter-bar {
  margin-bottom: 16px;
  flex-wrap: wrap;
}
.exam-filter-bar .el-input {
  width: min(320px, 100%);
}
.exam-filter-bar .el-select {
  width: 180px;
}
.exam-timeline article.unassigned {
  border-left-color: #e6a23c;
}
@media (max-width: 720px) {
  .exam-actions {
    justify-content: flex-start;
  }
}
</style>
