<script setup lang="ts">
import ExamRosterDrawer from "../components/ExamRosterDrawer.vue"
import ExamSignInExport from "../components/ExamSignInExport.vue"
import { Delete, Download, Plus, Promotion, Refresh, UserFilled, Setting } from "@element-plus/icons-vue"
import ExamPlanDialog from "../components/ExamPlanDialog.vue"
import ExamSessionDialog from "../components/ExamSessionDialog.vue"
import { useExamsPage } from '../composables/useExamsPage'

const {
  t, isManager, isTeacher, plans, selected, sessionPage, sessionPageSize, sessionTotal,
  planSessionTotal, sessionLoading, personal, terms, tasks, rooms, buildings, timeSlots, timeText,
  dateOnlyText, periodLabel, loading, arrangeLoading, arrangementJob, arrangementJobRunning,
  arrangementProgress, signInExport, removeLoading, deletePlanLoading, planEditor, sessionEditor,
  teachers, roster, selectedSessionIds, sessionFilter, statusLabels, filteredSessions,
  sessionRooms, hasRoomAssignment, sessionInvigilatorNames, load, selectPlan, reloadSelectedPlan,
  applySessionFilters, changeSessionPage, changeSessionPageSize, removeSession,
  removeSelectedSessions, selectFilteredSessions, clearSessionSelection, toggleSessionSelection,
  autoArrange, publishPlan, deleteDraftPlan,
} = useExamsPage()
</script>

<template>
  <div class="page-stack exam-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.examinationOffice') }}</span>
        <h2>
          {{
            isManager
              ? t("examsTemplate.examsAndRooms")
              : isTeacher
                ? t("examsTemplate.myInvigilation")
                : t("examsTemplate.myExams")
          }}
        </h2>
        <p>
          {{
            isManager
              ? t(
                  "examsTemplate.scheduleExamsByTimetablePeriodMixClassesOfTheSameCourseInRoomsAndAssignInvigilatorsAutomatically",
                )
              : t("examsTemplate.viewTheUniversitySPublishedExamSchedule")
          }}
        </p>
      </div>
      <el-button
        v-if="isManager"
        type="primary"
        :icon="Plus"
        @click="planEditor?.openPlan()"
        >{{ t("examsTemplate.newExamPlan") }}</el-button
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
            <span>{{ t('displayLabels.examTimeline') }}</span>
            <h3>{{ selected.name }}</h3>
            <p>
              {{
                t("examsTemplate.termCountExamSessions", {
                  term: selected.termName,
                  count: planSessionTotal,
                })
              }}
            </p>
          </div>
          <div class="exam-actions">
            <el-button
              :icon="Download"
              :loading="signInExport?.exportLoading"
              :disabled="planSessionTotal === 0"
              @click="signInExport?.open()"
              >{{ t("examsTemplate.exportExamSignInSheets") }}</el-button
            >
            <el-button
              v-if="selected.status === 'Draft'"
              @click="autoArrange('rooms')"
              :loading="arrangeLoading"
              :disabled="arrangementJobRunning"
              >{{ t("workflowBatch.assignExamRooms") }}</el-button
            >
            <el-button
              v-if="selected.status === 'Draft'"
              @click="autoArrange('invigilators')"
              :loading="arrangeLoading"
              :disabled="arrangementJobRunning"
              >{{ t("workflowBatch.assignInvigilators") }}</el-button
            >
            <el-button
              v-if="selected.status === 'Draft'"
              :icon="Setting"
              @click="autoArrange('all')"
              :loading="arrangeLoading"
              :disabled="arrangementJobRunning"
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
              v-if="selected.status === 'Draft'"
              type="danger"
              plain
              :icon="Delete"
              :loading="deletePlanLoading"
              :disabled="arrangementJobRunning"
              @click="deleteDraftPlan"
              >{{ t("workflowBatch.deleteDraft") }}</el-button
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
                : t('examsTemplate.schedulingExamsInTheBackground')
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
        <ExamSignInExport
          ref="signInExport"
          :key="selected.id"
          :plan-id="selected.id"
          :rooms="rooms"
          :buildings="buildings"
        />
        <div class="exam-filter-bar">
          <el-input
            v-model="sessionFilter.keyword"
            clearable
            :placeholder="
              t('batchBusiness.filterByCourseCourseNumberOrTeachingClassNumber')
            "
            @keyup.enter="applySessionFilters"
            @clear="applySessionFilters"
          />
          <el-select
            v-model="sessionFilter.allocation"
            clearable
            :placeholder="t('batchBusiness.allAssignmentStatuses')"
            @change="applySessionFilters"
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
          <el-button :loading="sessionLoading" @click="applySessionFilters">{{
            t("businessLabels.search")
          }}</el-button>
          <span>
            {{
              t("examsTemplate.shownOnThisPageTotalMatchTheFilters", {
                shown: filteredSessions.length,
                total: sessionTotal,
              })
            }}
            <template v-if="sessionTotal !== planSessionTotal">
              {{
                t("examsTemplate.countInThePlan", { count: planSessionTotal })
              }}
            </template>
          </span>
          <template v-if="selected.status === 'Draft'">
            <el-button link type="primary" @click="selectFilteredSessions">{{
              t("examsTemplate.selectThisPage")
            }}</el-button>
            <el-button link @click="clearSessionSelection">{{
              t("workflowBatch.clearSelection")
            }}</el-button>
            <el-tag v-if="selectedSessionIds.length" type="info">{{
              t("examsTemplate.countSelected", {
                count: selectedSessionIds.length,
              })
            }}</el-tag>
            <el-button
              type="danger"
              plain
              :icon="Delete"
              :loading="removeLoading"
              :disabled="selectedSessionIds.length === 0"
              @click="removeSelectedSessions"
              >{{ t("examsTemplate.removeSelectedSessions") }}</el-button
            >
          </template>
        </div>
        <div class="exam-timeline" v-loading="sessionLoading">
          <article
            v-for="session in filteredSessions"
            :key="session.id"
            :class="{ unassigned: !hasRoomAssignment(session) }"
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
                <template v-if="sessionRooms(session).length">
                  <span
                    v-for="room in sessionRooms(session)"
                    :key="room.examRoomId"
                    class="exam-room-chip"
                  >
                    {{ room.buildingName }} · {{ room.classroomName }} ·
                    {{
                      t("examsTemplate.classClassCountRoomTotalCountStudents", {
                        classCount: room.seatCount,
                        totalCount: room.totalSeatCount,
                      })
                    }}
                    <el-tag v-if="room.isMixed" size="small" type="success">{{
                      t("examsTemplate.mixedClasses")
                    }}</el-tag>
                  </span>
                </template>
                <template v-else-if="session.classroomId"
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
                · {{ session.studentCount }} {{ t("graduationAudits.people") }}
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
                sessionInvigilatorNames(session).length
                  ? sessionInvigilatorNames(session).join(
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
            v-if="planSessionTotal === 0"
            :description="
              t(
                'examsTemplate.noExamSessionsScheduledSelectScheduleSessionsInBulkToBegin',
              )
            "
          />
          <el-empty
            v-else-if="sessionTotal === 0"
            :description="t('examsTemplate.noExamSessionsMatchTheFilters')"
          />
        </div>
        <el-pagination
          v-if="sessionTotal > 0"
          class="exam-pagination"
          background
          :current-page="sessionPage"
          :page-size="sessionPageSize"
          :page-sizes="[10, 20, 50, 100]"
          :total="sessionTotal"
          layout="total, sizes, prev, pager, next"
          @current-change="changeSessionPage"
          @size-change="changeSessionPageSize"
        />
      </section>
    </template>

    <section v-else class="exam-ticket-grid" v-loading="loading">
      <article v-for="item in personal" :key="item.id">
        <div class="exam-ticket-date">
          <b>{{ dateOnlyText(item.examDate) }}</b>
          <span>{{ timeText(item.startsAt) }}—{{ timeText(item.endsAt) }}</span>
        </div>
        <div>
          <span>{{ item.courseCode }} · {{ item.taskNumber }}</span>
          <h3>{{ item.courseName }}</h3>
          <p>
            {{
              item.buildingName
                ? `${item.buildingName} · ${item.classroomName}`
                : t("dashboard.student.examRoomPending")
            }}
          </p>
          <el-tag
            v-if="!isTeacher && item.seatNumber"
            size="small"
            type="success"
            >{{ t("batchBusiness.seatNumber") }} {{ item.seatNumber }}</el-tag
          >
        </div>
        <footer>
          <el-icon><UserFilled /></el-icon>
          {{
            isTeacher
              ? t("examsTemplate.countCandidates", { count: item.studentCount })
              : t("examsTemplate.invigilatorsNames", {
                  names:
                    item.invigilatorNames.join(
                      t("academicPlanning.separator"),
                    ) || t("examsTemplate.toBeAssigned2"),
                })
          }}
        </footer>
      </article>
      <el-empty
        v-if="!personal.length"
        :description="t('examsTemplate.noPublishedExamSchedule')"
      />
    </section>

    <!-- Plan Dialog -->
    <ExamPlanDialog v-if="isManager" ref="planEditor" :terms="terms" :reload="load" />
    <ExamSessionDialog
      v-if="isManager && selected"
      :key="selected.id"
      ref="sessionEditor"
      :selected="selected"
      :tasks="tasks"
      :rooms="rooms"
      :buildings="buildings"
      :initial-teachers="teachers"
      :time-slots="timeSlots"
      :reload="reloadSelectedPlan"
    />

    <!-- Roster Drawer -->
    <ExamRosterDrawer ref="roster" :key="'roster-' + selected?.id" />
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
.exam-room-chip {
  display: block;
  margin: 3px 0;
}
.exam-pagination {
  justify-content: flex-end;
  margin-top: 18px;
}
@media (max-width: 720px) {
  .exam-actions {
    justify-content: flex-start;
  }
  .exam-pagination {
    justify-content: center;
  }
}
</style>
