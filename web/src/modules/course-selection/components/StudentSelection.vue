<script setup lang="ts">
import { computed, ref, toRefs } from "vue";
import { Calendar, CircleCheck, Search, Tickets } from "@element-plus/icons-vue";
import { useI18n } from "vue-i18n";
import type { PreviewEntry, PreviewGroup, StudentOffering, StudentSchedule } from "../types/student";
import { schedulesOverlap } from "../scheduleConflict";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();
const props = defineProps<{
  selectedRound: { status: string; isAvailableNow: boolean; maxCourseCount?: number; maxCredits: number };
  offerings: StudentOffering[];
  enrollments: { id: string; courseSelectionOfferingId: string; status: string }[];
  selectedCredits: number;
  selectedCount: number;
  detailLoading: boolean;
  refreshRound: () => Promise<void>;
}>();
const { selectedRound, offerings, enrollments, selectedCredits, selectedCount } = toRefs(props);
const previewOfferingId = defineModel<string>({ required: true });
const offeringKeyword = ref("");
const offeringStatus = ref("All");
const patternLabels = computed<Record<string, string>>(() => ({
  All: t("courseSelectionScript.everyWeek"),
  Odd: t("courseSelectionScript.oddWeeks"),
  Even: t("courseSelectionScript.evenWeeks"),
}));
const weekdayLabels = computed(() => [
  "",
  t("courseSelectionScript.mon"),
  t("courseSelectionScript.tue"),
  t("courseSelectionScript.wed"),
  t("courseSelectionScript.thu"),
  t("courseSelectionScript.fri"),
  t("courseSelectionScript.sat"),
  t("courseSelectionScript.sun"),
]);
const selectedOfferings = computed(() =>
  offerings.value.filter((item) => item.enrollmentStatus === "Enrolled"),
);
const previewOffering = computed(
  () =>
    offerings.value.find((item) => item.id === previewOfferingId.value) ?? null,
);
function conflictingSelectedCourses(offering: StudentOffering) {
  if (offering.enrollmentStatus === "Enrolled" || offering.isFlexible)
    return [];
  return selectedOfferings.value
    .filter(
      (selected) =>
        selected.id !== offering.id &&
        (selected.schedules ?? []).some((existing) =>
          (offering.schedules ?? []).some((candidate) =>
            schedulesOverlap(candidate, existing),
          ),
        ),
    )
    .map((item) => item.courseName);
}

function offeringEligibilityReason(offering: StudentOffering) {
  if (["Enrolled", "Waitlisted"].includes(offering.enrollmentStatus)) return "";
  if (!selectedRound.value?.isAvailableNow)
    return t("courseSelectionScript.enrollmentIsNotCurrentlyOpen");
  if (!offering.isFlexible && !(offering.schedules ?? []).length)
    return t("courseSelectionScript.theOfficialTimetableHasNotBeenPublished");
  if (
    !offering.isRetake &&
    selectedOfferings.value.some(
      (item) =>
        item.id !== offering.id && item.courseCode === offering.courseCode,
    )
  )
    return t("courseSelectionScript.youAlreadySelectedThisCourseThisTerm");
  if (
    selectedRound.value.maxCourseCount &&
    selectedCount.value >= Number(selectedRound.value.maxCourseCount)
  ) {
    return t("courseSelectionScript.maxCourses", {
      count: selectedRound.value.maxCourseCount,
    });
  }
  if (
    selectedCredits.value + Number(offering.credits) >
    Number(selectedRound.value.maxCredits)
  ) {
    return t("courseSelectionScript.maxCredits", {
      count: selectedRound.value.maxCredits,
    });
  }
  const conflicts = conflictingSelectedCourses(offering);
  if (conflicts.length) {
    if (!offering.isRetake)
      return t("courseSelectionScript.conflict", {
        courses: conflicts.join(", "),
      });
    // Retake: calculate overlap (client-side rough estimate)
    if (!calcRetakeOverlapOk(offering))
      return t(
        "courseSelectionScript.retakeTimeConflictsExceed50EnrollmentIsUnavailable",
      );
    return ""; // retake with acceptable overlap
  }
  return "";
}

function effectiveCapacity(offering: StudentOffering) {
  return offering.isRetake
    ? Math.ceil(offering.capacity * 1.15)
    : offering.capacity;
}

function isOfferingFull(offering: StudentOffering) {
  return offering.enrolledCount >= effectiveCapacity(offering);
}

function offeringBlockReason(offering: StudentOffering) {
  const eligibilityReason = offeringEligibilityReason(offering);
  if (eligibilityReason) return eligibilityReason;
  if (isOfferingFull(offering))
    return t("courseSelectionScript.thisClassIsFullYouCanJoinTheWaitlist");
  return "";
}

function calcRetakeOverlapOk(offering: StudentOffering): boolean {
  let totalPeriods = 0,
    overlapPeriods = 0;
  for (const candidate of offering.schedules ?? []) {
    totalPeriods += candidate.periodCount;
    for (const selected of selectedOfferings.value) {
      for (const existing of selected.schedules ?? []) {
        if (candidate.dayOfWeek !== existing.dayOfWeek) continue;
        const overlapStart = Math.max(
          candidate.startPeriod,
          existing.startPeriod,
        );
        const overlapEnd = Math.min(
          candidate.startPeriod + candidate.periodCount,
          existing.startPeriod + existing.periodCount,
        );
        if (overlapEnd > overlapStart)
          overlapPeriods += overlapEnd - overlapStart;
      }
    }
  }
  return totalPeriods === 0 || (overlapPeriods / totalPeriods) * 100 <= 50;
}

const filteredOfferings = computed(() => {
  const keyword = offeringKeyword.value.trim().toLocaleLowerCase();
  return offerings.value.filter((offering) => {
    const matchesKeyword =
      !keyword ||
      [
        offering.courseCode,
        offering.courseName,
        offering.taskNumber,
        ...(offering.teacherNames ?? []),
      ].some((value) =>
        String(value ?? "")
          .toLocaleLowerCase()
          .includes(keyword),
      );
    if (!matchesKeyword) return false;
    if (offeringStatus.value === "Selected") {
      return offering.enrollmentStatus === "Enrolled";
    }
    if (offeringStatus.value === "Waitlisted") {
      return offering.enrollmentStatus === "Waitlisted";
    }
    if (offeringStatus.value === "Retake") {
      return (
        offering.isRetake &&
        !["Enrolled", "Waitlisted"].includes(offering.enrollmentStatus)
      );
    }
    const blocked = Boolean(offeringEligibilityReason(offering));
    if (offeringStatus.value === "Selectable") {
      return (
        !["Enrolled", "Waitlisted"].includes(offering.enrollmentStatus) &&
        !blocked
      );
    }
    if (offeringStatus.value === "Blocked") {
      return (
        !["Enrolled", "Waitlisted"].includes(offering.enrollmentStatus) &&
        blocked
      );
    }
    return true;
  });
});

const timetableOfferings = computed(() => {
  const result = [...selectedOfferings.value];
  if (
    previewOffering.value &&
    previewOffering.value.enrollmentStatus !== "Enrolled"
  ) {
    result.push(previewOffering.value);
  }
  return result;
});

const timetablePeriodCount = computed(() =>
  Math.max(
    12,
    ...timetableOfferings.value.flatMap((offering) =>
      offering.schedules.map(
        (schedule: StudentSchedule) => schedule.startPeriod + schedule.periodCount - 1,
      ),
    ),
  ),
);
const timetablePeriods = computed(() =>
  Array.from({ length: timetablePeriodCount.value }, (_, index) => index + 1),
);
const timetableCells = computed(() =>
  timetablePeriods.value.flatMap((period) =>
    Array.from({ length: 7 }, (_, index) => ({
      key: `${index + 1}-${period}`,
      dayOfWeek: index + 1,
      period,
    })),
  ),
);
const timetableGroups = computed(() => {
  const entriesByDay = new Map<number, PreviewEntry[]>();
  timetableOfferings.value.forEach((offering, offeringIndex) => {
    offering.schedules.forEach((schedule: StudentSchedule) => {
      const dayEntries = entriesByDay.get(schedule.dayOfWeek) ?? [];
      dayEntries.push({
        ...schedule,
        courseName: offering.courseName,
        taskNumber: offering.taskNumber,
        isPreview: offering.id === previewOfferingId.value,
        hasConflict:
          offering.id === previewOfferingId.value &&
          conflictingSelectedCourses(offering).length > 0,
        tone: offeringIndex % 5,
      });
      entriesByDay.set(schedule.dayOfWeek, dayEntries);
    });
  });
  const groups: PreviewGroup[] = [];
  entriesByDay.forEach((entries, dayOfWeek) => {
    entries
      .sort(
        (first, second) =>
          first.startPeriod - second.startPeriod ||
          first.periodCount - second.periodCount,
      )
      .forEach((entry) => {
        const endPeriod = entry.startPeriod + entry.periodCount;
        const current = groups.at(-1);
        if (
          current &&
          current.dayOfWeek === dayOfWeek &&
          entry.startPeriod < current.endPeriod
        ) {
          current.endPeriod = Math.max(current.endPeriod, endPeriod);
          current.periodCount = current.endPeriod - current.startPeriod;
          current.entries.push(entry);
          return;
        }
        groups.push({
          key: `${dayOfWeek}-${entry.startPeriod}-${groups.length}`,
          dayOfWeek,
          startPeriod: entry.startPeriod,
          endPeriod,
          periodCount: entry.periodCount,
          entries: [entry],
        });
      });
  });
  return groups;
});
const flexibleTimetableOfferings = computed(() =>
  timetableOfferings.value.filter((offering) => offering.isFlexible),
);
const previewConflictNames = computed(() =>
  previewOffering.value
    ? conflictingSelectedCourses(previewOffering.value)
    : [],
);

function formatSchedule(schedule: StudentSchedule) {
  const periods =
    schedule.periodCount === 1
      ? t("courseSelectionScript.onePeriod", { start: schedule.startPeriod })
      : t("courseSelectionScript.periods", {
          start: schedule.startPeriod,
          end: schedule.startPeriod + schedule.periodCount - 1,
        });
  return t("courseSelectionScript.schedule", {
    day: weekdayLabels.value[schedule.dayOfWeek],
    periods,
    start: schedule.startWeek,
    end: schedule.endWeek,
    pattern:
      schedule.weekPattern === "All"
        ? ""
        : ` · ${patternLabels.value[schedule.weekPattern]}`,
    room: schedule.classroomName,
  });
}

async function enroll(offering: StudentOffering) {
  try {
    await http.post("/course-selections/student/enrollments", {
      offeringId: offering.id,
    });
    ElMessage.success(
      t("courseSelectionScript.selected", { course: offering.courseName }),
    );
    await props.refreshRound();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function joinWaitlist(offering: StudentOffering) {
  try {
    const { data } = await http.post("/course-selections/student/waitlist", {
      offeringId: offering.id,
    });
    ElMessage.success(
      t("courseSelectionScript.waitlisted", {
        course: offering.courseName,
        position: data.position,
      }),
    );
    await props.refreshRound();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function togglePreview(offering: StudentOffering) {
  previewOfferingId.value =
    previewOfferingId.value === offering.id ? "" : offering.id;
}

async function withdraw(offering: StudentOffering) {
  const enrollment = enrollments.value.find(
    (item) =>
      item.courseSelectionOfferingId === offering.id &&
      item.status === "Enrolled",
  );
  if (!enrollment) return;
  try {
    await ElMessageBox.confirm(
      t("courseSelectionScript.withdraw", { course: offering.courseName }),
      t("courseSelectionScript.confirmWithdrawal"),
      {
        type: "warning",
        confirmButtonText: t("courseSelectionScript.confirmWithdrawal2"),
        cancelButtonText: t("courseSelectionScript.keepEnrollment"),
      },
    );
    await http.delete(
      `/course-selections/student/enrollments/${enrollment.id}`,
    );
    ElMessage.success(t("enrollmentManagement.statuses.Withdrawn"));
    await props.refreshRound();
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function cancelWaitlist(offering: StudentOffering) {
  const enrollment = enrollments.value.find(
    (item) =>
      item.courseSelectionOfferingId === offering.id &&
      item.status === "Waitlisted",
  );
  if (!enrollment) return;
  try {
    await ElMessageBox.confirm(
      t("courseSelectionScript.cancelWaitlist", {
        course: offering.courseName,
      }),
      t("courseSelectionScript.cancelWaitlist2"),
      {
        type: "warning",
        confirmButtonText: t("courseSelectionScript.confirmCancellation"),
        cancelButtonText: t("courseSelectionScript.stayOnWaitlist"),
      },
    );
    await http.delete(
      `/course-selections/student/enrollments/${enrollment.id}`,
    );
    ElMessage.success(t("courseSelectionScript.waitlistCancelled"));
    await props.refreshRound();
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}
</script>

<template>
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
          :disabled="Boolean(offeringEligibilityReason(offering))"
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
