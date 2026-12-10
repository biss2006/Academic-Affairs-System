<script setup lang="ts">
import { getDisplayLocale } from "../i18n";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, ref, watch } from "vue";
import {
  ArrowLeft,
  ArrowRight,
  Calendar,
  CopyDocument,
  Document,
  Download,
  RefreshRight,
  SwitchButton,
} from "@element-plus/icons-vue";
import { useRoute } from "vue-router";
import http, { apiErrorMessage } from "../api/http";
import { downloadApiFile, downloadApiPostFile } from "../api/excel";
import { useAuthStore } from "../stores/auth";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from "../utils/academicTerms";
import { branding } from "../config/branding";

const route = useRoute();
const auth = useAuthStore();
const isMine = computed(() => route.meta.mine === true);
const isPublic = computed(() => route.meta.public === true);
const isTeacherView = computed(() => route.meta.teacherView === true);
const isTeacher = computed(
  () =>
    auth.user?.roles.includes("Teacher") &&
    !auth.user?.roles.some((role) =>
      ["SuperAdmin", "AcademicAdmin", "CollegeAdmin"].includes(role),
    ),
);
const teacherIdParam = computed(
  () => route.params.teacherId as string | undefined,
);
const isManager = computed(
  () =>
    !isMine.value &&
    !isPublic.value &&
    !isTeacherView.value &&
    (auth.user?.roles.some((role) =>
      ["SuperAdmin", "AcademicAdmin", "CollegeAdmin", "Leader"].includes(role),
    ) ??
      false),
);
const loading = ref(false);
const publicOptionsLoaded = ref(false);
const exportingPdf = ref(false);
const batchExporting = ref(false);
const batchResourceIds = ref<string[]>([]);
const calendarDialogVisible = ref(false);
const calendarLoading = ref(false);
const calendarActionLoading = ref(false);
const calendarSubscription = ref<any | null>(null);
const terms = ref<any[]>([]);
const colleges = ref<any[]>([]);
const majors = ref<any[]>([]);
const classes = ref<any[]>([]);
const teachers = ref<any[]>([]);
const campuses = ref<any[]>([]);
const buildings = ref<any[]>([]);
const classrooms = ref<any[]>([]);
const plans = ref<any[]>([]);
const termId = ref("");
const planId = ref("");
const resourceType = ref<"Class" | "Teacher" | "Classroom">("Class");
const grade = ref<number | undefined>();
const collegeId = ref("");
const majorId = ref("");
const classId = ref("");
const teacherId = ref("");
const campusId = ref("");
const buildingId = ref("");
const classroomId = ref("");
const timetable = ref<any | null>(null);
const moodleCourses = ref<Array<{ id: string; taskNumber: string; taskName: string; courseName: string; moodleCourseUrl: string }>>([]);
const moodleCoursesLoading = ref(false);
let moodleRequest = 0;
const isStudentMine = computed(() => isMine.value && (auth.user?.roles.includes("Student") ?? false));

watch([termId, isStudentMine], async ([term, enabled]) => {
  const request = ++moodleRequest;
  moodleCourses.value = [];
  if (!term || !enabled) { moodleCoursesLoading.value = false; return; }
  moodleCoursesLoading.value = true;
  try {
    const result = await http.get('/course-selections/my-moodle-courses', { params: { academicTermId: term } });
    if (request === moodleRequest) moodleCourses.value = result.data;
  } catch (error) {
    if (request === moodleRequest) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (request === moodleRequest) moodleCoursesLoading.value = false;
  }
}, { immediate: true });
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

const grades = computed(() =>
  [...new Set(classes.value.map((item) => item.grade))].sort((a, b) => b - a),
);
const filteredMajors = computed(() =>
  majors.value.filter(
    (item) => !collegeId.value || item.collegeId === collegeId.value,
  ),
);
const filteredClasses = computed(() =>
  classes.value.filter(
    (item) =>
      (!grade.value || item.grade === grade.value) &&
      (!collegeId.value || item.collegeId === collegeId.value) &&
      (!majorId.value || item.majorId === majorId.value),
  ),
);
const filteredTeachers = computed(() =>
  teachers.value.filter(
    (item) => !collegeId.value || item.collegeId === collegeId.value,
  ),
);
const filteredBuildings = computed(() =>
  buildings.value.filter(
    (item) => !campusId.value || item.campusId === campusId.value,
  ),
);
const filteredClassrooms = computed(() =>
  classrooms.value.filter(
    (item) =>
      (!campusId.value || item.campusId === campusId.value) &&
      (!buildingId.value || item.buildingId === buildingId.value),
  ),
);
const selectedResourceId = computed(() => {
  if (resourceType.value === "Teacher") return teacherId.value;
  if (resourceType.value === "Classroom") return classroomId.value;
  return classId.value;
});
const batchResources = computed(() => {
  if (resourceType.value === "Teacher") return filteredTeachers.value;
  if (resourceType.value === "Classroom") return filteredClassrooms.value;
  return filteredClasses.value;
});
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

function formatTime(value: string) {
  return value?.slice(0, 5) ?? "";
}

function gridEntryStyle(entry: any) {
  return withLaneStyle(entry, visibleGridEntries.value, {
    gridColumn: String(entry.dayOfWeek + 1),
    gridRow: `${entry.startPeriod + 1} / span ${entry.periodCount}`,
  });
}

function dayEntryStyle(entry: any) {
  return withLaneStyle(entry, dayEntries.value, {
    gridColumn: "2",
    gridRow: `${entry.startPeriod} / span ${entry.periodCount}`,
  });
}

function weeks(entry: any) {
  const pattern = patternLabels.value[entry.weekPattern];
  return t("timetableScript.weeks", {
    start: entry.startWeek,
    end: entry.endWeek,
    pattern: entry.weekPattern === "All" ? "" : ` · ${pattern}`,
  });
}

function entryKey(entry: any) {
  const kind = entry.isExperiment
    ? "experiment"
    : entry.isExam
      ? "exam"
      : "course";
  return `${kind}-${entry.id}-${entry.teachingTaskId ?? ""}`;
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

function laneFor(entry: any, entries: any[]) {
  const sameDay = entries
    .filter((item: any) => item.dayOfWeek === entry.dayOfWeek)
    .slice()
    .sort(
      (a: any, b: any) =>
        a.startPeriod - b.startPeriod ||
        b.periodCount - a.periodCount ||
        String(a.id).localeCompare(String(b.id)),
    );
  const layouts = new Map<string, { index: number; count: number }>();
  let cluster: any[] = [];
  let clusterEnd = -1;

  const placeCluster = () => {
    if (!cluster.length) return;
    const laneEnds: number[] = [];
    const placed = cluster.map((item: any) => {
      const start = item.startPeriod;
      const end = item.startPeriod + item.periodCount;
      let index = laneEnds.findIndex((laneEnd) => laneEnd <= start);
      if (index === -1) {
        index = laneEnds.length;
        laneEnds.push(end);
      } else {
        laneEnds[index] = end;
      }
      return { item, index };
    });
    const count = Math.max(1, laneEnds.length);
    placed.forEach(({ item, index }) =>
      layouts.set(entryKey(item), { index, count }),
    );
  };

  sameDay.forEach((item: any) => {
    const itemEnd = item.startPeriod + item.periodCount;
    if (cluster.length && item.startPeriod >= clusterEnd) {
      placeCluster();
      cluster = [];
      clusterEnd = -1;
    }
    cluster.push(item);
    clusterEnd = Math.max(clusterEnd, itemEnd);
  });
  placeCluster();
  return layouts.get(entryKey(entry)) ?? { index: 0, count: 1 };
}

function withLaneStyle(
  entry: any,
  entries: any[],
  base: Record<string, string>,
) {
  const lane = laneFor(entry, entries);
  return {
    ...base,
    width: `calc(${100 / lane.count}% - 8px)`,
    marginLeft: `calc(${(100 / lane.count) * lane.index}% + 4px)`,
  };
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

function setClassFilters(item: any) {
  if (!item) return;
  grade.value = item.grade;
  collegeId.value = item.collegeId;
  majorId.value = item.majorId;
}

async function loadPublicOptions() {
  const { data } = await http.get("/timetables/options");
  terms.value = data.terms;
  colleges.value = data.colleges;
  majors.value = data.majors;
  classes.value = data.classes;
  termId.value =
    defaultAcademicTermId(data.terms) ??
    data.terms.find((item: any) => item.hasPublishedTimetable)?.id ??
    "";
  const studentClassId = auth.user?.roles.includes("Student")
    ? (await http.get("/timetables/my-class")).data.administrativeClassId
    : undefined;
  const initialClass =
    data.classes.find((item: any) => item.id === studentClassId) ??
    data.classes.find((item: any) => item.hasPublishedTimetable) ??
    data.classes[0];
  classId.value = initialClass?.id ?? "";
  setClassFilters(initialClass);
}

async function loadManagementOptions() {
  if (!isManager.value || !termId.value) return;
  const { data } = await http.get("/timetables/management/options", {
    params: { academicTermId: termId.value },
  });
  plans.value = data.plans;
  colleges.value = data.colleges;
  majors.value = data.majors;
  classes.value = data.classes;
  teachers.value = data.teachers;
  campuses.value = data.campuses;
  buildings.value = data.buildings;
  classrooms.value = data.classrooms;
  if (!data.plans.some((item: any) => item.id === planId.value)) {
    planId.value =
      data.plans.find((item: any) => item.status === "Published")?.id ??
      data.plans[0]?.id ??
      "";
  }
  if (!data.classes.some((item: any) => item.id === classId.value)) {
    classId.value = data.classes[0]?.id ?? "";
    setClassFilters(data.classes[0]);
  }
  if (!data.teachers.some((item: any) => item.id === teacherId.value)) {
    teacherId.value = data.teachers[0]?.id ?? "";
  }
  if (!data.classrooms.some((item: any) => item.id === classroomId.value)) {
    classroomId.value = data.classrooms[0]?.id ?? "";
  }
}

async function onTermChanged() {
  batchResourceIds.value = [];
  if (isManager.value) await loadManagementOptions();
  await loadTimetable();
}

function onGradeChanged() {
  classId.value = "";
}

function onCollegeChanged() {
  majorId.value = "";
  classId.value = "";
  teacherId.value = "";
}

function onMajorChanged() {
  classId.value = "";
}

function onCampusChanged() {
  buildingId.value = "";
  classroomId.value = "";
}

function onBuildingChanged() {
  classroomId.value = "";
}

function onResourceTypeChanged() {
  batchResourceIds.value = [];
  collegeId.value = "";
  majorId.value = "";
  grade.value = undefined;
  campusId.value = "";
  buildingId.value = "";
  if (resourceType.value === "Class") {
    classId.value = classes.value[0]?.id ?? "";
    setClassFilters(classes.value[0]);
  } else if (resourceType.value === "Teacher") {
    teacherId.value = teachers.value[0]?.id ?? "";
  } else {
    classroomId.value = classrooms.value[0]?.id ?? "";
  }
}

function resourceLabel(item: any) {
  if (resourceType.value === "Teacher")
    return `${item.teacherNumber} · ${item.name}`;
  if (resourceType.value === "Classroom")
    return `${item.buildingName} · ${item.name}`;
  return `${item.code} · ${item.name}`;
}

function selectFilteredResources() {
  if (batchResources.value.length > 100) {
    ElMessage.warning(
      t("timetableScript.youCanExportUpTo100ItemsAtOnceNarrowYourFilters"),
    );
    return;
  }
  batchResourceIds.value = batchResources.value.map((item: any) => item.id);
}

function batchExportPayload() {
  if (!batchResourceIds.value.length) {
    ElMessage.warning(
      t("timetableScript.selectTimetablesFromTheFilteredResultsToExport"),
    );
    return null;
  }
  return {
    resourceType: resourceType.value,
    resourceIds: batchResourceIds.value,
    academicTermId: termId.value,
    schedulePlanId: planId.value || undefined,
  };
}

async function exportBatchExcel() {
  const payload = batchExportPayload();
  if (!payload) return;
  batchExporting.value = true;
  try {
    await downloadApiPostFile(
      "/timetables/management/export/batch.xlsx",
      payload,
      t("timetableScript.batchExcel", {
        term:
          terms.value.find((item: any) => item.id === termId.value)?.name ?? "",
      }),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    batchExporting.value = false;
  }
}

async function exportBatchPdf() {
  const payload = batchExportPayload();
  if (!payload) return;
  batchExporting.value = true;
  try {
    await downloadApiPostFile(
      "/timetables/management/export/batch.pdf",
      payload,
      t("timetableScript.batchPdf", {
        term:
          terms.value.find((item: any) => item.id === termId.value)?.name ?? "",
      }),
    );
  } catch (error) {
    ElMessage.error(
      t("timetableScript.pdfError", { error: apiErrorMessage(error) }),
    );
  } finally {
    batchExporting.value = false;
  }
}

async function loadTimetable() {
  if (!termId.value) {
    timetable.value = null;
    return;
  }
  if (!isMine.value && !isTeacherView.value && !selectedResourceId.value) {
    timetable.value = null;
    return;
  }
  loading.value = true;
  try {
    if (isMine.value) {
      timetable.value = (
        await http.get("/timetables/mine", {
          params: { academicTermId: termId.value },
        })
      ).data;
    } else if (isTeacherView.value && teacherIdParam.value) {
      timetable.value = (
        await http.get(`/timetables/teachers/${teacherIdParam.value}`, {
          params: { academicTermId: termId.value },
        })
      ).data;
    } else if (isManager.value) {
      timetable.value = (
        await http.get("/timetables/management/query", {
          params: {
            resourceType: resourceType.value,
            resourceId: selectedResourceId.value,
            academicTermId: termId.value,
            schedulePlanId: planId.value || undefined,
          },
        })
      ).data;
    } else {
      timetable.value = (
        await http.get(`/timetables/classes/${classId.value}`, {
          params: { academicTermId: termId.value },
        })
      ).data;
    }
    syncSelectedWeek();
  } catch (error) {
    timetable.value = null;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    loading.value = false;
  }
}

async function exportExcel() {
  try {
    if (isMine.value) {
      await downloadApiFile(
        `/timetables/mine/export.xlsx?academicTermId=${termId.value}`,
        t("timetableScript.mineExcel"),
      );
    } else if (isTeacherView.value && teacherIdParam.value) {
      await downloadApiFile(
        `/timetables/teachers/${teacherIdParam.value}/export.xlsx?academicTermId=${termId.value}`,
        t("timetableScript.teacherExcel", {
          name: timetable.value?.subject?.name ?? t("timetableScript.teacher"),
        }),
      );
    } else if (isManager.value) {
      const query = new URLSearchParams({
        resourceType: resourceType.value,
        resourceId: selectedResourceId.value,
        academicTermId: termId.value,
      });
      if (planId.value) query.set("schedulePlanId", planId.value);
      await downloadApiFile(
        `/timetables/management/export.xlsx?${query}`,
        t("timetableScript.subjectExcel", {
          name:
            timetable.value?.subject?.name ?? t("timetableScript.timetable"),
        }),
      );
    } else {
      await downloadApiFile(
        `/timetables/classes/${classId.value}/export.xlsx?academicTermId=${termId.value}`,
        t("timetableScript.teacherExcel", {
          name: timetable.value?.subject?.name ?? t("timetableScript.class"),
        }),
      );
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function exportPdf() {
  exportingPdf.value = true;
  try {
    if (isMine.value) {
      await downloadApiFile(
        `/timetables/mine/export.pdf?academicTermId=${termId.value}`,
        t("timetableScript.minePdf"),
      );
    } else if (isTeacherView.value && teacherIdParam.value) {
      await downloadApiFile(
        `/timetables/teachers/${teacherIdParam.value}/export.pdf?academicTermId=${termId.value}`,
        t("timetableScript.teacherPdf"),
      );
    } else if (isManager.value) {
      const query = new URLSearchParams({
        resourceType: resourceType.value,
        resourceId: selectedResourceId.value,
        academicTermId: termId.value,
      });
      if (planId.value) query.set("schedulePlanId", planId.value);
      await downloadApiFile(
        `/timetables/management/export.pdf?${query}`,
        t("timetableScript.genericPdf"),
      );
    } else {
      await downloadApiFile(
        `/timetables/classes/${classId.value}/export.pdf?academicTermId=${termId.value}`,
        t("timetableScript.classPdf"),
      );
    }
  } catch (error) {
    ElMessage.error(
      t("timetableScript.pdfError", { error: apiErrorMessage(error) }),
    );
  } finally {
    exportingPdf.value = false;
  }
}

async function openCalendarSubscription() {
  calendarDialogVisible.value = true;
  calendarLoading.value = true;
  try {
    calendarSubscription.value = normalizeCalendarSubscription(
      (await http.get("/timetables/mine/calendar-subscription")).data,
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    calendarLoading.value = false;
  }
}

async function enableCalendarSubscription() {
  calendarActionLoading.value = true;
  try {
    calendarSubscription.value = normalizeCalendarSubscription(
      (await http.post("/timetables/mine/calendar-subscription")).data,
    );
    ElMessage.success(
      t("attendanceBatch.personalTeachingCalendarSubscriptionEnabled"),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    calendarActionLoading.value = false;
  }
}

async function rotateCalendarSubscription() {
  try {
    await ElMessageBox.confirm(
      t(
        "timetableScript.resettingImmediatelyInvalidatesTheOldCalendarURLResubscribeWithTheNewURL",
      ),
      t("timetableScript.resetSubscriptionURL"),
      {
        type: "warning",
        confirmButtonText: t("timetableScript.confirmReset"),
        cancelButtonText: t("timetableScript.cancel"),
      },
    );
  } catch {
    return;
  }
  calendarActionLoading.value = true;
  try {
    calendarSubscription.value = normalizeCalendarSubscription(
      (await http.post("/timetables/mine/calendar-subscription/rotate")).data,
    );
    ElMessage.success(t("attendanceBatch.subscriptionURLReset"));
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    calendarActionLoading.value = false;
  }
}

async function disableCalendarSubscription() {
  try {
    await ElMessageBox.confirm(
      t(
        "timetableScript.afterDeactivationCalendarClientsCanNoLongerRetrieveTeachingSchedulesFromThisURL",
      ),
      t("timetableScript.deactivateCalendarSubscription"),
      {
        type: "warning",
        confirmButtonText: t("timetableScript.confirmDeactivation"),
        cancelButtonText: t("timetableScript.cancel"),
      },
    );
  } catch {
    return;
  }
  calendarActionLoading.value = true;
  try {
    await http.delete("/timetables/mine/calendar-subscription");
    calendarSubscription.value = { isEnabled: false };
    ElMessage.success(
      t("attendanceBatch.personalTeachingCalendarSubscriptionDisabled"),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    calendarActionLoading.value = false;
  }
}

async function copyCalendarUrl() {
  const value = calendarSubscription.value?.feedUrl;
  if (!value) return;
  try {
    if (navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(value);
    } else {
      const input = document.createElement("textarea");
      input.value = value;
      input.style.position = "fixed";
      input.style.opacity = "0";
      document.body.appendChild(input);
      input.select();
      document.execCommand("copy");
      input.remove();
    }
    ElMessage.success(t("attendanceBatch.subscriptionURLCopied"));
  } catch {
    ElMessage.error(
      t("attendanceBatch.copyFailedSelectTheSubscriptionURLManually"),
    );
  }
}

function openCalendarClient() {
  const value = calendarSubscription.value?.webcalUrl;
  if (value) window.location.href = value;
}

function normalizeCalendarSubscription(value: any) {
  if (!value?.feedPath) return value;
  const configuredBase = String(http.defaults.baseURL ?? "/api");
  const publicBase =
    import.meta.env.VITE_PUBLIC_BASE_URL ?? window.location.origin;
  const apiBase = new URL(
    configuredBase.endsWith("/") ? configuredBase : `${configuredBase}/`,
    publicBase,
  );
  const feedUrl = new URL(value.feedPath, apiBase).toString();
  return {
    ...value,
    feedUrl,
    webcalUrl: feedUrl.replace(/^https?:\/\//i, "webcal://"),
  };
}

async function downloadCalendarSnapshot() {
  try {
    await downloadApiFile(
      "/timetables/mine/calendar.ics",
      t("timetableScript.calendar"),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

watch([classId, teacherId, classroomId, planId, resourceType], loadTimetable);
watch(teacherIdParam, (newId) => {
  if (newId) loadTimetable();
});

onMounted(async () => {
  try {
    if (isTeacherView.value) {
      const { data } = await http.get("/timetables/options");
      terms.value = data.terms;
      termId.value = defaultAcademicTermId(data.terms) ?? "";
      await loadTimetable();
      return;
    }
    await loadPublicOptions();
    publicOptionsLoaded.value = true;
    if (isManager.value) await loadManagementOptions();
    await loadTimetable();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
});
</script>

<template>
  <main :class="['timetable-page', { 'public-timetable': isPublic }]">
    <section v-if="isStudentMine && (moodleCourses.length || moodleCoursesLoading)" class="moodle-courses" v-loading="moodleCoursesLoading">
      <h3>{{ t('moodle.myCourses') }}</h3>
      <div class="moodle-course-list">
        <a v-for="course in moodleCourses" :key="course.id" :href="course.moodleCourseUrl" target="_blank" rel="noopener noreferrer">
          <strong>{{ course.courseName }}</strong><span>{{ course.taskName }} · {{ course.taskNumber }}</span><span>{{ t('moodle.open') }} ↗</span>
        </a>
      </div>
    </section>
    <header v-if="isPublic" class="public-header">
      <router-link class="public-brand" to="/timetable">{{
        t("timetableTemplate.nameTimetableSearch", { name: branding.shortName })
      }}</router-link>
      <router-link class="login-link" to="/login">{{
        t("timetableTemplate.signIn")
      }}</router-link>
    </header>

    <section :class="isPublic ? 'timetable-heading' : 'page-intro'">
      <div>
        <span class="section-kicker">{{
          isMine && isTeacher
            ? t("timetableTemplate.myTeachingSchedule")
            : isMine
              ? t("timetableTemplate.myClassSchedule")
              : isTeacherView
                ? t("attendanceBatch.teacherTimetable")
                : isManager
                  ? t("timetableTemplate.timetableManagement")
                  : t("attendanceBatch.classTimetable")
        }}</span>
        <h2>
          {{
            isMine && isTeacher
              ? t("timetableTemplate.myTeachingTimetable")
              : isMine
                ? t("dashboard.admin.actions.timetable.myLabel")
                : isTeacherView
                  ? t("attendanceBatch.teacherTimetable")
                  : isManager
                    ? t("timetableTemplate.timetableSearch")
                    : t("auth.activation.timetable")
          }}
        </h2>
        <p v-if="isMine && isTeacher">
          {{
            t(
              "timetableTemplate.teachingAssignmentsForThisTermUsingPublishedTimetablesOnly",
            )
          }}
        </p>
        <p v-else-if="isMine">
          {{
            t(
              "timetableTemplate.administrativeClassCoursesAndSelectedCoursesAreShownTogetherUsingPublishedTimetablesOnly",
            )
          }}
        </p>
        <p v-else-if="isTeacherView">
          {{
            t(
              "timetableTemplate.viewTheSelectedInstructorSTeachingScheduleForThisTerm",
            )
          }}
        </p>
        <p v-else-if="isManager">
          {{
            t(
              "timetableTemplate.searchClassInstructorAndVenueTimetablesSwitchBetweenDraftsAndPublishedVersions",
            )
          }}
        </p>
        <p v-else>
          {{
            t(
              "timetableTemplate.browsePublishedCourseAndExamSchedulesByYearCollegeMajorAndClass",
            )
          }}
        </p>
      </div>
      <div class="timetable-filters">
        <el-select
          v-model="termId"
          filterable
          :placeholder="t('attendanceBatch.selectATerm')"
          @change="onTermChanged"
        >
          <el-option
            v-for="term in terms"
            :key="term.id"
            :label="`${academicTermLabel(term)}${!isManager && !term.hasPublishedTimetable ? t('timetableTemplate.unpublished') : ''}`"
            :value="term.id"
            :class="academicTermOptionClass(term)"
          />
        </el-select>
        <el-select
          v-if="isManager"
          v-model="planId"
          :placeholder="t('attendanceBatch.selectTimetableVersion')"
        >
          <el-option
            v-for="item in plans"
            :key="item.id"
            :label="`${item.version} · ${item.name} · ${planStatusLabels[item.status]}`"
            :value="item.id"
          >
            <span>{{ item.version }} · {{ item.name }}</span>
            <el-tag
              size="small"
              :type="item.status === 'Published' ? 'success' : 'warning'"
              >{{ planStatusLabels[item.status] }}</el-tag
            >
          </el-option>
        </el-select>
      </div>
    </section>

    <section v-if="!isMine && !isTeacherView" class="resource-filter-panel">
      <div v-if="isManager" class="resource-type-tabs">
        <el-radio-group v-model="resourceType" @change="onResourceTypeChanged">
          <el-radio-button value="Class">{{
            t("attendanceBatch.classTimetable")
          }}</el-radio-button>
          <el-radio-button value="Teacher">{{
            t("attendanceBatch.teacherTimetable")
          }}</el-radio-button>
          <el-radio-button value="Classroom">{{
            t("attendanceBatch.venueTimetable")
          }}</el-radio-button>
        </el-radio-group>
      </div>
      <div v-if="resourceType === 'Class'" class="hierarchy-filters">
        <el-select
          v-model="grade"
          clearable
          :placeholder="t('businessLabels.allGrades')"
          @change="onGradeChanged"
        >
          <el-option
            v-for="item in grades"
            :key="item"
            :label="t('timetableTemplate.enrolledYear', { year: item })"
            :value="item"
          />
        </el-select>
        <el-select
          v-model="collegeId"
          clearable
          :placeholder="t('businessLabels.allColleges')"
          @change="onCollegeChanged"
        >
          <el-option
            v-for="item in colleges"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="majorId"
          clearable
          :placeholder="t('businessLabels.allMajors')"
          @change="onMajorChanged"
        >
          <el-option
            v-for="item in filteredMajors"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="classId"
          filterable
          :placeholder="t('auth.activation.selectClass')"
        >
          <el-option
            v-for="item in filteredClasses"
            :key="item.id"
            :label="`${item.code} · ${item.name}`"
            :value="item.id"
          />
        </el-select>
      </div>
      <div
        v-else-if="resourceType === 'Teacher'"
        class="hierarchy-filters compact"
      >
        <el-select
          v-model="collegeId"
          clearable
          :placeholder="t('businessLabels.allColleges')"
          @change="onCollegeChanged"
        >
          <el-option
            v-for="item in colleges"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="teacherId"
          filterable
          :placeholder="t('attendanceBatch.selectTeacher')"
        >
          <el-option
            v-for="item in filteredTeachers"
            :key="item.id"
            :label="`${item.teacherNumber} · ${item.name}${item.title ? ` · ${item.title}` : ''}`"
            :value="item.id"
          />
        </el-select>
      </div>
      <div v-else class="hierarchy-filters compact">
        <el-select
          v-model="campusId"
          clearable
          :placeholder="t('freeClassrooms.allCampuses')"
          @change="onCampusChanged"
        >
          <el-option
            v-for="item in campuses"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="buildingId"
          clearable
          :placeholder="t('attendanceBatch.allTeachingBuildings')"
          @change="onBuildingChanged"
        >
          <el-option
            v-for="item in filteredBuildings"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="classroomId"
          filterable
          :placeholder="t('repairManagement.selectClassroom')"
        >
          <el-option
            v-for="item in filteredClassrooms"
            :key="item.id"
            :label="
              t('timetableTemplate.buildingNameCapacityPeople', {
                building: item.buildingName,
                name: item.name,
                capacity: item.capacity,
              })
            "
            :value="item.id"
          />
        </el-select>
      </div>
      <small>
        {{
          t("timetableTemplate.availableCount", {
            count:
              resourceType === "Class"
                ? filteredClasses.length
                : resourceType === "Teacher"
                  ? filteredTeachers.length
                  : filteredClassrooms.length,
          })
        }}
      </small>
      <div v-if="isManager" class="batch-export-panel">
        <div class="batch-export-heading">
          <strong>{{ t("attendanceBatch.batchExport") }}</strong>
          <span>{{
            t("attendanceBatch.selectUpTo100ItemsFromTheCurrentResults")
          }}</span>
        </div>
        <el-select
          v-model="batchResourceIds"
          multiple
          filterable
          clearable
          collapse-tags
          collapse-tags-tooltip
          :placeholder="t('attendanceBatch.selectTimetablesToExport')"
        >
          <el-option
            v-for="item in batchResources"
            :key="item.id"
            :label="resourceLabel(item)"
            :value="item.id"
          />
        </el-select>
        <div class="batch-export-actions">
          <el-button size="small" @click="selectFilteredResources">{{
            t("attendanceBatch.selectAllFilteredResults")
          }}</el-button>
          <el-button
            size="small"
            :disabled="!batchResourceIds.length"
            @click="batchResourceIds = []"
            >{{ t("attendanceBatch.clear") }}</el-button
          >
          <span>{{
            t("timetableTemplate.countSelected", {
              count: batchResourceIds.length,
            })
          }}</span>
          <el-button
            size="small"
            type="primary"
            :loading="batchExporting"
            :disabled="!batchResourceIds.length"
            @click="exportBatchExcel"
            >{{ t("timetableTemplate.batchExportExcel") }}</el-button
          >
          <el-button
            size="small"
            :loading="batchExporting"
            :disabled="!batchResourceIds.length"
            @click="exportBatchPdf"
            >{{ t("timetableTemplate.batchExportPDF") }}</el-button
          >
        </div>
      </div>
    </section>

    <section v-loading="loading" class="timetable-sheet">
      <el-empty
        v-if="isPublic && publicOptionsLoaded && !loading && !timetable && !classId"
        :description="!termId ? t('timetableTemplate.noTermsAvailable') : filteredClasses.length ? t('timetableTemplate.selectClassToView') : t('timetableTemplate.noMatchingClasses')"
      />
      <div v-if="timetable" class="timetable-toolbar">
        <div>
          <el-radio-group v-model="viewMode" size="small">
            <el-radio-button value="overview">{{
              t("attendanceBatch.overview")
            }}</el-radio-button>
            <el-radio-button value="week">{{
              t("attendanceBatch.weekView")
            }}</el-radio-button>
            <el-radio-button value="day">{{
              t("attendanceBatch.dayView")
            }}</el-radio-button>
          </el-radio-group>
          <div v-if="viewMode !== 'overview'" class="week-switcher">
            <el-button
              :icon="ArrowLeft"
              circle
              size="small"
              :aria-label="t('attendanceBatch.previousWeek')"
              :disabled="selectedWeek <= 1"
              @click="changeWeek(-1)"
            />
            <el-select
              v-model="selectedWeek"
              size="small"
              :aria-label="t('attendanceBatch.selectTeachingWeek')"
            >
              <el-option
                v-for="week in totalWeeks"
                :key="week"
                :label="weekLabel(week)"
                :value="week"
              />
            </el-select>
            <el-button
              :icon="ArrowRight"
              circle
              size="small"
              :aria-label="t('attendanceBatch.nextWeek')"
              :disabled="selectedWeek >= totalWeeks"
              @click="changeWeek(1)"
            />
            <el-button
              v-if="currentTermWeek"
              size="small"
              :disabled="selectedWeek === currentTermWeek"
              @click="selectedWeek = currentTermWeek"
            >
              {{ t("attendanceBatch.goToCurrentWeek") }}
            </el-button>
          </div>
          <el-select
            v-if="viewMode === 'day'"
            v-model="selectedDay"
            size="small"
          >
            <el-option
              v-for="day in 7"
              :key="day"
              :label="weekdays[day]"
              :value="day"
            />
          </el-select>
        </div>
        <div>
          <el-button
            v-if="isMine"
            :icon="Calendar"
            @click="openCalendarSubscription"
          >
            {{ t("attendanceBatch.subscribeToCalendar") }}
          </el-button>
          <el-button :icon="Download" @click="exportExcel">{{
            t("teacherRoster.export")
          }}</el-button>
          <el-button
            :icon="Document"
            :loading="exportingPdf"
            @click="exportPdf"
            >{{ t("attendanceBatch.exportPDF") }}</el-button
          >
        </div>
      </div>

      <div v-if="timetable" class="timetable-export-area">
        <div class="sheet-meta">
          <div>
            <strong>{{ timetable.subject.name }}</strong>
            <span>
              {{ timetable.subject.code }}
              <template v-if="timetable.subject.collegeName">
                · {{ timetable.subject.collegeName }}</template
              >
              <template v-if="timetable.subject.majorName">
                · {{ timetable.subject.majorName }}</template
              >
              <template v-if="timetable.subject.description">
                · {{ timetable.subject.description }}</template
              >
            </span>
          </div>
          <div v-if="timetable.student">
            <strong>{{ timetable.student.name }}</strong>
            <span>{{ timetable.student.studentNumber }}</span>
          </div>
          <div>
            <strong>{{ timetable.term.name }}</strong>
            <span v-if="timetable.plan">
              {{ timetable.plan.version }} ·
              {{ planStatusLabels[timetable.plan.status] }}
              <template v-if="timetable.plan.publishedAt">
                {{
                  t("timetableTemplate.publishedTime", {
                    time: new Date(timetable.plan.publishedAt).toLocaleString(
                      getDisplayLocale(),
                    ),
                  })
                }}
              </template>
              <template v-if="examEntries.length">
                {{
                  t("timetableTemplate.countExamsIncluded", {
                    count: examEntries.length,
                  })
                }}
              </template>
              <template v-if="experimentEntries.length">
                {{
                  t("timetableTemplate.countLabsIncluded", {
                    count: experimentEntries.length,
                  })
                }}
              </template>
            </span>
            <span v-else-if="examEntries.length || experimentEntries.length">
              {{
                t("timetableTemplate.theRegularTimetableHasNotBeenPublished")
              }}
              <template v-if="examEntries.length">
                {{
                  t("timetableTemplate.countExamsLoaded", {
                    count: examEntries.length,
                  })
                }}</template
              >
              <template v-if="experimentEntries.length">
                {{
                  t("timetableTemplate.countLabsLoaded", {
                    count: experimentEntries.length,
                  })
                }}</template
              >
            </span>
            <span v-else>{{
              t("attendanceBatch.thisTermSTimetableHasNotBeenPublished")
            }}</span>
          </div>
        </div>

        <section
          v-if="timetable?.flexibleCourses?.length"
          class="flexible-courses"
        >
          <div class="flexible-heading">
            <div>
              <span>{{ t("attendanceBatch.flexibleCourses") }}</span>
              <strong>{{
                t("attendanceBatch.doesNotOccupyRegularClassTimeOrRooms")
              }}</strong>
            </div>
            <small>{{
              t("timetableTemplate.countCourses", {
                count: timetable.flexibleCourses.length,
              })
            }}</small>
          </div>
          <div class="flexible-course-list">
            <article
              v-for="course in timetable.flexibleCourses"
              :key="course.id"
            >
              <span>{{ course.courseCode }} · {{ course.taskNumber }}</span>
              <strong>{{ course.courseName }}</strong>
              <p>
                {{
                  course.teacherNames.join(t("academicPlanning.separator")) ||
                  t("timetableTemplate.instructorToBeAssigned")
                }}
              </p>
              <small>
                {{
                  t(
                    "timetableTemplate.weeksStartEndWeeklyHoursPerWeekTotalHoursTotal",
                    {
                      start: course.startWeek,
                      end: course.endWeek,
                      weekly: course.weeklyHours,
                      total: course.totalHours,
                    },
                  )
                }}
              </small>
            </article>
          </div>
        </section>

        <div
          v-if="
            (viewMode === 'week' && hasTimedEntries) ||
            (viewMode === 'overview' &&
              (hasOverviewCourseEntries ||
                sortedExamEntries.length ||
                sortedExperimentEntries.length))
          "
          class="timetable-view-section"
        >
          <div class="view-context">
            <div>
              <strong>{{
                viewMode === "overview"
                  ? t("attendanceBatch.fullTermOverview")
                  : selectedWeekLabel
              }}</strong>
              <span>
                {{
                  viewMode === "overview"
                    ? t(
                        "attendanceBatch.regularClassesAreShownByPeriodFollowedByExamsAndLabsByDate",
                      )
                    : t("timetableTemplate.countClassesExamsAndLabsThisWeek", {
                        count: weekEntries.length,
                      })
                }}
              </span>
            </div>
            <small v-if="viewMode === 'overview'">{{
              t(
                "attendanceBatch.courseCardsShowTheWeekRangeAndOddEvenWeekPattern",
              )
            }}</small>
            <small v-else-if="!weekEntries.length">{{
              t("attendanceBatch.noClassesExamsOrLabsThisWeek")
            }}</small>
          </div>
          <div class="timetable-scroll">
            <div
              class="week-grid"
              :style="{ gridTemplateRows: `48px repeat(${maxPeriods}, 110px)` }"
            >
              <div class="grid-corner">{{ t("attendanceBatch.period") }}</div>
              <div v-for="day in 7" :key="`head-${day}`" class="day-head">
                <strong>{{ weekdays[day] }}</strong>
                <small v-if="weekdayDate(day)">{{ weekdayDate(day) }}</small>
              </div>
              <template v-for="period in maxPeriods" :key="`period-${period}`">
                <div
                  class="period-head"
                  :style="{ gridRow: String(period + 1) }"
                >
                  <strong>{{
                    t("timetableTemplate.periodPeriod", { period })
                  }}</strong>
                  <span v-if="slotMap.get(period)">
                    {{ formatTime(slotMap.get(period).startsAt) }}—{{
                      formatTime(slotMap.get(period).endsAt)
                    }}
                  </span>
                </div>
                <div
                  v-for="day in 7"
                  :key="`cell-${period}-${day}`"
                  class="grid-cell"
                  :style="{
                    gridColumn: String(day + 1),
                    gridRow: String(period + 1),
                  }"
                />
              </template>
              <article
                v-for="entry in visibleGridEntries"
                :key="entryKey(entry)"
                class="course-block"
                :class="{
                  'exam-block': entry.isExam,
                  'experiment-block': entry.isExperiment,
                  'scheduled-experiment-block':
                    !entry.isExperiment && entry.kind === 'Experiment',
                }"
                :style="gridEntryStyle(entry)"
              >
                <strong>
                  <span v-if="entry.isExam" class="entry-kind">{{
                    t("businessLabels.exam")
                  }}</span>
                  <span
                    v-if="entry.isExperiment"
                    class="entry-kind experiment-kind"
                    >{{ t("attendanceBatch.lab") }}</span
                  >
                  <span
                    v-if="!entry.isExperiment && entry.kind === 'Experiment'"
                    class="entry-kind scheduled-experiment-kind"
                    >{{ t("attendanceBatch.labClass") }}</span
                  >
                  {{
                    entry.isExperiment
                      ? entry.experimentProjectName
                      : entry.courseName
                  }}
                </strong>
                <span v-if="entry.isExam && entry.examPlanName">{{
                  entry.examPlanName
                }}</span>
                <span v-if="entry.isExperiment">
                  {{ entry.courseName }} · {{ experimentMode(entry) }}
                </span>
                <span>{{
                  entry.teacherNames.join(t("academicPlanning.separator")) ||
                  t("timetableTemplate.instructorToBeAssigned")
                }}</span>
                <span>{{ location(entry) }}</span>
                <small>{{ entryTiming(entry) }}</small>
              </article>
            </div>
          </div>
        </div>
        <div v-else-if="viewMode === 'day' && hasTimedEntries" class="day-view">
          <header>
            <div>
              <strong
                >{{ weekdays[selectedDay] }} · {{ selectedDayDate }}</strong
              >
              <small>{{ selectedWeekLabel }}</small>
            </div>
            <span>{{
              t(
                "timetableTemplate.countActivitiesConsecutiveClassesOccupyTheirActualNumberOfPeriods",
                { count: dayEntries.length },
              )
            }}</span>
          </header>
          <div
            class="day-grid"
            :style="{ gridTemplateRows: `repeat(${maxPeriods}, 92px)` }"
          >
            <template v-for="period in maxPeriods" :key="`day-${period}`">
              <div
                class="day-period-label"
                :style="{ gridRow: String(period) }"
              >
                <strong>{{
                  t("timetableTemplate.periodPeriod", { period })
                }}</strong>
                <span v-if="slotMap.get(period)">
                  {{ formatTime(slotMap.get(period).startsAt) }}—{{
                    formatTime(slotMap.get(period).endsAt)
                  }}
                </span>
              </div>
              <div
                class="day-grid-cell"
                :style="{ gridColumn: '2', gridRow: String(period) }"
              />
            </template>
            <article
              v-for="entry in dayEntries"
              :key="entryKey(entry)"
              class="day-course-block"
              :class="{
                'exam-block': entry.isExam,
                'experiment-block': entry.isExperiment,
                'scheduled-experiment-block':
                  !entry.isExperiment && entry.kind === 'Experiment',
              }"
              :style="dayEntryStyle(entry)"
            >
              <strong>
                <span v-if="entry.isExam" class="entry-kind">{{
                  t("businessLabels.exam")
                }}</span>
                <span
                  v-if="entry.isExperiment"
                  class="entry-kind experiment-kind"
                  >{{ t("attendanceBatch.lab") }}</span
                >
                <span
                  v-if="!entry.isExperiment && entry.kind === 'Experiment'"
                  class="entry-kind scheduled-experiment-kind"
                  >{{ t("attendanceBatch.labClass") }}</span
                >
                {{
                  entry.isExperiment
                    ? entry.experimentProjectName
                    : entry.courseName
                }}
              </strong>
              <span v-if="entry.isExam && entry.examPlanName">{{
                entry.examPlanName
              }}</span>
              <span v-if="entry.isExperiment">
                {{ entry.courseName }} · {{ experimentMode(entry) }}
              </span>
              <span>{{
                entry.teacherNames.join(t("academicPlanning.separator")) ||
                t("timetableTemplate.instructorToBeAssigned")
              }}</span>
              <span>{{ location(entry) }}</span>
              <small>{{ entryTiming(entry) }}</small>
            </article>
            <span v-if="!dayEntries.length" class="day-no-courses">{{
              t("attendanceBatch.noTeachingActivitiesOnThisDay")
            }}</span>
          </div>
        </div>
        <el-empty
          v-else-if="
            timetable &&
            !loading &&
            !hasTimedEntries &&
            !timetable.flexibleCourses?.length
          "
          :description="
            timetable.plan
              ? t('timetableTemplate.thisTimetableHasNoCoursesExamsOrLabsYet')
              : t(
                  'timetableTemplate.noTimetableExamOrLabScheduleHasBeenPublishedForThisTerm',
                )
          "
        />

        <section
          v-if="viewMode === 'overview' && sortedExamEntries.length"
          class="exam-overview"
        >
          <header>
            <div>
              <span>{{ t("dashboard.student.sections.exams") }}</span>
              <strong>{{ t("attendanceBatch.publishedExamSchedule") }}</strong>
            </div>
            <small>{{
              t("timetableTemplate.countExamsSortedByExamDate", {
                count: sortedExamEntries.length,
              })
            }}</small>
          </header>
          <div class="exam-overview-list">
            <article v-for="entry in sortedExamEntries" :key="entryKey(entry)">
              <div class="exam-date">
                <strong>{{ formatExamDate(entry.examDate) }}</strong>
                <span>{{ weekdays[entry.dayOfWeek] }}</span>
                <small>{{
                  t("timetableTemplate.weekWeek", { week: entry.startWeek })
                }}</small>
              </div>
              <div class="exam-summary">
                <span
                  >{{ entry.courseCode }} ·
                  {{
                    entry.examPlanName || t("timetableTemplate.publishedExam")
                  }}</span
                >
                <strong>{{ entry.courseName }}</strong>
                <p>{{ location(entry) }}</p>
                <small>
                  {{
                    t("timetableTemplate.weekWeekPeriodsStartEnd", {
                      week: entry.startWeek,
                      start: entry.startPeriod,
                      end: entry.startPeriod + entry.periodCount - 1,
                    })
                  }}
                </small>
                <small v-if="entry.examRoomCount > 1">
                  {{
                    t(
                      "timetableTemplate.instructorTeachersStudentsCanSignInToViewTheirRoomAndInvigilators",
                      {
                        teachers:
                          entry.teacherNames.join(
                            t("academicPlanning.separator"),
                          ) || t("timetableTemplate.toBeAssigned"),
                      },
                    )
                  }}
                </small>
                <small v-else>{{
                  entry.teacherNames.join(t("academicPlanning.separator")) ||
                  t("timetableTemplate.invigilatorToBeAssigned")
                }}</small>
              </div>
            </article>
          </div>
        </section>

        <section
          v-if="viewMode === 'overview' && sortedExperimentEntries.length"
          class="exam-overview experiment-overview"
        >
          <header>
            <div>
              <span>{{ t("attendanceBatch.labSchedule") }}</span>
              <strong>{{ t("attendanceBatch.myLabSchedule") }}</strong>
            </div>
            <small>{{
              t("timetableTemplate.countLabsBookingChangesSyncAutomatically", {
                count: sortedExperimentEntries.length,
              })
            }}</small>
          </header>
          <div class="exam-overview-list">
            <article
              v-for="entry in sortedExperimentEntries"
              :key="entryKey(entry)"
            >
              <div class="exam-date">
                <strong>{{
                  formatActivityDate(
                    entry.experimentDate,
                    t("timetableTemplate.dateToBeDetermined"),
                  )
                }}</strong>
                <span>{{ weekdays[entry.dayOfWeek] }}</span>
                <small>{{
                  t("timetableTemplate.weekWeek", { week: entry.startWeek })
                }}</small>
              </div>
              <div class="exam-summary">
                <span
                  >{{ entry.experimentProjectCode }} ·
                  {{ experimentMode(entry) }}</span
                >
                <strong>{{ entry.experimentProjectName }}</strong>
                <p>{{ entry.courseName }} · {{ location(entry) }}</p>
                <small>
                  {{
                    t("timetableTemplate.weekWeekPeriodsStartEnd", {
                      week: entry.startWeek,
                      start: entry.startPeriod,
                      end: entry.startPeriod + entry.periodCount - 1,
                    })
                  }}
                </small>
                <small>{{
                  entry.teacherNames.join(t("academicPlanning.separator")) ||
                  t("timetableTemplate.labInstructorToBeAssigned")
                }}</small>
              </div>
            </article>
          </div>
        </section>
      </div>
    </section>

    <el-dialog
      v-model="calendarDialogVisible"
      :title="t('attendanceBatch.personalTeachingCalendarSubscription')"
      width="640px"
      class="calendar-subscription-dialog"
    >
      <div v-loading="calendarLoading" class="calendar-subscription">
        <template v-if="calendarSubscription?.isEnabled">
          <div class="calendar-status active">
            <span>{{ t("attendanceBatch.liveChanges") }}</span>
            <div>
              <strong>{{ t("attendanceBatch.subscriptionEnabled") }}</strong>
              <small>{{
                t(
                  "attendanceBatch.calendarClientsUpdateTimetableExamAndLabChangesAtTheNextSync",
                )
              }}</small>
            </div>
          </div>

          <div class="calendar-url-field">
            <label>{{ t("attendanceBatch.subscriptionURL") }}</label>
            <el-input :model-value="calendarSubscription.feedUrl" readonly>
              <template #append>
                <el-button
                  :icon="CopyDocument"
                  :aria-label="t('attendanceBatch.copySubscriptionURL')"
                  @click="copyCalendarUrl"
                />
              </template>
            </el-input>
            <small>{{
              t("attendanceBatch.thisURLActsAsAnAccessKeyDoNotShareItPublicly")
            }}</small>
          </div>

          <div class="calendar-actions">
            <el-button
              type="primary"
              :icon="Calendar"
              @click="openCalendarClient"
            >
              {{ t("attendanceBatch.subscribeInACalendarApp") }}
            </el-button>
            <el-button :icon="Download" @click="downloadCalendarSnapshot">
              {{ t("attendanceBatch.downloadOneTimeICS") }}
            </el-button>
          </div>

          <div class="calendar-security-actions">
            <el-button
              :icon="RefreshRight"
              :loading="calendarActionLoading"
              @click="rotateCalendarSubscription"
              >{{ t("attendanceBatch.resetURL") }}</el-button
            >
            <el-button
              type="danger"
              plain
              :icon="SwitchButton"
              :loading="calendarActionLoading"
              @click="disableCalendarSubscription"
              >{{ t("attendanceBatch.disableSubscription") }}</el-button
            >
          </div>
        </template>

        <template v-else-if="calendarSubscription">
          <div class="calendar-status">
            <span>{{ t("attendanceBatch.personalCalendar") }}</span>
            <div>
              <strong>{{
                t("attendanceBatch.syncTeachingSchedulesToYourCalendar")
              }}</strong>
              <small>{{
                t(
                  "attendanceBatch.enablingCreatesAPersonalSubscriptionURLThatCanBeResetOrDisabledAtAnyTime",
                )
              }}</small>
            </div>
          </div>
          <el-button
            type="primary"
            :icon="Calendar"
            :loading="calendarActionLoading"
            @click="enableCalendarSubscription"
            >{{
              t("attendanceBatch.enablePersonalCalendarSubscription")
            }}</el-button
          >
          <el-button :icon="Download" @click="downloadCalendarSnapshot">
            {{ t("attendanceBatch.downloadOneTimeICSOnly") }}
          </el-button>
        </template>

        <div class="calendar-coverage">
          <strong>{{ t("attendanceBatch.automaticallySynchronized") }}</strong>
          <ul>
            <li>
              {{
                t(
                  "attendanceBatch.publishedRegularClassesAndTheLatestAdjustments",
                )
              }}
            </li>
            <li>
              {{
                t(
                  "attendanceBatch.studentExamsAndMakeupExamsTeacherClassesAndInvigilation",
                )
              }}
            </li>
            <li>
              {{
                t(
                  "attendanceBatch.centralizedLabsAndTheStudentSBookedSelfScheduledLabs",
                )
              }}
            </li>
            <li>
              {{
                t(
                  "attendanceBatch.flexibleCoursesGenerateAnAllDayReminderOnTheFirstDayOfTerm",
                )
              }}
            </li>
          </ul>
          <p>
            {{
              t(
                "timetableTemplate.subscribeDirectlyInAppleCalendarOrCopyTheURLAndAddItInGoogleCalendarOrOutlookCrossDeviceSyncRequiresAPubliclyAccessibleHTTPSService",
              )
            }}
          </p>
        </div>
      </div>
    </el-dialog>
  </main>
</template>

<style scoped>
.moodle-courses { padding: 16px 20px; border: 1px solid var(--line); background: var(--surface); }
.moodle-courses h3 { margin: 0 0 12px; font-size: 16px; }
.moodle-course-list { display: flex; flex-wrap: wrap; gap: 10px; }
.moodle-course-list a { display: grid; gap: 4px; min-width: 190px; padding: 10px 14px; border: 1px solid var(--line); color: var(--indigo); text-decoration: none; }
.moodle-course-list a:hover { background: var(--surface-muted); }
.moodle-course-list a span { color: var(--muted); font-size: 12px; }
.timetable-page {
  min-width: 0;
  width: 100%;
  display: grid;
  grid-template-columns: minmax(0, 1fr);
  gap: 20px;
}
.public-timetable {
  max-width: 100vw;
  min-height: 100vh;
  padding: 0 32px 40px;
  box-sizing: border-box;
  background: #f4f7fa;
}
.public-header {
  height: 68px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  border-bottom: 1px solid var(--line);
}
.public-brand {
  color:var(--ink);
  font-weight: 750;
  text-decoration: none;
  letter-spacing: 0.02em;
}
.login-link {
  color: #176b87;
  text-decoration: none;
  font-weight: 650;
}
.timetable-heading {
  display: flex;
  flex-wrap: wrap;
  align-items: end;
  justify-content: space-between;
  gap: 24px;
  padding: 24px 28px;
  background: var(--surface);
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
  box-shadow: var(--shadow-card);
}
.timetable-heading h2 {
  margin: 5px 0 8px;
  color:var(--ink);
  font: 700 27px/1.3 "STZhongsong", "Songti SC", serif;
}
.timetable-heading p {
  margin: 0;
  color: var(--muted);
}
.timetable-filters {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
}
.timetable-filters .el-select {
  width: 270px;
}
.resource-filter-panel {
  padding: 16px 18px;
  display: grid;
  grid-template-columns: auto minmax(0, 1fr) auto;
  align-items: center;
  gap: 14px;
  border: 1px solid var(--line);
  border-left: 4px solid var(--teal);
  border-radius: var(--radius-card);
  background: var(--surface);
}
.resource-type-tabs {
  flex-shrink: 0;
}
.hierarchy-filters {
  min-width: 0;
  display: grid;
  grid-template-columns: repeat(4, minmax(140px, 1fr));
  gap: 10px;
}
.hierarchy-filters.compact {
  grid-template-columns: repeat(3, minmax(170px, 260px));
}
.resource-filter-panel > small {
  color:var(--muted);
  white-space: nowrap;
}
.timetable-sheet {
  min-width: 0;
  min-height: 360px;
  padding: 22px;
  background: var(--surface);
  border: 1px solid var(--line);
}
.timetable-toolbar {
  margin-bottom: 16px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}
.timetable-toolbar > div {
  display: flex;
  align-items: center;
  gap: 10px;
}
.timetable-toolbar .el-select {
  width: 120px;
}
.timetable-toolbar .week-switcher {
  display: flex;
  align-items: center;
  gap: 6px;
  padding-left: 2px;
}
.timetable-toolbar .week-switcher .el-select {
  width: 245px;
}
.calendar-subscription {
  min-height: 180px;
  display: grid;
  gap: 18px;
}
:global(.calendar-subscription-dialog) {
  max-width: calc(100vw - 24px);
}
.calendar-status {
  padding: 17px 18px;
  display: grid;
  grid-template-columns: 105px 1fr;
  gap: 18px;
  border: 1px solid var(--line);
  border-left: 4px solid #7890a4;
  background: var(--surface-muted);
}
.calendar-status.active {
  border-left-color: #27806e;
  background: #f3faf7;
}
.calendar-status > span {
  color: #637d92;
  font:
    700 10px/1.4 Consolas,
    monospace;
  letter-spacing: 0.08em;
}
.calendar-status.active > span {
  color: #277866;
}
.calendar-status > div {
  display: grid;
  gap: 5px;
}
.calendar-status strong {
  color:var(--ink);
}
.calendar-status small {
  color:var(--muted);
  line-height: 1.6;
}
.calendar-url-field {
  display: grid;
  gap: 8px;
}
.calendar-url-field label,
.calendar-coverage > strong {
  color: #314c62;
  font-size: 13px;
  font-weight: 700;
}
.calendar-url-field small {
  color: #a36922;
}
.calendar-actions,
.calendar-security-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
}
.calendar-security-actions {
  padding-top: 16px;
  border-top: 1px solid #e2e8ed;
}
.calendar-coverage {
  padding: 16px 18px;
  border: 1px solid var(--line);
  background: var(--surface-muted);
}
.calendar-coverage ul {
  margin: 10px 0;
  padding-left: 20px;
  color: #526b7d;
  line-height: 1.8;
  font-size: 13px;
}
.calendar-coverage p {
  margin: 0;
  color: #788895;
  font-size: 12px;
  line-height: 1.7;
}
.timetable-export-area {
  min-width: 0;
  padding: 2px;
  background: var(--surface);
}
.batch-export-panel {
  display: grid;
  gap: 10px;
  width: min(760px, 100%);
  margin-top: 8px;
  padding: 14px;
  border: 1px solid #d7e3ea;
  border-radius: var(--radius-card);
  background: #f8fbfc;
}
.batch-export-heading {
  display: flex;
  align-items: baseline;
  gap: 10px;
  color:var(--ink);
}
.batch-export-heading span,
.batch-export-actions span {
  color:var(--muted);
  font-size: 12px;
}
.batch-export-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}
.sheet-meta {
  display: flex;
  justify-content: space-between;
  gap: 24px;
  margin-bottom: 18px;
  padding-bottom: 16px;
  border-bottom: 1px solid #e6ebf0;
}
.sheet-meta div {
  display: grid;
  gap: 3px;
}
.sheet-meta strong {
  color:var(--ink);
}
.sheet-meta span {
  color:var(--muted);
  font-size: 13px;
}
.flexible-courses {
  margin-bottom: 20px;
  border: 1px solid #cfe1dc;
  background: #f5faf8;
}
.flexible-heading {
  padding: 12px 15px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  border-bottom: 1px solid #dce9e5;
}
.flexible-heading > div {
  display: flex;
  align-items: baseline;
  gap: 10px;
}
.flexible-heading span {
  color: #176b5d;
  font-size: 12px;
  font-weight: 750;
}
.flexible-heading strong {
  color: #506c65;
  font-size: 12px;
}
.flexible-heading small {
  color: #718b84;
}
.flexible-course-list {
  padding: 12px;
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(230px, 1fr));
  gap: 10px;
}
.flexible-course-list article {
  padding: 12px 13px;
  display: grid;
  gap: 4px;
  border-left: 3px solid #2d8975;
  background: var(--surface);
}
.flexible-course-list article > span {
  color: #277766;
  font:
    700 10px/1.3 Consolas,
    monospace;
}
.flexible-course-list article strong {
  color: #173f38;
  font-size: 14px;
}
.flexible-course-list article p {
  margin: 0;
  color: #5e746f;
  font-size: 12px;
}
.flexible-course-list article small {
  color: #778b86;
  font-size: 11px;
}
.timetable-scroll {
  overflow: auto;
}
.timetable-view-section {
  border: 1px solid var(--line);
}
.view-context {
  min-height: 54px;
  padding: 10px 14px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 20px;
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.view-context > div {
  display: grid;
  gap: 3px;
}
.view-context strong {
  color:var(--ink);
  font-size: 14px;
}
.view-context span,
.view-context small {
  color:var(--muted);
  font-size: 11px;
}
.week-grid {
  min-width: 1120px;
  display: grid;
  grid-template-columns: 92px repeat(7, minmax(140px, 1fr));
  position: relative;
}
.grid-corner,
.day-head,
.period-head {
  z-index: 2;
  background: #f3f6f8;
  border: 1px solid var(--line);
  color: #3f5366;
}
.grid-corner,
.day-head {
  display: grid;
  place-items: center;
  font-weight: 700;
}
.day-head {
  align-content: center;
  gap: 2px;
}
.day-head small {
  color: #7a8996;
  font-size: 10px;
  font-weight: 500;
}
.grid-corner {
  grid-column: 1;
  grid-row: 1;
}
.day-head {
  grid-row: 1;
}
.day-head:nth-of-type(2) {
  grid-column: 2;
}
.day-head:nth-of-type(3) {
  grid-column: 3;
}
.day-head:nth-of-type(4) {
  grid-column: 4;
}
.day-head:nth-of-type(5) {
  grid-column: 5;
}
.day-head:nth-of-type(6) {
  grid-column: 6;
}
.day-head:nth-of-type(7) {
  grid-column: 7;
}
.day-head:nth-of-type(8) {
  grid-column: 8;
}
.period-head {
  grid-column: 1;
  display: grid;
  place-content: center;
  gap: 4px;
  text-align: center;
}
.period-head span {
  color: #7c8b98;
  font-size: 11px;
}
.grid-cell {
  border: 1px solid #e4e9ee;
  background: var(--surface);
}
.course-block {
  z-index: 3;
  margin: 4px;
  padding: 9px 10px;
  overflow: hidden;
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  gap: 4px;
  border-left: 4px solid #176b87;
  background: #e9f3f5;
  color: #24475a;
  box-shadow: 0 2px 5px rgba(23, 50, 77, 0.08);
}
.course-block strong {
  color: #123a4b;
  font-size: 14px;
}
.course-block span {
  font-size: 12px;
}
.course-block small {
  margin-top: auto;
  color: #5f7885;
  font-size: 11px;
}
.course-block.exam-block,
.day-course-block.exam-block {
  border-left-color: #b65b32;
  background: #fff1e8;
  color: #70442f;
}
.course-block.exam-block strong,
.day-course-block.exam-block strong {
  color: #78391e;
}
.course-block.exam-block small,
.day-course-block.exam-block small {
  color: #8b5b43;
}
.course-block.experiment-block,
.day-course-block.experiment-block {
  border-left-color: #168276;
  background: #e7f5f1;
  color: #315f59;
}
.course-block.experiment-block strong,
.day-course-block.experiment-block strong {
  color: #155b53;
}
.course-block.experiment-block small,
.day-course-block.experiment-block small {
  color: #527a74;
}
.entry-kind {
  display: inline-block;
  margin-right: 5px;
  padding: 1px 5px;
  border-radius: var(--radius-xs);
  background: #b65b32;
  color: #fff;
  font-size: 10px !important;
  line-height: 1.5;
  vertical-align: 1px;
}
.entry-kind.experiment-kind {
  background: #168276;
}
.course-block.scheduled-experiment-block,
.day-course-block.scheduled-experiment-block {
  border-left-color: #b77819;
  background: #fff6df;
  color: #73521f;
}
.course-block.scheduled-experiment-block strong,
.day-course-block.scheduled-experiment-block strong {
  color: #66430e;
}
.entry-kind.scheduled-experiment-kind {
  background: #b77819;
}
.exam-overview {
  margin-top: 20px;
  border: 1px solid #e2d6cf;
  background: #fffaf7;
}
.exam-overview > header {
  padding: 14px 16px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  border-bottom: 1px solid #eaded7;
  background: #fff5ef;
}
.exam-overview > header > div {
  display: flex;
  align-items: baseline;
  gap: 10px;
}
.exam-overview > header span {
  color: #a34f2b;
  font:
    700 10px/1.4 Consolas,
    monospace;
  letter-spacing: 0.08em;
}
.exam-overview > header strong {
  color: #633824;
  font-size: 15px;
}
.exam-overview > header small {
  color: #8e6f60;
}
.exam-overview-list {
  padding: 14px;
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(320px, 1fr));
  gap: 12px;
}
.exam-overview-list article {
  min-width: 0;
  display: grid;
  grid-template-columns: 88px minmax(0, 1fr);
  border: 1px solid #eadbd2;
  border-left: 4px solid #b65b32;
  background: var(--surface);
}
.exam-date {
  padding: 13px 10px;
  display: grid;
  align-content: start;
  gap: 4px;
  border-right: 1px solid #efe3dc;
  background: #fff7f2;
  text-align: center;
}
.exam-date strong {
  color: #8c4022;
  font-size: 14px;
}
.exam-date span {
  color: #76594b;
  font-size: 12px;
}
.exam-date small {
  color: #9a7a6b;
  font-size: 11px;
}
.exam-summary {
  min-width: 0;
  padding: 12px 14px;
  display: grid;
  gap: 5px;
}
.exam-summary > span {
  overflow: hidden;
  color: #a0502d;
  font:
    700 10px/1.4 Consolas,
    monospace;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.exam-summary > strong {
  color: #533225;
  font-size: 15px;
}
.exam-summary p {
  margin: 0;
  color: #6e584e;
  font-size: 12px;
}
.exam-summary small {
  color: #8a7469;
  font-size: 11px;
  line-height: 1.5;
}
.experiment-overview {
  border-color: #cfe4df;
  background: #f8fcfb;
}
.experiment-overview > header {
  border-bottom-color: #d8ebe7;
  background: #eff9f6;
}
.experiment-overview > header span {
  color: #168276;
}
.experiment-overview > header strong {
  color: #174f49;
}
.experiment-overview > header small {
  color: #63827d;
}
.experiment-overview .exam-overview-list article {
  border-color: #d5e8e4;
  border-left-color: #168276;
}
.experiment-overview .exam-date {
  border-right-color: #dbece8;
  background: #f0faf7;
}
.experiment-overview .exam-date strong {
  color: #176b62;
}
.experiment-overview .exam-date span {
  color: #4c706b;
}
.experiment-overview .exam-date small {
  color: #718d88;
}
.experiment-overview .exam-summary > span {
  color: #168276;
}
.experiment-overview .exam-summary > strong {
  color: #174f49;
}
.experiment-overview .exam-summary p {
  color: #506f6a;
}
.experiment-overview .exam-summary small {
  color: #6c8581;
}
.day-view {
  border: 1px solid var(--line);
}
.day-view > header {
  padding: 14px 16px;
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  background: #173e72;
  color: #fff;
}
.day-view > header > div {
  display: grid;
  gap: 3px;
}
.day-view > header strong {
  font-size: 18px;
}
.day-view > header small {
  color: #bed1e4;
  font-size: 11px;
}
.day-view > header span {
  color: #dce8f3;
  font-size: 12px;
}
.day-grid {
  display: grid;
  grid-template-columns: 120px minmax(0, 1fr);
  position: relative;
}
.day-period-label {
  z-index: 2;
  grid-column: 1;
  padding: 12px;
  display: grid;
  place-content: center;
  gap: 4px;
  border-top: 1px solid #e1e7eb;
  text-align: center;
  background: #f2f5f7;
  color: #43586a;
}
.day-period-label span {
  color: #7b8b98;
  font-size: 11px;
}
.day-grid-cell {
  border-top: 1px solid #e1e7eb;
  background: var(--surface);
}
.day-course-block {
  z-index: 3;
  margin: 4px;
  padding: 10px 12px;
  overflow: hidden;
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  gap: 4px;
  border-left: 4px solid #176b87;
  background: #e9f3f5;
  color: #395d6c;
  box-shadow: 0 2px 5px rgba(23, 50, 77, 0.08);
}
.day-course-block strong {
  color: #123a4b;
}
.day-course-block span,
.day-course-block small {
  font-size: 11px;
}
.day-course-block small {
  margin-top: auto;
  color: #5f7885;
}
.day-no-courses {
  z-index: 3;
  grid-column: 2;
  grid-row: 1;
  align-self: center;
  justify-self: center;
  color: #9aa7b1;
  font-size: 12px;
}
@media (max-width: 1100px) {
  .resource-filter-panel {
    grid-template-columns: 1fr;
  }
  .hierarchy-filters {
    grid-template-columns: repeat(2, minmax(150px, 1fr));
  }
  .resource-filter-panel > small {
    white-space: normal;
  }
}
@media (max-width: 760px) {
  .public-timetable {
    padding: 0 14px 24px;
  }
  .timetable-heading,
  .sheet-meta {
    align-items: stretch;
    flex-direction: column;
  }
  .timetable-filters {
    flex-direction: column;
  }
  .timetable-filters .el-select {
    width: 100%;
  }
  .hierarchy-filters,
  .hierarchy-filters.compact {
    grid-template-columns: 1fr;
  }
  .timetable-toolbar {
    align-items: stretch;
    flex-direction: column;
  }
  .timetable-toolbar > div {
    flex-wrap: wrap;
  }
  .timetable-toolbar .week-switcher {
    width: 100%;
    padding-left: 0;
  }
  .timetable-toolbar .week-switcher .el-select {
    min-width: 190px;
    flex: 1;
  }
  :global(.calendar-subscription-dialog) {
    margin-top: 4vh;
  }
  .calendar-status {
    grid-template-columns: 1fr;
    gap: 7px;
  }
  .calendar-actions,
  .calendar-security-actions {
    display: grid;
    grid-template-columns: 1fr;
  }
  .calendar-actions .el-button,
  .calendar-security-actions .el-button {
    width: 100%;
    margin-left: 0;
  }
  .timetable-sheet {
    padding: 12px;
  }
  .view-context,
  .day-view > header {
    align-items: flex-start;
    flex-direction: column;
    gap: 5px;
  }
  .exam-overview > header {
    align-items: flex-start;
    flex-direction: column;
  }
  .exam-overview-list {
    grid-template-columns: 1fr;
  }
  .exam-overview-list article {
    grid-template-columns: 78px minmax(0, 1fr);
  }
  .day-grid {
    grid-template-columns: 90px minmax(0, 1fr);
  }
}
</style>
