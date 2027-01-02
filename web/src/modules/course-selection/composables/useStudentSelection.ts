import { computed, ref, toRefs, type Ref } from "vue"
import { useI18n } from "vue-i18n"
import type { PreviewEntry, PreviewGroup, StudentOffering, StudentSchedule } from "../types/student"
import { schedulesOverlap } from "../scheduleConflict"
import http, { apiErrorMessage } from "../../../api/http"

export type StudentSelectionProps = {
  selectedRound: { status: string; isAvailableNow: boolean; maxCourseCount?: number; maxCredits: number };
  offerings: StudentOffering[];
  enrollments: { id: string; courseSelectionOfferingId: string; status: string }[];
  selectedCredits: number;
  selectedCount: number;
  detailLoading: boolean;
  refreshRound: () => Promise<void>;
}

export function useStudentSelection(props: Readonly<StudentSelectionProps>, previewOfferingId: Ref<string>) {
  const { t } = useI18n();
  const { selectedRound, offerings, enrollments, selectedCredits, selectedCount } = toRefs(props);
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

  const swapSourceId = ref("");
  const swapTargetId = ref("");
  const swapping = ref(false);
  const swapSource = computed(() => selectedOfferings.value.find(item => item.id === swapSourceId.value));
  const swapTargets = computed(() => offerings.value.filter(item =>
    item.enrollmentStatus !== "Enrolled" && !item.waitlistedCount && !isOfferingFull(item) &&
    (item.isFlexible || item.schedules?.length)));
  const swapTarget = computed(() => swapTargets.value.find(item => item.id === swapTargetId.value));

  function startSwap(source: StudentOffering) {
    swapTargetId.value = "";
    swapSourceId.value = source.id;
  }

  async function confirmSwap() {
    const original = enrollments.value.find(item =>
      item.courseSelectionOfferingId === swapSource.value?.id && item.status === "Enrolled");
    if (swapping.value || !original || !swapTarget.value) return;
    swapping.value = true;
    try {
      await http.post(`/course-selections/student/enrollments/${original.id}/swap`, {
        offeringId: swapTarget.value.id,
      });
      swapSourceId.value = "";
      previewOfferingId.value = "";
      ElMessage.success(t("selectionTemplate.swapDone"));
      await props.refreshRound();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      swapping.value = false;
    }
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

  return {
    t, selectedRound, offerings, selectedCount, offeringKeyword, offeringStatus, patternLabels,
    weekdayLabels, previewOffering, offeringEligibilityReason, isOfferingFull, offeringBlockReason,
    filteredOfferings, timetablePeriodCount, timetablePeriods, timetableCells, timetableGroups,
    flexibleTimetableOfferings, previewConflictNames, formatSchedule, enroll, joinWaitlist,
    togglePreview, withdraw, cancelWaitlist,
    swapSourceId, swapTargetId, swapSource, swapTargets, swapTarget, swapping, startSwap, confirmSwap,
  }
}
