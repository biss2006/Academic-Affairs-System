<script setup lang="ts">
import ScheduleEntryDialog from "../components/ScheduleEntryDialog.vue"
import SchedulePlanDialogs from "../components/SchedulePlanDialogs.vue"
import ConstraintDialogs from "../components/ConstraintDialogs.vue"
import { CopyDocument, EditPen, Plus, Promotion, Refresh, Search, Setting } from "@element-plus/icons-vue"
import { academicTermLabel, academicTermOptionClass } from "../../../utils/academicTerms"
import { useSchedulesPage } from '../composables/useSchedulesPage'
import ScheduleSettingsDrawer from '../components/ScheduleSettingsDrawer.vue'

const {
  t, plans, selected, terms, tasks, classrooms, campuses, buildings, constraints, detailLoading,
  planEditor, entryEditor, settingsDrawer, keyword, termId, weekdays, periods,
  statusLabels, patternLabels, isDraft, autoJob, autoLoading, autoProgress, autoProgressStatus,
  autoStatusText, autoSchedule, publishJob, publishLoading, publishProgress, publishProgressStatus,
  publishStatusText, publishPlan, scheduleJobLoading, filteredConstraints, entriesAt, timeLabel,
  loadSchedulingSettings, changeTerm, openManualHandling, loadDetail, refreshPlans, deletePlan,
  preflightSchedule, deleteEntry, scheduleSettingsDrawer,
} = useSchedulesPage()
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.timetableBoard') }}</span>
        <h2>{{ t("dashboard.admin.actions.schedules.label") }}</h2>
        <p>
          {{
            t(
              "schedulesTemplate.automaticallyAssignInstructorsClassesAndVenuesUsingPeriodTimesAndCourseConstraintsThenFineTuneIndividualEntries",
            )
          }}
        </p>
      </div>
      <div class="page-actions">
        <el-button :icon="Setting" @click="settingsDrawer = true">{{
          t("schedulesTemplate.schedulingRulesAndPeriods")
        }}</el-button>
        <el-button type="primary" :icon="Plus" @click="planEditor?.openPlan()">{{
          t("schedulesTemplate.newTimetableVersion2")
        }}</el-button>
      </div>
    </section>

    <section class="schedule-toolbar">
      <el-select
        v-model="termId"
        :placeholder="t('batchBusiness.selectTerm')"
        @change="changeTerm"
      >
        <el-option
          v-for="item in terms"
          :key="item.id"
          :label="academicTermLabel(item)"
          :value="item.id"
          :class="academicTermOptionClass(item)"
        />
      </el-select>
      <div class="schedule-version-strip">
        <button
          v-for="plan in plans"
          :key="plan.id"
          type="button"
          :class="{ active: selected?.id === plan.id }"
          @click="loadDetail(plan.id)"
        >
          <b>{{ plan.version }}</b>
          <span>{{ statusLabels[plan.status] }}</span>
          <small>{{
            t("schedulesDynamic.entries", { count: plan.entryCount })
          }}</small>
        </button>
        <span v-if="plans.length === 0">{{
          t("schedulesTemplate.noTimetableVersionsForThisTerm")
        }}</span>
      </div>
    </section>

    <section v-if="selected" v-loading="detailLoading" class="schedule-sheet">
      <header class="schedule-sheet-head">
        <div>
          <span>{{ selected.termName }} · {{ selected.version }}</span>
          <h3>{{ selected.name }}</h3>
          <p>
            {{
              t("schedulesDynamic.entriesStatus", {
                count: selected.entries.length,
                status: statusLabels[selected.status],
              })
            }}
          </p>
        </div>
        <div class="plan-actions">
          <el-button
            v-if="isDraft"
            :disabled="scheduleJobLoading"
            @click="planEditor?.openPlan(selected)"
            >{{ t("schedulesTemplate.editVersion") }}</el-button
          >
          <el-button
            v-if="selected.status === 'Published'"
            type="warning"
            plain
            :icon="EditPen"
            @click="planEditor?.openClone(selected)"
          >
            {{ t("schedulesTemplate.reviseAfterPublication") }}
          </el-button>
          <el-button
            v-else
            :icon="CopyDocument"
            :disabled="scheduleJobLoading"
            @click="planEditor?.openClone(selected)"
          >
            {{ t("schedulesTemplate.copyAndRevise") }}
          </el-button>
          <el-button
            v-if="isDraft"
            :disabled="scheduleJobLoading"
            @click="preflightSchedule"
          >
            {{ t("schedulesTemplate.checkBeforeScheduling") }}
          </el-button>
          <el-button
            v-if="isDraft"
            type="warning"
            plain
            :icon="Promotion"
            :loading="autoLoading"
            :disabled="publishLoading"
            @click="autoSchedule"
          >
            {{ t("operationsBatch.automaticScheduling") }}
          </el-button>
          <el-button
            v-if="isDraft"
            type="primary"
            :icon="Plus"
            :disabled="scheduleJobLoading"
            @click="entryEditor?.open()"
            >{{ t("schedulesTemplate.addScheduleEntry") }}</el-button
          >
          <el-button
            v-if="isDraft"
            type="success"
            :icon="Promotion"
            :loading="publishLoading"
            :disabled="autoLoading"
            @click="publishPlan"
          >
            {{
              publishLoading
                ? t("schedulesTemplate.checkingAndPublishing")
                : t("schedulesTemplate.publishTimetable")
            }}
          </el-button>
          <el-button
            v-if="isDraft"
            type="danger"
            plain
            :disabled="scheduleJobLoading"
            @click="deletePlan"
            >{{ t("workflowBatch.deleteDraft") }}</el-button
          >
        </div>
      </header>

      <div
        v-if="autoJob"
        class="auto-schedule-progress"
        :class="`is-${String(autoJob.status).toLowerCase()}`"
      >
        <div>
          <b>{{ autoStatusText }}</b>
          <span v-if="autoJob.status === 'Running'">
            {{
              t("schedulesTemplate.theBackgroundJobContinuesIfYouLeaveThisPage")
            }}
          </span>
          <span
            v-else-if="
              autoJob.status === 'Succeeded' && autoJob.messages.length
            "
          >
            {{
              t("schedulesDynamic.manual", { count: autoJob.messages.length })
            }}
          </span>
        </div>
        <el-progress
          :percentage="autoProgress"
          :status="autoProgressStatus"
          :indeterminate="autoJob.status === 'Queued'"
          :duration="2"
        />
        <div
          v-if="autoJob.status === 'Succeeded' && autoJob.messages.length"
          class="auto-schedule-issues"
        >
          <div class="auto-schedule-issues-head">
            <b>{{
              t("schedulesTemplate.unscheduledTasksAndRecommendations")
            }}</b>
            <el-button
              size="small"
              type="warning"
              plain
              @click="openManualHandling"
            >
              {{ t("schedulesTemplate.checkSchedulingConstraints") }}
            </el-button>
          </div>
          <ol>
            <li v-for="message in autoJob.messages" :key="message">
              {{ message }}
            </li>
          </ol>
        </div>
      </div>

      <div
        v-if="publishJob"
        class="auto-schedule-progress"
        :class="`is-${String(publishJob.status).toLowerCase()}`"
      >
        <div>
          <b>{{ publishStatusText }}</b>
          <span v-if="publishLoading">{{
            t("schedulesTemplate.theBackgroundJobContinuesIfYouLeaveThisPage")
          }}</span>
          <span v-else-if="publishJob.status === 'Failed'">
            {{
              t(
                "schedulesTemplate.theDraftWasNotPublishedAddressTheReasonsAboveAndTryAgain",
              )
            }}
          </span>
        </div>
        <el-progress
          :percentage="publishProgress"
          :status="publishProgressStatus"
          :indeterminate="publishJob.status === 'Queued'"
          :duration="2"
        />
      </div>

      <div class="schedule-search">
        <el-input
          v-model="keyword"
          :prefix-icon="Search"
          clearable
          :placeholder="
            t(
              'schedulesTemplate.filterByCourseInstructorAdministrativeClassOrClassroom',
            )
          "
        />
        <el-button :icon="Refresh" @click="keyword = ''">{{
          t("schedulesTemplate.clearFilters")
        }}</el-button>
        <span>{{
          t("schedulesTemplate.oddEvenWeeksAndWeekRangesAppearOnCourseCards")
        }}</span>
      </div>

      <div class="timetable-scroll">
        <div class="timetable-grid">
          <div class="timetable-corner">{{ t("attendanceBatch.period") }}</div>
          <div v-for="day in weekdays" :key="day.value" class="timetable-day">
            {{ day.label }}
          </div>
          <template v-for="period in periods" :key="period">
            <div class="timetable-period">
              <b>{{ period }}</b>
              <span>{{ timeLabel(period) }}</span>
            </div>
            <div
              v-for="day in weekdays"
              :key="`${day.value}-${period}`"
              class="timetable-cell"
              :class="{ editable: isDraft }"
              @dblclick="isDraft && entryEditor?.open(undefined, day.value, period)"
            >
              <article
                v-for="entry in entriesAt(day.value, period)"
                :key="entry.id"
                class="schedule-card"
                :class="{
                  readonly: !isDraft,
                  experiment: entry.kind === 'Experiment',
                }"
                @click="isDraft && entryEditor?.open(entry)"
              >
                <span>
                  {{
                    entry.kind === "Experiment"
                      ? t("attendanceBatch.labClass")
                      : t("schedulesTemplate.lecture")
                  }}
                  · {{ entry.courseCode }} ·
                  {{ patternLabels[entry.weekPattern] }}
                </span>
                <b>{{ entry.courseName }}</b>
                <small
                  >{{ entry.teacherNames.join("、") }} ·
                  {{
                    entry.classroomName ||
                    t("schedulesTemplate.noClassroomRequired")
                  }}</small
                >
                <i>{{
                  t("schedulesDynamic.weekPeriods", {
                    start: entry.startWeek,
                    end: entry.endWeek,
                    count: entry.periodCount,
                  })
                }}</i>
                <button
                  v-if="isDraft"
                  type="button"
                  @click.stop="deleteEntry(entry)"
                >
                  ×
                </button>
              </article>
              <span
                v-if="isDraft && entriesAt(day.value, period).length === 0"
                class="cell-add"
                >{{ t("schedulesTemplate.doubleClickToAdd") }}</span
              >
            </div>
          </template>
        </div>
      </div>
    </section>
    <el-empty
      v-else
      :description="t('schedulesTemplate.selectOrCreateATimetableVersion')"
    />

    <SchedulePlanDialogs
      ref="planEditor"
      :terms="terms"
      :term-id="termId"
      :plan-count="plans.length"
      :refresh-plans="refreshPlans"
    />

    <ScheduleEntryDialog
      v-if="selected"
      :key="selected.id"
      ref="entryEditor"
      :plan-id="selected.id"
      :tasks="tasks"
      :constraints="constraints"
      :classrooms="classrooms"
      :weekdays="weekdays"
      :periods="periods"
      :pattern-labels="patternLabels"
      :time-label="timeLabel"
      @saved="selected?.id === $event && loadDetail($event)"
    />

    <ScheduleSettingsDrawer :state="scheduleSettingsDrawer" />

    <ConstraintDialogs
      ref="constraintEditor"
      :term-id="termId"
      :classrooms="classrooms"
      :campuses="campuses"
      :buildings="buildings"
      :weekdays="weekdays"
      :periods="periods"
      :time-label="timeLabel"
      :filtered-constraints="filteredConstraints"
      :load-scheduling-settings="loadSchedulingSettings"
    />
  </div>
</template>
