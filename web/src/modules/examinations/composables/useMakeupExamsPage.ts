import { useExamPlanSelection } from "./useExamPlanSelection"
import ExamRosterDrawer from "../components/ExamRosterDrawer.vue"
import MakeupEnrollmentDialog from "../components/MakeupEnrollmentDialog.vue"
import MakeupScoreDialog from "../components/MakeupScoreDialog.vue"
import { useExamDisplay } from "../../../utils/examDisplay"
import { useI18n } from "vue-i18n"
import { computed, onBeforeUnmount, onMounted, reactive, ref, useTemplateRef } from "vue"
import http, { apiErrorMessage } from "../../../api/http"
import { useExamArrangementPolling } from "../../../utils/examArrangementPolling"
import { useAuthStore } from "../../../stores/auth"
import ExamPlanDialog from "../components/ExamPlanDialog.vue"
import { loadExamResources } from "../examResources"
import type { Invigilator } from "../composables/useInvigilators"
import ExamSessionDialog from "../components/ExamSessionDialog.vue"

export function useMakeupExamsPage() {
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
  const personal = ref<any[]>([]);
  const teachingSessions = ref<any[]>([]);
  const scoreEditor = useTemplateRef<InstanceType<typeof MakeupScoreDialog>>("scoreEditor");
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
    endpoint: "/makeup-exams",
    currentPlanId: () => selected.value?.id,
    onSuccess: async () => { const id = selected.value?.id; if (id) await selectPlan(id); },
    onTerminal: (job) => {
      if (job.status === "Succeeded") ElMessage.success(job.resultMessage || t("examsScript.makeupExamSchedulingCompleted"));
      else ElMessage.error(job.errorMessage || t("examsScript.makeupExamSchedulingFailed"));
    },
  });
  const planEditor = ref<InstanceType<typeof ExamPlanDialog>>();
  const sessionEditor = ref<InstanceType<typeof ExamSessionDialog>>();
  const teachers = ref<Invigilator[]>([]);
  const roster = ref<InstanceType<typeof ExamRosterDrawer>>();
  const enrollment = ref<InstanceType<typeof MakeupEnrollmentDialog>>();
  const { beginList, beginSelection, captureSelection, loadPlanResources, selectedSessionIds, clearSessionSelection, toggleSessionSelection } =
    useExamPlanSelection("/makeup-exams");
  const sessionFilter = reactive({ keyword: "", allocation: "" });
  const statusLabels = computed<Record<string, string>>(() => ({
    Draft: t("examsScript.draft"),
    Published: t("examsScript.published"),
    Archived: t("examsScript.archived"),
  }));
  const filteredSessions = computed(() => {
    const keyword = sessionFilter.keyword.trim().toLowerCase();
    return (selected.value?.sessions ?? []).filter((session: any) => {
      if (sessionFilter.allocation === "room" && session.classroomId)
        return false;
      if (
        sessionFilter.allocation === "invigilator" &&
        session.invigilatorIds.length >= session.requiredInvigilatorCount
      )
        return false;
      if (
        sessionFilter.allocation === "complete" &&
        (!session.classroomId ||
          session.invigilatorIds.length < session.requiredInvigilatorCount)
      )
        return false;
      if (!keyword) return true;
      return [
        session.taskNumber,
        session.courseCode,
        session.courseName,
        session.taskName,
      ].some((value: any) =>
        String(value ?? "")
          .toLowerCase()
          .includes(keyword),
      );
    });
  });

  async function load() {
    loading.value = true;
    try {
      if (!isManager.value) {
        personal.value = (await http.get("/makeup-exams/my-schedule")).data;
        if (isTeacher.value) {
          teachingSessions.value = (
            await http.get("/makeup-exams/my-teaching-sessions")
          ).data;
        }
        return;
      }
      const current = beginList();
      const response = await http.get("/makeup-exams/plans");
      if (!current()) return;
      plans.value = response.data;
      const plan =
        plans.value.find((x) => x.id === selected.value?.id) ??
        plans.value.find((x) => x.termIsCurrent) ??
        plans.value[0];
      if (plan) await selectPlan(plan.id);
      else {
        beginSelection();
        clearAutoJob();
        stopArrangementPolling();
        selected.value = null;
        clearSessionSelection();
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
    if (autoPlanId !== id) clearAutoJob();
    stopArrangementPolling();
    arrangementJob.value = null;
    selected.value = null;
    clearSessionSelection();
    tasks.value = [];
    timeSlots.value = [];
    try {
      const { data } = await http.get('/makeup-exams/plans/' + id);
      if (!current()) return;
      selected.value = data;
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
  async function removeSession(row: any) {
    try {
      await ElMessageBox.confirm(
        t("examsScript.removeMakeup", { name: row.courseName }),
        t("examsScript.removeMakeupExamSession"),
        { type: "warning" },
      );
      await http.delete(
        `/makeup-exams/plans/${selected.value.id}/sessions/${row.id}`,
      );
      await selectPlan(selected.value.id);
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }
  function selectFilteredSessions() {
    selectedSessionIds.value = filteredSessions.value.map(
      (session: any) => session.id,
    );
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
      await ElMessageBox.confirm(
        t("examsScript.assignMakeup", { target, action }),
        t("examsScript.assignTitle", { action }),
        { type: "info", confirmButtonText: t("examsScript.startAssignment") },
      );
      if (!current()) return;
      arrangeLoading.value = true;
      const res = await http.post(
        `/makeup-exams/plans/${planId}/auto-arrange`,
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
        t("examsScript.publishMakeupExamPlan"),
        {
          type: "warning",
          confirmButtonText: t("examsScript.confirmPublication"),
        },
      );
      await http.post(`/makeup-exams/plans/${selected.value.id}/publish`);
      await load();
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }
  async function archivePlan() {
    try {
      await ElMessageBox.confirm(
        t("examsScript.archivedPlansWillNoLongerBeShownToStudentsOrTeachers"),
        t("examsScript.archiveMakeupExamPlan"),
        {
          type: "info",
          confirmButtonText: t("examsScript.confirmArchive"),
        },
      );
      await http.post(`/makeup-exams/plans/${selected.value.id}/archive`);
      await load();
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  // ── Score entry (teacher) ──
  // ── Auto-create job ──
  const autoJobId = ref<string | null>(null);
  const autoJobStatus = ref<string | null>(null);
  const autoJobProgress = ref(0);
  const autoJobMessage = ref("");
  let pollTimer: ReturnType<typeof setTimeout> | null = null;

  let autoPlanId: string | undefined;
  function clearAutoJob() {
    stopPolling();
    autoPlanId = undefined;
    autoJobId.value = null;
    autoJobStatus.value = null;
  }

  async function startAutoCreate() {
    const current = captureSelection();
    const planId = selected.value?.id;
    if (!planId) return;
    try {
      await ElMessageBox.confirm(
        t(
          "examsScript.theSystemWillScanPublishedTeachingTasksFindEligibleStudentsCreateMakeupSessionsAndEnrollThemDifferentSubjectsCanShareAnExamRoom",
        ),
        t("examsScript.generateMakeupExamSchedule"),
        { type: "info", confirmButtonText: t("examsScript.startGeneration") },
      );
      if (!current()) return;
      const res = await http.post(
        `/makeup-exams/plans/${planId}/auto-create`,
      );
      if (!current()) return;
      autoPlanId = planId;
      autoJobId.value = res.data.jobId;
      autoJobStatus.value = "Queued";
      autoJobProgress.value = 0;
      autoJobMessage.value = t("examsScript.jobSubmittedAndQueued");
      startPolling();
    } catch (error: any) {
      if (current() && error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  function startPolling() {
    if (pollTimer) clearTimeout(pollTimer);
    pollTimer = setTimeout(pollAutoJob, 1500);
  }

  async function pollAutoJob() {
    const jobId = autoJobId.value;
    const planId = autoPlanId;
    if (!jobId || !planId) return;
    try {
      const res = await http.get(`/makeup-exams/auto-jobs/${autoJobId.value}`);
      if (autoJobId.value !== jobId || autoPlanId !== planId) return;
      const job = res.data;
      autoJobStatus.value = job.status;
      if (job.totalCourses > 0) {
        autoJobProgress.value = Math.round(
          (job.processedCourses / job.totalCourses) * 100,
        );
      }
      autoJobMessage.value =
        job.status === "Succeeded"
          ? t("examsScript.autoSuccess", {
              sessions: job.createdSessions,
              students: job.enrolledStudents,
            })
          : job.status === "Failed"
            ? t("examsScript.autoFailed", {
                error: job.errorMessage || t("examsScript.unknownError"),
              })
            : t("examsScript.autoProgress", {
                processed: job.processedCourses,
                total: job.totalCourses,
              });
      if (job.status !== "Succeeded" && job.status !== "Failed") {
        startPolling();
      } else {
        stopPolling();
        if (job.status === "Succeeded") {
          ElMessage.success(autoJobMessage.value);
          await selectPlan(planId);
        } else {
          ElMessage.error(autoJobMessage.value);
        }
      }
    } catch (error) {
      if (autoJobId.value !== jobId) return;
      clearAutoJob();
      ElMessage.error(apiErrorMessage(error));
    }
  }

  function stopPolling() {
    if (pollTimer) {
      clearTimeout(pollTimer);
      pollTimer = null;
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
    clearAutoJob();
    stopArrangementPolling();
  });

  const personalMakeupSessions = {
    t, isTeacher, personal, teachingSessions, scoreEditor, timeText, dateOnlyText, periodLabel,
    loading,
  }

  return {
    t, isManager, isTeacher, plans, selected, terms, tasks, rooms, buildings, timeSlots,
    timeText, dateOnlyText, periodLabel, loading, arrangeLoading, arrangementJob,
    arrangementJobRunning, arrangementProgress, planEditor, sessionEditor, teachers, roster,
    enrollment, selectedSessionIds, sessionFilter, statusLabels, filteredSessions, load, selectPlan,
    removeSession, selectFilteredSessions, clearSessionSelection, toggleSessionSelection,
    autoArrange, publishPlan, archivePlan, autoJobId, autoJobStatus, autoJobProgress, autoJobMessage,
    startAutoCreate, personalMakeupSessions,
  }
}
