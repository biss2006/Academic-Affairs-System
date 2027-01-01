import { useExamPlanSelection } from "./useExamPlanSelection"
import ExamRosterDrawer from "../components/ExamRosterDrawer.vue"
import ExamSignInExport from "../components/ExamSignInExport.vue"
import { useExamDisplay } from "../../../utils/examDisplay"
import { useI18n } from "vue-i18n"
import { computed, onBeforeUnmount, onMounted, reactive, ref } from "vue"
import http, { apiErrorMessage } from "../../../api/http"
import { useExamArrangementPolling } from "../../../utils/examArrangementPolling"
import { useAuthStore } from "../../../stores/auth"
import ExamPlanDialog from "../components/ExamPlanDialog.vue"
import { loadExamResources } from "../examResources"
import type { Invigilator } from "../composables/useInvigilators"
import ExamSessionDialog from "../components/ExamSessionDialog.vue"

export function useExamsPage() {
  const { t } = useI18n();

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
  const buildings = ref<any[]>([]);
  const timeSlots = ref<any[]>([]);
  const { timeText, dateOnlyText, periodLabel } = useExamDisplay(timeSlots);
  const loading = ref(false);
  const arrangeLoading = ref(false);
  const { arrangementJob, arrangementJobRunning, arrangementProgress,
    stopArrangementPolling, scheduleArrangementPoll, restoreArrangementJob } = useExamArrangementPolling({
    endpoint: "/exams",
    currentPlanId: () => selected.value?.id,
    onSuccess: async () => { selectedSessionIds.value = []; await reloadSelectedPlan(); },
    onTerminal: (job) => {
      if (job.status === "Succeeded") ElMessage.success(job.resultMessage || t("examsScript.examSchedulingCompleted"));
      else ElMessage.error(job.errorMessage || t("examsScript.examSchedulingFailed"));
    },
  });
  const signInExport = ref<InstanceType<typeof ExamSignInExport>>();
  const removeLoading = ref(false);
  const deletePlanLoading = ref(false);
  const planEditor = ref<InstanceType<typeof ExamPlanDialog>>();
  const sessionEditor = ref<InstanceType<typeof ExamSessionDialog>>();
  const teachers = ref<Invigilator[]>([]);
  const roster = ref<InstanceType<typeof ExamRosterDrawer>>();
  const { beginList, beginSelection, captureSelection, loadPlanResources, selectedSessionIds, clearSessionSelection, toggleSessionSelection } =
    useExamPlanSelection("/exams");
  const sessionFilter = reactive({ keyword: "", allocation: "" });
  const statusLabels = computed<Record<string, string>>(() => ({
    Draft: t("examsScript.draft"),
    Published: t("examsScript.published"),
    Archived: t("examsScript.archived"),
  }));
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

  async function load() {
    loading.value = true;
    try {
      if (!isManager.value) {
        personal.value = (await http.get("/exams/my-schedule")).data;
        return;
      }
      const current = beginList();
      const response = await http.get("/exams/plans");
      if (!current()) return;
      plans.value = response.data;
      const plan =
        plans.value.find((x) => x.id === selected.value?.id) ??
        plans.value.find((x) => x.termIsCurrent) ??
        plans.value[0];
      if (plan) await selectPlan(plan.id);
      else {
        beginSelection();
        stopArrangementPolling();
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
    const current = beginSelection();
    stopArrangementPolling();
    arrangementJob.value = null;
    selected.value = null;
    clearSessionSelection();
    tasks.value = [];
    timeSlots.value = [];
    try {
      sessionPage.value = 1;
      await loadSelectedPlan(id, current);
      if (!current()) return;
      const [resources] = await Promise.all([
        loadPlanResources(selected.value.academicTermId),
        restoreArrangementJob(id),
      ]);
      if (!current()) return;
      tasks.value = resources.tasks;
      timeSlots.value = resources.timeSlots;
    } catch (error) {
      if (current()) ElMessage.error(apiErrorMessage(error));
    }
  }
  let detailVersion = 0;
  let activePlan = () => false;
  async function loadSelectedPlan(id: string, current = activePlan) {
    activePlan = current;
    const detail = ++detailVersion;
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
      if (!current() || detail !== detailVersion) return;
      selected.value = data;
      sessionPage.value = data.sessionPage;
      sessionPageSize.value = data.sessionPageSize;
      sessionTotal.value = data.filteredSessionCount;
      planSessionTotal.value = data.totalSessionCount;
      const planSummary = plans.value.find((plan: any) => plan.id === data.id);
      if (planSummary) planSummary.sessionCount = data.totalSessionCount;
    } finally {
      if (detail === detailVersion) sessionLoading.value = false;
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
  async function autoArrange(mode: "rooms" | "invigilators" | "all") {
    const current = captureSelection();
    const planId = selected.value?.id;
    if (!planId) return;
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
      if (!current()) return;
      arrangeLoading.value = true;
      const res = await http.post(
        `/exams/plans/${planId}/auto-arrange`,
        {
          sessionIds: selectedSessionIds.value,
          assignClassrooms: mode !== "invigilators",
          assignInvigilators: mode !== "rooms",
        },
      );
      if (!current()) return;
      arrangementJob.value = {
        id: res.data.jobId,
        planId,
        status: res.data.status,
        currentStep: t("examsScript.waitingForBackgroundScheduling"),
      };
      ElMessage.success(res.data.message);
      scheduleArrangementPoll(true);
    } catch (error: any) {
      if (current() && error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    } finally {
      arrangeLoading.value = false;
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
  onMounted(async () => {
    try {
      if (isManager.value) {
        const resources = await loadExamResources();
        terms.value = resources.terms;
        rooms.value = resources.rooms;
        teachers.value = resources.teachers;
        buildings.value = resources.buildings;
      }
      await load();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  });
  onBeforeUnmount(() => {
    stopArrangementPolling();
  });

  return {
    t, isManager, isTeacher, plans, selected, sessionPage, sessionPageSize, sessionTotal,
    planSessionTotal, sessionLoading, personal, terms, tasks, rooms, buildings, timeSlots, timeText,
    dateOnlyText, periodLabel, loading, arrangeLoading, arrangementJob, arrangementJobRunning,
    arrangementProgress, signInExport, removeLoading, deletePlanLoading, planEditor, sessionEditor,
    teachers, roster, selectedSessionIds, sessionFilter, statusLabels, filteredSessions,
    sessionRooms, hasRoomAssignment, sessionInvigilatorNames, load, selectPlan, reloadSelectedPlan,
    applySessionFilters, changeSessionPage, changeSessionPageSize, removeSession,
    removeSelectedSessions, selectFilteredSessions, clearSessionSelection, toggleSessionSelection,
    autoArrange, publishPlan, deleteDraftPlan,
  }
}
