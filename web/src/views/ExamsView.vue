<script setup lang="ts">
import { getDisplayLocale } from "../i18n";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onBeforeUnmount, onMounted, reactive, ref } from "vue";
import {
  Delete,
  Download,
  Plus,
  Promotion,
  Refresh,
  UserFilled,
  Setting,
} from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../api/http";
import { downloadApiFile } from "../api/excel";
import { useAuthStore } from "../stores/auth";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from "../utils/academicTerms";

const auth = useAuthStore();
const isManager = computed(
  () =>
    auth.user?.roles.some((r) => ["SuperAdmin", "AcademicAdmin"].includes(r)) ??
    false,
);
const isTeacher = computed(
  () => auth.user?.roles.includes("Teacher") && !isManager.value,
);
const plans = ref<any[]>([]);
const selected = ref<any | null>(null);
const sessionPage = ref(1);
const sessionPageSize = ref(20);
const sessionTotal = ref(0);
const planSessionTotal = ref(0);
const sessionLoading = ref(false);
const personal = ref<any[]>([]);
const terms = ref<any[]>([]);
const tasks = ref<any[]>([]);
const rooms = ref<any[]>([]);
const teachers = ref<any[]>([]);
const teacherOptionsLoading = ref(false);
let teacherOptionsRequestId = 0;
const buildings = ref<any[]>([]);
const timeSlots = ref<any[]>([]);
const loading = ref(false);
const arrangeLoading = ref(false);
const arrangementJob = ref<any | null>(null);
let arrangementPollTimer: ReturnType<typeof setTimeout> | null = null;
const arrangementJobRunning = computed(() =>
  ["Queued", "Running"].includes(arrangementJob.value?.status),
);
const arrangementProgress = computed(() =>
  arrangementJob.value?.status === "Queued"
    ? 10
    : arrangementJob.value?.status === "Running"
      ? 60
      : arrangementJob.value?.status === "Succeeded"
        ? 100
        : 0,
);
const exportLoading = ref(false);
const exportJob = ref<any | null>(null);
const exportDialog = ref(false);
const exportForm = reactive({
  dateRange: [] as string[],
  buildingId: "",
  classroomId: "",
  keyword: "",
});
let exportPollTimer: ReturnType<typeof setTimeout> | null = null;
const exportJobRunning = computed(() =>
  ["Queued", "Running"].includes(exportJob.value?.status),
);
const exportClassrooms = computed(() =>
  rooms.value.filter(
    (room: any) =>
      !exportForm.buildingId || room.buildingId === exportForm.buildingId,
  ),
);
const removeLoading = ref(false);
const deletePlanLoading = ref(false);
const planDialog = ref(false);
const sessionDialog = ref(false);
const editingSession = ref<any | null>(null);
const rosterDrawer = ref(false);
const roster = ref<any | null>(null);
const selectedTaskIds = ref<string[]>([]);
const selectedSessionIds = ref<string[]>([]);
const planForm = reactive<Record<string, any>>({});
const sessionForm = reactive<Record<string, any>>({});
const taskFilter = reactive({ keyword: "", collegeId: "", courseNature: "" });
const sessionFilter = reactive({ keyword: "", allocation: "" });
const statusLabels = computed<Record<string, string>>(() => ({
  Draft: t("examsScript.draft"),
  Published: t("examsScript.published"),
  Archived: t("examsScript.archived"),
}));
const courseNatureLabels = computed<Record<string, string>>(() => ({
  GeneralRequired: t("examsScript.generalRequired"),
  GeneralElective: t("examsScript.generalElective"),
  MajorRequired: t("examsScript.majorRequired"),
  MajorElective: t("examsScript.majorElective"),
  Practice: t("examsScript.practicalCourse"),
}));
const taskColleges = computed(() => {
  const values = new Map<string, string>();
  tasks.value.forEach((task: any) =>
    values.set(task.collegeId, task.collegeName),
  );
  return Array.from(values, ([id, name]) => ({ id, name }));
});
const filteredTasks = computed(() => {
  const keyword = taskFilter.keyword.trim().toLowerCase();
  const arrangedIds = new Set<string>(
    selected.value?.scheduledTeachingTaskIds ?? [],
  );
  if (editingSession.value?.teachingTaskId) {
    arrangedIds.delete(editingSession.value.teachingTaskId);
  }
  return tasks.value.filter((task: any) => {
    if (arrangedIds.has(task.id)) return false;
    if (taskFilter.collegeId && task.collegeId !== taskFilter.collegeId)
      return false;
    if (
      taskFilter.courseNature &&
      task.courseNature !== taskFilter.courseNature
    )
      return false;
    if (!keyword) return true;
    return [
      task.taskNumber,
      task.courseCode,
      task.courseName,
      task.name,
      ...(task.teacherNames ?? []),
      ...(task.classNames ?? []),
    ].some((value: any) =>
      String(value ?? "")
        .toLowerCase()
        .includes(keyword),
    );
  });
});
const filteredSessions = computed(() => selected.value?.sessions ?? []);

function sessionRooms(session: any) {
  return session.examRooms ?? [];
}
function hasRoomAssignment(session: any) {
  return sessionRooms(session).length > 0 || Boolean(session.classroomId);
}
function sessionInvigilatorNames(session: any) {
  const roomAssignments = sessionRooms(session);
  const names =
    roomAssignments.length > 0
      ? roomAssignments.flatMap((room: any) => room.invigilatorNames)
      : session.invigilatorNames;
  return Array.from(new Set(names));
}

function timeText(startsAt: string) {
  return new Date(startsAt).toLocaleTimeString(getDisplayLocale(), {
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  });
}
function dateOnlyText(value: string) {
  if (!value) return "";
  return new Intl.DateTimeFormat(getDisplayLocale(), {
    month: "2-digit",
    day: "2-digit",
    weekday: "short",
  }).format(new Date(value));
}
function periodLabel(session: any) {
  const end = session.startPeriod + session.periodCount - 1;
  const startSlot = timeSlots.value.find(
    (s: any) => s.periodNumber === session.startPeriod,
  );
  const endSlot = timeSlots.value.find((s: any) => s.periodNumber === end);
  const timeRange =
    startSlot && endSlot ? `${startSlot.startsAt}—${endSlot.endsAt}` : "";
  return t("examsScript.periodRange", {
    start: session.startPeriod,
    end,
    time: timeRange ? " · " + timeRange : "",
  });
}

async function load() {
  loading.value = true;
  try {
    if (!isManager.value) {
      personal.value = (await http.get("/exams/my-schedule")).data;
      return;
    }
    plans.value = (await http.get("/exams/plans")).data;
    const plan =
      plans.value.find((x) => x.id === selected.value?.id) ??
      plans.value.find((x) => x.termIsCurrent) ??
      plans.value[0];
    if (plan) await selectPlan(plan.id);
    else {
      selected.value = null;
      selectedSessionIds.value = [];
      sessionPage.value = 1;
      sessionTotal.value = 0;
      planSessionTotal.value = 0;
      tasks.value = [];
      timeSlots.value = [];
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    loading.value = false;
  }
}
async function selectPlan(id: string) {
  stopArrangementPolling();
  stopExportPolling();
  exportJob.value = null;
  sessionPage.value = 1;
  selectedSessionIds.value = [];
  await loadSelectedPlan(id);
  await Promise.all([
    loadPlanResources(selected.value.academicTermId),
    restoreArrangementJob(id),
  ]);
}
async function loadSelectedPlan(id: string) {
  sessionLoading.value = true;
  try {
    const { data } = await http.get(`/exams/plans/${id}`, {
      params: {
        page: sessionPage.value,
        pageSize: sessionPageSize.value,
        keyword: sessionFilter.keyword.trim() || undefined,
        allocation: sessionFilter.allocation || undefined,
      },
    });
    selected.value = data;
    sessionPage.value = data.sessionPage;
    sessionPageSize.value = data.sessionPageSize;
    sessionTotal.value = data.filteredSessionCount;
    planSessionTotal.value = data.totalSessionCount;
    const planSummary = plans.value.find((plan: any) => plan.id === data.id);
    if (planSummary) planSummary.sessionCount = data.totalSessionCount;
  } finally {
    sessionLoading.value = false;
  }
}
async function reloadSelectedPlan() {
  if (!selected.value) return;
  await loadSelectedPlan(selected.value.id);
}
async function applySessionFilters() {
  if (!selected.value) return;
  sessionPage.value = 1;
  try {
    await reloadSelectedPlan();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}
async function changeSessionPage(page: number) {
  sessionPage.value = page;
  try {
    await reloadSelectedPlan();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}
async function changeSessionPageSize(pageSize: number) {
  sessionPageSize.value = pageSize;
  sessionPage.value = 1;
  try {
    await reloadSelectedPlan();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}
async function loadPlanResources(academicTermId: string) {
  const [taskRes, slotRes] = await Promise.all([
    http.get("/teaching-tasks/options", {
      params: { academicTermId, status: "Published" },
    }),
    http.get("/exams/time-slots-for-term", { params: { academicTermId } }),
  ]);
  tasks.value = taskRes.data;
  timeSlots.value = slotRes.data;
}
function openPlan() {
  Object.assign(planForm, {
    academicTermId: defaultAcademicTermId(terms.value),
    name: "",
    notes: "",
  });
  planDialog.value = true;
}
async function savePlan() {
  try {
    await http.post("/exams/plans", planForm);
    planDialog.value = false;
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}
async function openSession(existing?: any) {
  if (existing && sessionRooms(existing).length > 0) {
    try {
      await ElMessageBox.confirm(
        t(
          "examsScript.changingTheCourseOrExamTimeClearsTheRelatedMixedRoomsAndSeatsRunRoomAssignmentAgain",
        ),
        t("examsScript.editMixedExamSession"),
        {
          type: "warning",
          confirmButtonText: t("examsScript.continueEditing"),
        },
      );
    } catch {
      return;
    }
  }
  editingSession.value = existing ?? null;
  selectedTaskIds.value = existing ? [existing.teachingTaskId] : [];
  Object.assign(taskFilter, { keyword: "", collegeId: "", courseNature: "" });
  const firstSlot = timeSlots.value[0];
  Object.assign(sessionForm, {
    teachingTaskId: existing?.teachingTaskId ?? undefined,
    classroomId: existing?.classroomId ?? undefined,
    examDate: existing?.examDate ?? "",
    startPeriod: existing?.startPeriod ?? firstSlot?.periodNumber ?? 1,
    periodCount: existing?.periodCount ?? 2,
    requiredBuildingId: existing?.requiredBuildingId ?? undefined,
    requiredBuildingIds: parseBuildingIds(existing?.requiredBuildingIds),
    requiredInvigilatorCount: existing?.requiredInvigilatorCount ?? 2,
    invigilatorIds: existing?.invigilatorIds ?? [],
    notes: existing?.notes ?? "",
  });
  if (existing?.invigilatorIds?.length) {
    const selected = existing.invigilatorIds.map(
      (id: string, index: number) => ({
        id,
        teacherNumber: "",
        name:
          existing.invigilatorNames?.[index] ??
          t("examsScript.selectedInstructor"),
      }),
    );
    teachers.value = [
      ...selected,
      ...teachers.value.filter(
        (item: any) => !existing.invigilatorIds.includes(item.id),
      ),
    ];
  }
  sessionDialog.value = true;
}

async function searchTeacherOptions(keyword = "") {
  const requestId = ++teacherOptionsRequestId;
  teacherOptionsLoading.value = true;
  try {
    const { data } = await http.get("/personnel/teachers", {
      params: {
        page: 1,
        pageSize: 50,
        teacherStatus: "Active",
        keyword: keyword.trim() || undefined,
      },
    });
    if (requestId !== teacherOptionsRequestId) return;
    const selectedIds = new Set(sessionForm.invigilatorIds ?? []);
    const selected = teachers.value.filter((item: any) =>
      selectedIds.has(item.id),
    );
    teachers.value = [
      ...selected,
      ...data.items.filter((item: any) => !selectedIds.has(item.id)),
    ];
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    if (requestId === teacherOptionsRequestId)
      teacherOptionsLoading.value = false;
  }
}
function teacherOptionLabel(teacher: any) {
  return teacher.teacherNumber
    ? `${teacher.teacherNumber} · ${teacher.name}`
    : teacher.name;
}
async function saveSession() {
  try {
    const payload = { ...sessionForm };
    if (editingSession.value) {
      await http.put(
        `/exams/plans/${selected.value.id}/sessions/${editingSession.value.id}`,
        payload,
      );
    } else {
      if (selectedTaskIds.value.length === 0) {
        ElMessage.warning(t("examsScript.selectAtLeastOneTeachingClass"));
        return;
      }
      const res = await http.post(
        `/exams/plans/${selected.value.id}/sessions/batch`,
        {
          teachingTaskIds: selectedTaskIds.value,
          examDate: payload.examDate,
          startPeriod: payload.startPeriod,
          periodCount: payload.periodCount,
          requiredBuildingId: payload.requiredBuildingId,
          requiredBuildingIds: payload.requiredBuildingIds,
          requiredInvigilatorCount: payload.requiredInvigilatorCount,
          notes: payload.notes,
        },
      );
      ElMessage.success(
        t("examsScript.createdExams", { count: res.data.createdCount }),
      );
    }
    sessionDialog.value = false;
    editingSession.value = null;
    await reloadSelectedPlan();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}
async function removeSession(row: any) {
  try {
    await ElMessageBox.confirm(
      t("examsScript.removeExam", { name: row.courseName }),
      t("examsScript.removeSession"),
      { type: "warning" },
    );
    await http.delete(`/exams/plans/${selected.value.id}/sessions/${row.id}`);
    selectedSessionIds.value = selectedSessionIds.value.filter(
      (id) => id !== row.id,
    );
    await reloadSelectedPlan();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}
async function removeSelectedSessions() {
  if (!selected.value || selectedSessionIds.value.length === 0) return;
  const count = selectedSessionIds.value.length;
  if (count > 100) {
    ElMessage.warning(t("examsScript.selectAtMost100ExamSessionsPerRemoval"));
    return;
  }
  try {
    await ElMessageBox.confirm(
      t("examsScript.removeCount", { count }),
      t("examsScript.removeExamSessionsInBulk"),
      {
        type: "warning",
        confirmButtonText: t("examsScript.confirmRemoval"),
      },
    );
    removeLoading.value = true;
    const res = await http.post(
      `/exams/plans/${selected.value.id}/sessions/batch-remove`,
      { sessionIds: selectedSessionIds.value },
    );
    ElMessage.success(
      t("examsScript.removed", { count: res.data.removedCount }),
    );
    selectedSessionIds.value = [];
    await reloadSelectedPlan();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  } finally {
    removeLoading.value = false;
  }
}
function selectFilteredTasks() {
  selectedTaskIds.value = Array.from(
    new Set([
      ...selectedTaskIds.value,
      ...filteredTasks.value.map((task: any) => task.id),
    ]),
  ).slice(0, 100);
}
function clearFilteredTasks() {
  const visibleIds = new Set(filteredTasks.value.map((task: any) => task.id));
  selectedTaskIds.value = selectedTaskIds.value.filter(
    (id) => !visibleIds.has(id),
  );
}
function toggleTaskSelection(id: string, checked: boolean) {
  if (checked && selectedTaskIds.value.length >= 100) {
    ElMessage.warning(t("examsScript.selectAtMost100TeachingClasses"));
    return;
  }
  selectedTaskIds.value = checked
    ? Array.from(new Set([...selectedTaskIds.value, id]))
    : selectedTaskIds.value.filter((value) => value !== id);
}
function selectFilteredSessions() {
  const selectedIds = Array.from(
    new Set([
      ...selectedSessionIds.value,
      ...filteredSessions.value.map((session: any) => session.id),
    ]),
  );
  if (selectedIds.length > 100) {
    ElMessage.warning(t("examsScript.selectAtMost100ExamSessions"));
  }
  selectedSessionIds.value = selectedIds.slice(0, 100);
}
function clearSessionSelection() {
  selectedSessionIds.value = [];
}
function toggleSessionSelection(id: string, checked: boolean) {
  selectedSessionIds.value = checked
    ? Array.from(new Set([...selectedSessionIds.value, id]))
    : selectedSessionIds.value.filter((value) => value !== id);
}
async function autoArrange(mode: "rooms" | "invigilators" | "all") {
  try {
    const target = selectedSessionIds.value.length
      ? t("examsScript.selected", { count: selectedSessionIds.value.length })
      : t("examsScript.allSessionsInThisPlan");
    const action =
      mode === "rooms"
        ? t("examsScript.assignExamRooms")
        : mode === "invigilators"
          ? t("examsScript.assignInvigilators")
          : t("examsScript.assignRoomsAndInvigilators");
    const arrangementNotice =
      mode === "invigilators"
        ? t("examsScript.existingRoomsAndSeatsWillRemainUnchanged")
        : t(
            "examsScript.theSystemWillFormMixedGroupsForTheSameCourseAndTimeAndRebuildTheirRoomsAndSeats",
          );
    await ElMessageBox.confirm(
      t("examsScript.assignExam", {
        target,
        action,
        notice: arrangementNotice,
      }),
      t("examsScript.assignTitle", { action }),
      { type: "info", confirmButtonText: t("examsScript.startAssignment") },
    );
    arrangeLoading.value = true;
    const res = await http.post(
      `/exams/plans/${selected.value.id}/auto-arrange`,
      {
        sessionIds: selectedSessionIds.value,
        assignClassrooms: mode !== "invigilators",
        assignInvigilators: mode !== "rooms",
      },
    );
    arrangementJob.value = {
      id: res.data.jobId,
      planId: selected.value.id,
      status: res.data.status,
      currentStep: t("examsScript.waitingForBackgroundScheduling"),
    };
    ElMessage.success(res.data.message);
    scheduleArrangementPoll(true);
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  } finally {
    arrangeLoading.value = false;
  }
}
async function restoreArrangementJob(planId: string) {
  try {
    const res = await http.get(`/exams/plans/${planId}/arrangement-job`);
    if (
      res.status === 204 ||
      !res.data ||
      !["Queued", "Running"].includes(res.data.status)
    ) {
      arrangementJob.value = null;
      return;
    }
    arrangementJob.value = res.data;
    scheduleArrangementPoll(false);
  } catch {
    arrangementJob.value = null;
  }
}
function scheduleArrangementPoll(notifyTerminal: boolean) {
  stopArrangementPolling();
  arrangementPollTimer = setTimeout(
    () => pollArrangementJob(notifyTerminal),
    1500,
  );
}
async function pollArrangementJob(notifyTerminal: boolean) {
  if (!arrangementJob.value?.id) return;
  const jobId = arrangementJob.value.id;
  const planId = selected.value?.id;
  try {
    const { data: job } = await http.get(`/exams/arrangement-jobs/${jobId}`);
    if (selected.value?.id !== planId || arrangementJob.value?.id !== jobId)
      return;
    arrangementJob.value = job;
    if (["Queued", "Running"].includes(job.status)) {
      scheduleArrangementPoll(notifyTerminal);
      return;
    }
    stopArrangementPolling();
    if (job.status === "Succeeded") {
      selectedSessionIds.value = [];
      await reloadSelectedPlan();
      if (notifyTerminal)
        ElMessage.success(
          job.resultMessage || t("examsScript.examSchedulingCompleted"),
        );
    } else if (notifyTerminal) {
      ElMessage.error(
        job.errorMessage || t("examsScript.examSchedulingFailed"),
      );
    }
  } catch {
    if (selected.value?.id === planId && arrangementJob.value?.id === jobId) {
      scheduleArrangementPoll(notifyTerminal);
    }
  }
}
function stopArrangementPolling() {
  if (arrangementPollTimer) {
    clearTimeout(arrangementPollTimer);
    arrangementPollTimer = null;
  }
}
async function publishPlan() {
  try {
    await ElMessageBox.confirm(
      t("examsScript.publishingLocksExamTimesRoomsAndInvigilatorAssignments"),
      t("examsScript.publishExamPlan"),
      {
        type: "warning",
        confirmButtonText: t("examsScript.confirmPublication"),
      },
    );
    await http.post(`/exams/plans/${selected.value.id}/publish`);
    await load();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}
async function deleteDraftPlan() {
  if (!selected.value || selected.value.status !== "Draft") return;
  try {
    await ElMessageBox.confirm(
      t("examsScript.deletePlan", {
        name: selected.value.name,
        count: planSessionTotal.value,
      }),
      t("examsScript.deleteExamPlan"),
      {
        type: "warning",
        confirmButtonText: t("examsScript.deleteDraft"),
      },
    );
    deletePlanLoading.value = true;
    await http.delete(`/exams/plans/${selected.value.id}`);
    ElMessage.success(t("examsScript.draftExamPlanDeleted"));
    selected.value = null;
    selectedSessionIds.value = [];
    await load();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  } finally {
    deletePlanLoading.value = false;
  }
}
function openExportDialog() {
  Object.assign(exportForm, {
    dateRange: [],
    buildingId: "",
    classroomId: "",
    keyword: "",
  });
  exportDialog.value = true;
}
function changeExportBuilding() {
  if (
    !exportClassrooms.value.some(
      (room: any) => room.id === exportForm.classroomId,
    )
  ) {
    exportForm.classroomId = "";
  }
}
async function exportSignInSheets() {
  if (!selected.value) return;
  exportLoading.value = true;
  try {
    const res = await http.post(
      `/exams/plans/${selected.value.id}/sign-in-export`,
      {
        startDate: exportForm.dateRange?.[0] || undefined,
        endDate: exportForm.dateRange?.[1] || undefined,
        buildingId: exportForm.buildingId || undefined,
        classroomId: exportForm.classroomId || undefined,
        keyword: exportForm.keyword.trim() || undefined,
      },
    );
    exportJob.value = {
      id: res.data.jobId,
      planId: selected.value.id,
      status: res.data.status,
      currentStep: t("examsScript.waitingForBackgroundGeneration"),
    };
    exportDialog.value = false;
    ElMessage.success(res.data.message);
    scheduleExportPoll(true);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    exportLoading.value = false;
  }
}
function scheduleExportPoll(notifyTerminal: boolean) {
  stopExportPolling();
  exportPollTimer = setTimeout(() => pollExportJob(notifyTerminal), 2000);
}
async function pollExportJob(notifyTerminal: boolean) {
  if (!exportJob.value?.id) return;
  const jobId = exportJob.value.id;
  const planId = selected.value?.id;
  try {
    const { data: job } = await http.get(`/exams/sign-in-exports/${jobId}`);
    if (selected.value?.id !== planId || exportJob.value?.id !== jobId) return;
    exportJob.value = job;
    if (["Queued", "Running"].includes(job.status)) {
      scheduleExportPoll(notifyTerminal);
      return;
    }
    stopExportPolling();
    if (job.status === "Succeeded") {
      await downloadApiFile(
        `/exams/sign-in-exports/${jobId}/download`,
        job.fileName || t("examsScript.signFile"),
      );
      if (notifyTerminal)
        ElMessage.success(t("examsScript.examRoomSignInSheetsExported"));
    } else if (notifyTerminal) {
      ElMessage.error(
        job.errorMessage || t("examsScript.examRoomSignInSheetExportFailed"),
      );
    }
  } catch {
    if (selected.value?.id === planId && exportJob.value?.id === jobId) {
      scheduleExportPoll(notifyTerminal);
    }
  }
}
function stopExportPolling() {
  if (exportPollTimer) {
    clearTimeout(exportPollTimer);
    exportPollTimer = null;
  }
}
async function showRoster(row: any) {
  try {
    roster.value = (await http.get(`/exams/sessions/${row.id}/roster`)).data;
    rosterDrawer.value = true;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}
function periodOptions() {
  const max =
    timeSlots.value.length > 0
      ? timeSlots.value[timeSlots.value.length - 1].periodNumber
      : 12;
  return Array.from({ length: max }, (_, i) => ({
    value: i + 1,
    label: t("examsScript.period", { number: i + 1 }),
  }));
}
function periodCountOptions() {
  return [1, 2, 3, 4].map((n) => ({
    value: n,
    label: t("examsScript.subperiod", { number: n }),
  }));
}
function classroomLabel(room: any) {
  return t("examsScript.room", {
    name: room.name,
    capacity: room.capacity,
    building: room.buildingName,
  });
}
function filteredRooms() {
  if (
    !sessionForm.requiredBuildingIds ||
    sessionForm.requiredBuildingIds.length === 0
  )
    return rooms.value;
  return rooms.value.filter((r: any) =>
    sessionForm.requiredBuildingIds.includes(r.buildingId),
  );
}
function parseBuildingIds(raw: string | undefined | null): string[] {
  if (!raw) return [];
  try {
    return JSON.parse(raw);
  } catch {
    return [];
  }
}

onMounted(async () => {
  try {
    if (isManager.value) {
      const [termRes, roomRes, teacherRes, buildingRes] = await Promise.all([
        http.get("/base-data/terms"),
        http.get("/base-data/classrooms"),
        http.get("/personnel/teachers", {
          params: { page: 1, pageSize: 50, teacherStatus: "Active" },
        }),
        http.get("/base-data/buildings"),
      ]);
      terms.value = termRes.data;
      rooms.value = roomRes.data;
      teachers.value = teacherRes.data.items;
      buildings.value = buildingRes.data;
    }
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
});
onBeforeUnmount(() => {
  stopArrangementPolling();
  stopExportPolling();
});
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
        @click="openPlan"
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
              :loading="exportLoading"
              :disabled="planSessionTotal === 0"
              @click="openExportDialog"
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
              @click="openSession()"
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
        <el-alert
          v-if="exportJob"
          :title="
            exportJob.status === 'Failed'
              ? t('examsTemplate.signInSheetExportFailed')
              : exportJob.status === 'Succeeded'
                ? t('examsTemplate.signInSheetExportCompleted')
                : t('examsTemplate.generatingExamSignInSheets')
          "
          :type="
            exportJob.status === 'Failed'
              ? 'error'
              : exportJob.status === 'Succeeded'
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
                exportJob.errorMessage ||
                exportJob.currentStep ||
                t("examsTemplate.waitingForTheBackgroundTask")
              }}
            </p>
            <el-progress
              v-if="exportJobRunning"
              :percentage="exportJob.status === 'Running' ? 60 : 10"
              :show-text="false"
              :stroke-width="6"
              :indeterminate="exportJob.status === 'Running'"
            />
          </template>
        </el-alert>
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
              <el-button link type="primary" @click="showRoster(session)">{{
                t("batchBusiness.candidateList")
              }}</el-button>
              <el-button
                v-if="selected.status === 'Draft'"
                link
                type="primary"
                @click="openSession(session)"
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
    <el-dialog
      v-model="exportDialog"
      :title="t('examsTemplate.exportExamSignInSheets')"
      width="680px"
    >
      <el-alert
        :title="
          t(
            'examsTemplate.combineFiltersToChooseRoomsWithNoFiltersAllSignInSheetsInTheCurrentPlanAreExported',
          )
        "
        type="info"
        :closable="false"
        show-icon
        style="margin-bottom: 18px"
      />
      <el-form label-position="top">
        <el-form-item :label="t('businessLabels.examDate')">
          <el-date-picker
            v-model="exportForm.dateRange"
            type="daterange"
            value-format="YYYY-MM-DD"
            :range-separator="t('examsTemplate.to')"
            :start-placeholder="t('businessLabels.startDate')"
            :end-placeholder="t('businessLabels.endDate')"
            clearable
          />
        </el-form-item>
        <div class="form-grid">
          <el-form-item :label="t('businessLabels.building')">
            <el-select
              v-model="exportForm.buildingId"
              clearable
              :placeholder="t('examsTemplate.allTeachingBuildings')"
              @change="changeExportBuilding"
            >
              <el-option
                v-for="x in buildings"
                :key="x.id"
                :label="x.name"
                :value="x.id"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('batchBusiness.examRoom')">
            <el-select
              v-model="exportForm.classroomId"
              clearable
              filterable
              :placeholder="t('examsTemplate.allExamRooms')"
            >
              <el-option
                v-for="x in exportClassrooms"
                :key="x.id"
                :label="`${x.buildingName} · ${x.name}`"
                :value="x.id"
              />
            </el-select>
          </el-form-item>
        </div>
        <el-form-item :label="t('examsTemplate.courseOrTeachingClass')">
          <el-input
            v-model="exportForm.keyword"
            clearable
            maxlength="100"
            :placeholder="
              t(
                'examsTemplate.enterCourseNameCourseNumberOrTeachingClassNumber',
              )
            "
            @keyup.enter="exportSignInSheets"
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="exportDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button
          type="primary"
          :loading="exportLoading"
          @click="exportSignInSheets"
        >
          {{ t("examsTemplate.startExport") }}
        </el-button>
      </template>
    </el-dialog>

    <el-dialog
      v-model="planDialog"
      :title="t('examsTemplate.newExamPlan')"
      width="600px"
    >
      <el-form label-position="top">
        <el-form-item :label="t('businessLabels.term')">
          <el-select v-model="planForm.academicTermId">
            <el-option
              v-for="x in terms"
              :key="x.id"
              :label="academicTermLabel(x)"
              :value="x.id"
              :class="academicTermOptionClass(x)"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('batchBusiness.planName')"
          ><el-input v-model="planForm.name" maxlength="120"
        /></el-form-item>
        <el-form-item :label="t('businessLabels.description')"
          ><el-input v-model="planForm.notes" type="textarea" maxlength="500"
        /></el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="planDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="primary" @click="savePlan">{{
          t("workflowBatch.saveDraft")
        }}</el-button>
      </template>
    </el-dialog>

    <!-- Session Dialog -->
    <el-dialog
      v-model="sessionDialog"
      :title="
        editingSession
          ? t('examsTemplate.editExamSession')
          : t('examsTemplate.scheduleExamSessionsInBulk')
      "
      width="960px"
      top="3vh"
    >
      <el-form label-position="top">
        <el-form-item
          v-if="editingSession"
          :label="t('batchBusiness.teachingClass')"
        >
          <el-select
            v-model="sessionForm.teachingTaskId"
            filterable
            :placeholder="t('batchBusiness.selectTeachingClass')"
          >
            <el-option
              v-for="x in tasks"
              :key="x.id"
              :label="`${x.taskNumber} · ${x.courseName}`"
              :value="x.id"
            />
          </el-select>
        </el-form-item>
        <template v-else>
          <div class="task-filter-grid">
            <el-input
              v-model="taskFilter.keyword"
              clearable
              :placeholder="
                t(
                  'batchBusiness.courseTeachingClassInstructorOrAdministrativeClass',
                )
              "
            />
            <el-select
              v-model="taskFilter.collegeId"
              clearable
              :placeholder="t('batchBusiness.allOfferingDepartments')"
            >
              <el-option
                v-for="x in taskColleges"
                :key="x.id"
                :label="x.name"
                :value="x.id"
              />
            </el-select>
            <el-select
              v-model="taskFilter.courseNature"
              clearable
              :placeholder="t('courses.allNatures')"
            >
              <el-option
                v-for="(label, value) in courseNatureLabels"
                :key="value"
                :label="label"
                :value="value"
              />
            </el-select>
          </div>
          <div class="task-selection-actions">
            <span>{{
              t("examsTemplate.availableAvailableSelectedSelected", {
                available: filteredTasks.length,
                selected: selectedTaskIds.length,
              })
            }}</span>
            <el-button link type="primary" @click="selectFilteredTasks">{{
              t("workflowBatch.selectAllFilteredResults")
            }}</el-button>
            <el-button link @click="clearFilteredTasks">{{
              t("workflowBatch.clearSelectionInFilteredResults")
            }}</el-button>
          </div>
          <el-table :data="filteredTasks" height="260" size="small">
            <el-table-column :label="t('batchBusiness.select')" width="64">
              <template #default="scope">
                <el-checkbox
                  :model-value="selectedTaskIds.includes(scope.row.id)"
                  @click.stop
                  @update:model-value="
                    toggleTaskSelection(scope.row.id, Boolean($event))
                  "
                />
              </template>
            </el-table-column>
            <el-table-column
              prop="taskNumber"
              :label="t('batchBusiness.teachingClassNumber')"
              width="130"
            />
            <el-table-column
              prop="courseName"
              :label="t('businessLabels.course')"
              min-width="150"
            />
            <el-table-column
              prop="collegeName"
              :label="t('batchBusiness.offeringDepartment')"
              min-width="130"
            />
            <el-table-column
              :label="t('batchBusiness.instructor')"
              min-width="120"
            >
              <template #default="scope">{{
                scope.row.teacherNames?.join(t("academicPlanning.separator")) ||
                t("examsTemplate.toBeAssigned2")
              }}</template>
            </el-table-column>
            <el-table-column
              :label="t('businessLabels.administrativeClass')"
              min-width="150"
            >
              <template #default="scope">{{
                scope.row.classNames?.join(t("academicPlanning.separator")) ||
                "-"
              }}</template>
            </el-table-column>
          </el-table>
        </template>
        <div class="form-grid">
          <el-form-item :label="t('businessLabels.examDate')">
            <el-date-picker
              v-model="sessionForm.examDate"
              type="date"
              value-format="YYYY-MM-DD"
              :placeholder="t('batchBusiness.selectDate')"
            />
          </el-form-item>
          <el-form-item :label="t('batchBusiness.startingPeriod')">
            <el-select v-model="sessionForm.startPeriod">
              <el-option
                v-for="opt in periodOptions()"
                :key="opt.value"
                :label="opt.label"
                :value="opt.value"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('batchBusiness.numberOfPeriods')">
            <el-select v-model="sessionForm.periodCount">
              <el-option
                v-for="opt in periodCountOptions()"
                :key="opt.value"
                :label="opt.label"
                :value="opt.value"
              />
            </el-select>
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item :label="t('batchBusiness.teachingBuildingRestriction')">
            <el-select
              v-model="sessionForm.requiredBuildingIds"
              multiple
              clearable
              :placeholder="t('batchBusiness.anyTeachingBuilding')"
            >
              <el-option
                v-for="x in buildings"
                :key="x.id"
                :label="x.name"
                :value="x.id"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('batchBusiness.invigilatorsRequired')">
            <el-input-number
              v-model="sessionForm.requiredInvigilatorCount"
              :min="1"
              :max="10"
            />
          </el-form-item>
        </div>
        <el-form-item
          v-if="editingSession"
          :label="t('batchBusiness.examRoomLeaveBlankForAutomaticAssignment')"
        >
          <el-select
            v-model="sessionForm.classroomId"
            clearable
            filterable
            :placeholder="t('batchBusiness.leaveBlankForAutomaticAssignment')"
          >
            <el-option
              v-for="x in filteredRooms()"
              :key="x.id"
              :label="classroomLabel(x)"
              :value="x.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item
          v-if="editingSession"
          :label="
            t('batchBusiness.invigilatorLeaveBlankForAutomaticAssignment')
          "
        >
          <el-select
            v-model="sessionForm.invigilatorIds"
            multiple
            filterable
            remote
            clearable
            :remote-method="searchTeacherOptions"
            :loading="teacherOptionsLoading"
            :placeholder="
              t(
                'batchBusiness.searchByEmployeeNumberOrNameLeaveBlankForAutomaticAssignment',
              )
            "
          >
            <el-option
              v-for="x in teachers"
              :key="x.id"
              :label="teacherOptionLabel(x)"
              :value="x.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('businessLabels.notes')">
          <el-input
            v-model="sessionForm.notes"
            maxlength="500"
            :placeholder="t('businessLabels.optional')"
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="sessionDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="primary" @click="saveSession">
          {{
            editingSession
              ? t("businessLabels.saveChanges")
              : t("examsTemplate.createCountSessions", {
                  count: selectedTaskIds.length,
                })
          }}
        </el-button>
      </template>
    </el-dialog>

    <!-- Roster Drawer -->
    <el-drawer
      v-model="rosterDrawer"
      :title="t('batchBusiness.candidateList')"
      size="560px"
    >
      <el-table v-if="roster" :data="roster.students">
        <el-table-column
          prop="buildingName"
          :label="t('businessLabels.building')"
          width="110"
        />
        <el-table-column
          prop="classroomName"
          :label="t('batchBusiness.examRoom')"
          width="90"
        />
        <el-table-column
          prop="seatNumber"
          :label="t('batchBusiness.seatNumber')"
          width="80"
        />
        <el-table-column
          prop="studentNumber"
          :label="t('businessLabels.studentNumber')"
          width="130"
        />
        <el-table-column
          prop="name"
          :label="t('businessLabels.name')"
          width="90"
        />
        <el-table-column
          prop="className"
          :label="t('businessLabels.administrativeClass')"
        />
      </el-table>
    </el-drawer>
  </div>
</template>

<style scoped>
.exam-actions {
  display: flex;
  gap: 8px;
  flex-wrap: wrap;
  justify-content: flex-end;
}
.exam-filter-bar,
.task-filter-grid,
.task-selection-actions {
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
.task-filter-grid {
  display: grid;
  grid-template-columns: minmax(240px, 1.5fr) minmax(160px, 1fr) minmax(
      160px,
      1fr
    );
  margin-bottom: 10px;
}
.task-selection-actions {
  justify-content: flex-end;
  margin-bottom: 8px;
}
.task-selection-actions span {
  margin-right: auto;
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
  .task-filter-grid {
    grid-template-columns: 1fr;
  }
  .task-selection-actions {
    align-items: flex-start;
    flex-direction: column;
  }
  .exam-pagination {
    justify-content: center;
  }
}
</style>
