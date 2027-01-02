<script setup lang="ts">
import PlanTrialPanel from "./PlanTrialPanel.vue"
import { Calendar, CircleCheck, Search, Tickets } from "@element-plus/icons-vue"
import { useStudentSelection, type StudentSelectionProps } from '../composables/useStudentSelection'

const props = defineProps<StudentSelectionProps>()
const previewOfferingId = defineModel<string>({ required: true });
const {
  plan, enrolling, t, selectedRound, offerings, selectedCount, offeringKeyword, offeringStatus, patternLabels,
  weekdayLabels, previewOffering, offeringEligibilityReason, isOfferingFull, offeringBlockReason,
  filteredOfferings, timetablePeriodCount, timetablePeriods, timetableCells, timetableGroups,
  flexibleTimetableOfferings, previewConflictNames, formatSchedule, enroll, joinWaitlist,
  togglePreview, withdraw, cancelWaitlist,
  swapSourceId, swapTargetId, swapSource, swapTargets, swapTarget, swapping, startSwap, confirmSwap,
} = useStudentSelection(props, previewOfferingId)
</script>

<template>
  <el-dialog
    :model-value="Boolean(swapSource)"
    :title="t('selectionTemplate.swap')"
    width="min(92vw, 520px)"
    :before-close="() => { if (!swapping) swapSourceId = '' }"
  >
    <el-select
      v-model="swapTargetId"
      filterable
      :disabled="swapping"
      :placeholder="t('selectionTemplate.swapChoose')"
      :aria-label="t('selectionTemplate.swapChoose')"
      :no-data-text="t('selectionTemplate.swapEmpty')"
    >
      <el-option
        v-for="item in swapTargets"
        :key="item.id"
        :value="item.id"
        :label="[item.courseName, item.taskNumber, ...item.teacherNames].join(' · ')"
      />
    </el-select>
    <template v-for="(item, index) in [swapSource, swapTarget]" :key="index">
      <div v-if="item" class="swap-summary">
        <strong>{{ index ? t("selectionTemplate.swapIn") : t("selectionTemplate.swapOut") }} · {{ item.courseName }} ({{ item.taskNumber }})</strong>
        <div>{{ t("selectionTemplate.teachersCreditsCredits", { teachers: item.teacherNames.join(", "), credits: item.credits }) }}</div>
        <div v-if="item.isFlexible">{{ t("selectionTemplate.flexibleCourseNoFixedTimeOrRoom") }}</div>
        <div v-for="(schedule, i) in item.schedules" :key="i">{{ formatSchedule(schedule) }}</div>
      </div>
    </template>
    <el-alert type="warning" :closable="false" :title="t('selectionTemplate.swapHint')" />
    <template #footer>
      <el-button :disabled="swapping" @click="swapSourceId = ''">{{ t("businessLabels.cancel") }}</el-button>
      <el-button type="primary" :loading="swapping" :disabled="!swapTarget" @click="confirmSwap">
        {{ t("selectionTemplate.swapConfirm") }}
      </el-button>
    </template>
  </el-dialog>
  <PlanTrialPanel :plan="plan" :detail-loading="detailLoading" :format-schedule="formatSchedule"
    :offering-block-reason="offeringBlockReason" @toggle="plan.active = !plan.active"
    @filter="plan.onlyPlan = !plan.onlyPlan" @retry="plan.retry++"
    @choose="(id, value) => plan.choices[id] = value" />
  <section
    class="data-card selection-timetable-card"
    v-loading="detailLoading"
  >
    <div class="selection-timetable-head">
      <div>
        <span>{{ t('displayLabels.weeklyArrangement') }}</span>
        <h3>{{ t("selectionTemplate.selectedTimetable") }}</h3>
        <p>
          {{
            selectedCount
              ? t("selectionTemplate.countCoursesScheduled", {
                  count: selectedCount,
                })
              : t(
                  "selectionTemplate.selectCoursesToBuildAWeeklyTimetableHere",
                )
          }}
          <template v-if="previewOffering">
            {{
              t("selectionTemplate.previewingName", {
                name: previewOffering.courseName,
              })
            }}
          </template>
        </p>
      </div>
      <el-button
        v-if="previewOffering"
        plain
        @click="previewOfferingId = ''"
        >{{ t("selectionTemplate.endPreview") }}</el-button
      >
    </div>
    <el-alert
      v-if="previewConflictNames.length"
      class="selection-preview-alert"
      type="error"
      :closable="false"
      :title="
        t(
          'selectionTemplate.thePreviewConflictsWithNamesTheyCannotBeSelectedTogether',
          {
            names: previewConflictNames.join(
              t('academicPlanning.separator'),
            ),
          },
        )
      "
    />
    <div class="selection-timetable-scroll">
      <div
        class="selection-timetable-grid"
        :style="{
          gridTemplateRows: `42px repeat(${timetablePeriodCount}, 64px)`,
        }"
      >
        <div class="timetable-corner">
          <el-icon><Calendar /></el-icon>
          {{ t("attendanceBatch.period") }}
        </div>
        <div
          v-for="day in 7"
          :key="`day-${day}`"
          class="timetable-day"
          :style="{ gridColumn: day + 1, gridRow: 1 }"
        >
          {{ weekdayLabels[day] }}
        </div>
        <div
          v-for="period in timetablePeriods"
          :key="`period-${period}`"
          class="timetable-period"
          :style="{ gridColumn: 1, gridRow: period + 1 }"
        >
          <b>{{ period }}</b>
          <span>{{
            t("selectionTemplate.periodPeriod", { period })
          }}</span>
        </div>
        <div
          v-for="cell in timetableCells"
          :key="cell.key"
          class="timetable-cell"
          :style="{
            gridColumn: cell.dayOfWeek + 1,
            gridRow: cell.period + 1,
          }"
        />
        <div
          v-for="group in timetableGroups"
          :key="group.key"
          :class="[
            'timetable-course',
            { multiple: group.entries.length > 1 },
          ]"
          :style="{
            gridColumn: group.dayOfWeek + 1,
            gridRow: `${group.startPeriod + 1} / span ${group.periodCount}`,
          }"
        >
          <article
            v-for="entry in group.entries"
            :key="`${entry.taskNumber}-${entry.startWeek}-${entry.weekPattern}`"
            :class="[
              `tone-${entry.tone}`,
              { preview: entry.isPreview, conflict: entry.hasConflict },
            ]"
          >
            <b>{{ entry.courseName }}</b>
            <span>
              {{
                t("selectionTemplate.weeksStartEnd", {
                  start: entry.startWeek,
                  end: entry.endWeek,
                })
              }}
              {{
                entry.weekPattern === "All"
                  ? ""
                  : patternLabels[entry.weekPattern]
              }}
            </span>
            <small>{{ entry.classroomName }}</small>
          </article>
        </div>
      </div>
    </div>
    <div
      v-if="flexibleTimetableOfferings.length"
      class="flexible-course-row"
    >
      <b>{{ t("workflowBatch.flexibleCourse") }}</b>
      <span
        v-for="offering in flexibleTimetableOfferings"
        :key="offering.id"
        :class="{ preview: offering.id === previewOfferingId }"
      >
        {{
          t("selectionTemplate.courseNoFixedPeriodOrClassroom", {
            course: offering.courseName,
          })
        }}
      </span>
    </div>
  </section>

  <section class="data-card selection-catalog">
    <div class="selection-catalog-head">
      <div>
        <span>{{ t('displayLabels.availableClasses') }}</span>
        <h3>{{ t("selectionTemplate.availableTeachingClasses") }}</h3>
        <p>
          {{
            t(
              "selectionTemplate.previewSchedulesBeforeSelectingUseRetakeEligibleToFindCoursesPreviouslyFailedAndNotYetPassedTheServerChecksAgainOnSubmission",
            )
          }}
        </p>
      </div>
      <b>{{ filteredOfferings.length }} / {{ offerings.length }}</b>
    </div>
    <div class="selection-catalog-filter">
      <el-input
        v-model="offeringKeyword"
        :prefix-icon="Search"
        clearable
        :placeholder="
          t(
            'batchBusiness.searchCourseCodeCourseNameTeachingClassOrInstructor',
          )
        "
      />
      <el-segmented
        v-model="offeringStatus"
        :options="[
          { label: t('selectionTemplate.all'), value: 'All' },
          {
            label: t('selectionTemplate.available'),
            value: 'Selectable',
          },
          {
            label: t('selectionTemplate.retakeEligible'),
            value: 'Retake',
          },
          { label: t('selectionTemplate.waitlist'), value: 'Waitlisted' },
          { label: t('selectionTemplate.selected'), value: 'Selected' },
          { label: t('selectionTemplate.restricted'), value: 'Blocked' },
        ]"
      />
    </div>
  </section>

  <section class="offering-grid" v-loading="detailLoading">
    <article
      v-for="offering in filteredOfferings"
      :key="offering.id"
      :class="[
        'offering-ticket',
        {
          selected: offering.enrollmentStatus === 'Enrolled',
          waitlisted: offering.enrollmentStatus === 'Waitlisted',
          previewing: offering.id === previewOfferingId,
          blocked:
            !['Enrolled', 'Waitlisted'].includes(
              offering.enrollmentStatus,
            ) && offeringEligibilityReason(offering),
        },
      ]"
    >
      <header>
        <div>
          <span
            >{{ offering.courseCode }} · {{ offering.taskNumber }}</span
          >
          <h3>{{ offering.courseName }}</h3>
          <p>
            {{
              t("selectionTemplate.teachersCreditsCredits", {
                teachers:
                  offering.teacherNames.join(
                    t("academicPlanning.separator"),
                  ) || t("selectionTemplate.instructorToBeAssigned"),
                credits: offering.credits,
              })
            }}
            <el-tag
              v-if="
                offering.isRetake &&
                offering.enrollmentStatus !== 'Enrolled'
              "
              size="small"
              type="warning"
              effect="plain"
              style="margin-left: 6px"
              >{{ t("selectionTemplate.retakeEligible") }}</el-tag
            >
          </p>
        </div>
        <i
          v-if="offering.enrollmentStatus === 'Enrolled'"
          class="selected-mark"
        >
          <el-icon><CircleCheck /></el-icon>
          {{ t("selectionTemplate.selected") }}
        </i>
        <el-tag
          v-else-if="offering.enrollmentStatus === 'Waitlisted'"
          type="warning"
          effect="dark"
          >{{
            t("selectionTemplate.waitlistPositionPosition", {
              position: offering.waitlistPosition,
            })
          }}</el-tag
        >
      </header>
      <div class="ticket-schedules">
        <div
          v-for="schedule in offering.schedules ?? []"
          :key="formatSchedule(schedule)"
        >
          <el-icon><Tickets /></el-icon>
          <span>{{ formatSchedule(schedule) }}</span>
        </div>
        <span v-if="offering.isFlexible" class="schedule-missing">
          {{ t("selectionTemplate.flexibleCourseNoFixedTimeOrRoom") }}
        </span>
        <span
          v-else-if="!(offering.schedules ?? []).length"
          class="schedule-missing"
          >{{ t("selectionTemplate.timetableNotYetPublished") }}</span
        >
      </div>
      <div
        v-if="
          !['Enrolled', 'Waitlisted'].includes(
            offering.enrollmentStatus,
          ) && offeringBlockReason(offering)
        "
        class="selection-block-reason"
      >
        {{ offeringBlockReason(offering) }}
      </div>
      <footer>
        <div class="seat-meter">
          <template
            v-if="
              offering.isRetake &&
              offering.enrollmentStatus !== 'Enrolled'
            "
          >
            <span>{{
              t(
                "selectionTemplate.remainingCapacitySeatsLeftRetakeExpansion",
                {
                  remaining: Math.max(
                    0,
                    Math.ceil(offering.capacity * 1.15) -
                      offering.enrolledCount,
                  ),
                  capacity: Math.ceil(offering.capacity * 1.15),
                },
              )
            }}</span>
            <div>
              <i
                :style="{
                  width: `${Math.min(100, (offering.enrolledCount / Math.ceil(offering.capacity * 1.15)) * 100)}%`,
                }"
              />
            </div>
          </template>
          <template v-else>
            <span>{{
              t("selectionTemplate.remainingCapacitySeatsLeft", {
                remaining: Math.max(
                  0,
                  offering.capacity - offering.enrolledCount,
                ),
                capacity: offering.capacity,
              })
            }}</span>
            <div>
              <i
                :style="{
                  width: `${Math.min(100, (offering.enrolledCount / offering.capacity) * 100)}%`,
                }"
              />
            </div>
          </template>
          <small v-if="offering.waitlistedCount">
            {{
              t("selectionTemplate.countCurrentlyWaitlisted", {
                count: offering.waitlistedCount,
              })
            }}
          </small>
        </div>
        <el-button
          v-if="(offering.schedules ?? []).length || offering.isFlexible"
          text
          :type="
            offering.id === previewOfferingId ? 'warning' : 'primary'
          "
          @click="togglePreview(offering)"
          >{{
            offering.id === previewOfferingId
              ? t("selectionTemplate.cancelPreview")
              : t("selectionTemplate.previewTimetable")
          }}</el-button
        >
        <el-button
          v-if="offering.enrollmentStatus === 'Enrolled' && selectedRound.isAvailableNow"
          type="primary"
          plain
          @click="startSwap(offering)"
        >{{ t("selectionTemplate.swap") }}</el-button>
        <el-button
          v-if="offering.enrollmentStatus === 'Enrolled'"
          type="danger"
          plain
          :disabled="selectedRound.status !== 'Open'"
          @click="withdraw(offering)"
          >{{ t("enrollmentManagement.withdraw") }}</el-button
        >
        <el-button
          v-else-if="offering.enrollmentStatus === 'Waitlisted'"
          type="warning"
          plain
          :disabled="selectedRound.status !== 'Open'"
          @click="cancelWaitlist(offering)"
          >{{ t("selectionTemplate.cancelWaitlist") }}</el-button
        >
        <el-button
          v-else-if="
            isOfferingFull(offering) &&
            !offeringEligibilityReason(offering)
          "
          type="warning"
          @click="joinWaitlist(offering)"
          >{{
            offering.isRetake
              ? t("selectionTemplate.joinRetakeWaitlist")
              : t("selectionTemplate.joinWaitlist")
          }}</el-button
        >
        <el-button
          v-else
          type="primary"
          :loading="enrolling === offering.id"
          :disabled="!!enrolling || Boolean(offeringEligibilityReason(offering))"
          @click="enroll(offering)"
          >{{
            offering.enrollmentStatus === "Withdrawn"
              ? t("selectionTemplate.selectAgain")
              : offering.isRetake
                ? t("selectionTemplate.selectForRetake")
                : t("selectionTemplate.selectCourse")
          }}</el-button
        >
      </footer>
    </article>
    <el-empty
      v-if="!filteredOfferings.length"
      :description="
        offerings.length
          ? t('selectionTemplate.noTeachingClassesMatchTheFilters')
          : t(
              'selectionTemplate.noCoursesInThisRoundAreAvailableToYourClass',
            )
      "
    />
  </section>
</template>
<style scoped>
.offering-ticket.waitlisted {
  border-color: #e6a23c;
  box-shadow: 0 10px 28px rgb(230 162 60 / 10%);
}
.seat-meter > small {
  display: block;
  margin-top: 5px;
  color: #b7791f;
}
</style>

<style scoped>
.swap-summary {
  margin-block: 16px;
  line-height: 1.6;
  overflow-wrap: anywhere;
}
</style>
