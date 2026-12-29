import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";
import { computed, ref, watch, type Ref } from "vue";

export function useTimetableCalendar(timetable: Ref<any>) {
  const { t } = useI18n();
  const viewMode = ref<"overview" | "week" | "day">("week");
  const selectedWeek = ref(1);
  const selectedDay = ref(1);
  const loadedTermId = ref("");
  const weekdays = computed(() => [
    "",
    t("timetableScript.mon"),
    t("timetableScript.tue"),
    t("timetableScript.wed"),
    t("timetableScript.thu"),
    t("timetableScript.fri"),
    t("timetableScript.sat"),
    t("timetableScript.sun"),
  ]);
  const patternLabels = computed<Record<string, string>>(() => ({
    All: t("timetableScript.everyWeek"),
    Odd: t("timetableScript.oddWeeks"),
    Even: t("timetableScript.evenWeeks"),
  }));
  const planStatusLabels = computed<Record<string, string>>(() => ({
    Draft: t("timetableScript.draft"),
    Published: t("timetableScript.published"),
    Archived: t("timetableScript.archived"),
  }));
  const experimentModeLabels = computed<Record<string, string>>(() => ({
    Centralized: t("timetableScript.scheduled"),
    SelfScheduled: t("timetableScript.selfBooked"),
  }));

  const slotMap = computed<Map<number, any>>(
    () =>
      new Map<number, any>(
        (timetable.value?.slots ?? []).map((item: any) => [
          item.periodNumber,
          item,
        ]),
      ),
  );
  const termMonday = computed(() => {
    const start = parseDate(timetable.value?.term?.startDate);
    if (!start) return null;
    const offset = start.getDay() === 0 ? 6 : start.getDay() - 1;
    return addDays(start, -offset);
  });
  const examEntries = computed(() => {
    if (!termMonday.value) return [];
    return (timetable.value?.examEntries ?? []).flatMap((entry: any) => {
      const examDate = parseDate(entry.examDate);
      if (!examDate) return [];
      const week =
        Math.floor(
          (examDate.getTime() - termMonday.value!.getTime()) / (7 * 86400000),
        ) + 1;
      if (week < 1) return [];
      return [
        {
          ...entry,
          startWeek: week,
          endWeek: week,
          weekPattern: "All",
        },
      ];
    });
  });
  const experimentEntries = computed(() => {
    if (!termMonday.value) return [];
    return (timetable.value?.experimentEntries ?? []).flatMap((entry: any) => {
      const experimentDate = parseDate(entry.experimentDate);
      if (!experimentDate) return [];
      const week =
        Math.floor(
          (experimentDate.getTime() - termMonday.value!.getTime()) /
            (7 * 86400000),
        ) + 1;
      if (week < 1) return [];
      return [
        {
          ...entry,
          startWeek: week,
          endWeek: week,
          weekPattern: "All",
        },
      ];
    });
  });
  const timedEntries = computed(() => [
    ...(timetable.value?.entries ?? []),
    ...examEntries.value,
    ...experimentEntries.value,
  ]);
  const hasTimedEntries = computed(() => timedEntries.value.length > 0);
  const maxPeriods = computed(() => {
    const slotMaximum = Math.max(
      0,
      ...(timetable.value?.slots ?? []).map((x: any) => x.periodNumber),
    );
    const entryMaximum = Math.max(
      0,
      ...timedEntries.value.map((x: any) => x.startPeriod + x.periodCount - 1),
    );
    return Math.max(8, slotMaximum, entryMaximum);
  });
  const totalWeeks = computed(() => {
    const end = parseDate(timetable.value?.term?.endDate);
    if (!termMonday.value || !end) return 1;
    const dateWeeks = Math.ceil(
      (end.getTime() - termMonday.value.getTime() + 86400000) / (7 * 86400000),
    );
    const entryWeeks = Math.max(
      1,
      ...timedEntries.value.map((entry: any) => entry.endWeek),
    );
    return Math.max(1, dateWeeks, entryWeeks);
  });
  const currentTermWeek = computed(() => {
    if (!termMonday.value) return null;
    const now = new Date();
    now.setHours(0, 0, 0, 0);
    const week =
      Math.floor((now.getTime() - termMonday.value.getTime()) / (7 * 86400000)) +
      1;
    return week >= 1 && week <= totalWeeks.value ? week : null;
  });
  const weekEntries = computed(() =>
    timedEntries.value.filter((entry: any) =>
      occursInWeek(entry, selectedWeek.value),
    ),
  );
  const dayEntries = computed(() =>
    weekEntries.value.filter(
      (entry: any) => entry.dayOfWeek === selectedDay.value,
    ),
  );
  const sortedExamEntries = computed(() =>
    examEntries.value
      .slice()
      .sort(
        (a: any, b: any) =>
          String(a.examDate).localeCompare(String(b.examDate)) ||
          a.startPeriod - b.startPeriod ||
          String(a.courseCode).localeCompare(String(b.courseCode)),
      ),
  );
  const sortedExperimentEntries = computed(() =>
    experimentEntries.value
      .slice()
      .sort(
        (a: any, b: any) =>
          String(a.experimentDate).localeCompare(String(b.experimentDate)) ||
          a.startPeriod - b.startPeriod ||
          String(a.experimentProjectCode).localeCompare(
            String(b.experimentProjectCode),
          ),
      ),
  );
  const visibleGridEntries = computed(() =>
    viewMode.value === "overview"
      ? (timetable.value?.entries ?? [])
      : weekEntries.value,
  );
  const hasOverviewCourseEntries = computed(
    () => (timetable.value?.entries ?? []).length > 0,
  );
  const selectedWeekLabel = computed(() => weekLabel(selectedWeek.value));
  const selectedDayDate = computed(() => {
    if (!termMonday.value) return "";
    return formatMonthDay(
      addDays(
        termMonday.value,
        (selectedWeek.value - 1) * 7 + selectedDay.value - 1,
      ),
    );
  });

  function weeks(entry: any) {
    const pattern = patternLabels.value[entry.weekPattern];
    return t("timetableScript.weeks", {
      start: entry.startWeek,
      end: entry.endWeek,
      pattern: entry.weekPattern === "All" ? "" : ` · ${pattern}`,
    });
  }

  function entryTiming(entry: any) {
    const periods = t("timetableScript.periods", {
      start: entry.startPeriod,
      end: entry.startPeriod + entry.periodCount - 1,
    });
    if (entry.isExperiment) {
      return `${formatActivityDate(entry.experimentDate, t("timetableScript.labDateToBeDetermined"))} · ${periods}`;
    }
    return entry.isExam
      ? `${formatActivityDate(entry.examDate, t("timetableScript.examDateToBeDetermined"))} · ${periods}`
      : `${weeks(entry)} · ${periods}`;
  }

  function formatExamDate(value?: string) {
    return formatActivityDate(value, t("timetableScript.examDateToBeDetermined"));
  }

  function formatActivityDate(
    value?: string,
    fallback = t("timetableScript.dateToBeDetermined"),
  ) {
    const date = parseDate(value);
    return date
      ? new Intl.DateTimeFormat(getDisplayLocale(), {
          month: "numeric",
          day: "numeric",
        }).format(date)
      : fallback;
  }

  function experimentMode(entry: any) {
    return (
      experimentModeLabels.value[entry.experimentArrangementMode] ??
      t("timetableScript.labArrangement")
    );
  }

  function location(entry: any) {
    return [entry.campusName, entry.buildingName, entry.classroomName]
      .filter(Boolean)
      .join(" · ");
  }

  function parseDate(value?: string) {
    if (!value) return null;
    const date = new Date(`${value.slice(0, 10)}T00:00:00`);
    return Number.isNaN(date.getTime()) ? null : date;
  }

  function addDays(date: Date, days: number) {
    const result = new Date(date);
    result.setDate(result.getDate() + days);
    return result;
  }

  function formatMonthDay(date: Date) {
    return new Intl.DateTimeFormat(getDisplayLocale(), {
      month: "numeric",
      day: "numeric",
    }).format(date);
  }

  function weekLabel(week: number) {
    if (!termMonday.value) return t("timetableScript.weekOnly", { week });
    const start = addDays(termMonday.value, (week - 1) * 7);
    const termEnd = parseDate(timetable.value?.term?.endDate);
    const calculatedEnd = addDays(start, 6);
    const end = termEnd && calculatedEnd > termEnd ? termEnd : calculatedEnd;
    return t("timetableScript.weekRange", {
      week,
      start: formatMonthDay(start),
      end: formatMonthDay(end),
    });
  }

  function weekdayDate(day: number) {
    if (viewMode.value !== "week" || !termMonday.value) return "";
    return formatMonthDay(
      addDays(termMonday.value, (selectedWeek.value - 1) * 7 + day - 1),
    );
  }

  function occursInWeek(entry: any, week: number) {
    if (week < entry.startWeek || week > entry.endWeek) return false;
    if (entry.weekPattern === "Odd") return week % 2 === 1;
    if (entry.weekPattern === "Even") return week % 2 === 0;
    return true;
  }

  function syncSelectedWeek() {
    const termKey = timetable.value?.term?.id ?? "";
    if (termKey !== loadedTermId.value) {
      loadedTermId.value = termKey;
      selectedWeek.value = currentTermWeek.value ?? 1;
    } else {
      selectedWeek.value = Math.min(
        Math.max(1, selectedWeek.value),
        totalWeeks.value,
      );
    }
  }

  function changeWeek(delta: number) {
    selectedWeek.value = Math.min(
      totalWeeks.value,
      Math.max(1, selectedWeek.value + delta),
    );
  }

  watch(timetable, (result) => {
    if (result) syncSelectedWeek();
  });

  return {
    viewMode, selectedWeek, selectedDay, weekdays,
    planStatusLabels, slotMap, examEntries, experimentEntries,
    hasTimedEntries, maxPeriods, totalWeeks, currentTermWeek,
    weekEntries, dayEntries, sortedExamEntries, sortedExperimentEntries,
    visibleGridEntries, hasOverviewCourseEntries, selectedWeekLabel, selectedDayDate,
    entryTiming, formatExamDate, formatActivityDate, experimentMode,
    location, weekLabel, weekdayDate, changeWeek,
  };
}
