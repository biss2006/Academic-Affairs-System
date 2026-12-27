import { computed, onBeforeUnmount, ref } from "vue";
import { useI18n } from "vue-i18n";
import http, { apiErrorMessage } from "../../../api/http";

interface ScheduleJob {
  id: string;
  status: string;
  totalTasks: number;
  processedTasks: number;
  createdEntries: number;
  totalGenerations: number;
  currentGeneration: number;
  messages: string[];
  errorMessage?: string;
}

export function useAutoSchedule(currentPlan: () => string | undefined, refresh: (id: string) => Promise<void>) {
  const { t } = useI18n();
  const autoJob = ref<ScheduleJob | null>(null);
  let disposed = false;
  let autoPollTimer: ReturnType<typeof setTimeout> | undefined;
  const autoLoading = computed(
    () =>
      autoJob.value?.status === "Queued" || autoJob.value?.status === "Running",
  );
  const autoProgress = computed(() => {
    if (!autoJob.value?.totalTasks) return 0;
    return Math.min(
      100,
      Math.round((autoJob.value.processedTasks / autoJob.value.totalTasks) * 100),
    );
  });
  const autoProgressStatus = computed(() => {
    if (autoJob.value?.status === "Succeeded") return "success";
    if (autoJob.value?.status === "Failed") return "exception";
    return undefined;
  });
  const autoStatusText = computed(() => {
    if (!autoJob.value) return "";
    if (autoJob.value.status === "Queued")
      return t("schedulesScript.jobQueuedForBackgroundProcessing");
    if (autoJob.value.status === "Running") {
      if (autoJob.value.totalGenerations) {
        return t("schedulesScript.generation", {
          current: autoJob.value.currentGeneration,
          total: autoJob.value.totalGenerations,
        });
      }
      return t("schedulesScript.processing", {
        processed: autoJob.value.processedTasks,
        total: autoJob.value.totalTasks,
        entries: autoJob.value.createdEntries,
      });
    }
    if (autoJob.value.status === "Succeeded") {
      return t("schedulesScript.complete", {
        entries: autoJob.value.createdEntries,
      });
    }
    return (
      autoJob.value.errorMessage ||
      t("schedulesScript.backgroundSchedulingFailedTryAgainLater")
    );
  });
  async function autoSchedule() {
    const planId = currentPlan();
    if (!planId || autoLoading.value) return;
    try {
      await ElMessageBox.confirm(
        t(
          "schedulesScript.existingManualAssignmentsArePreservedWhileTheoryAndLabClassesAreFilledInLabsUseSuitableVenuesGeneratedEntriesRemainEditable",
        ),
        t("schedulesScript.startAutomaticScheduling"),
        {
          type: "warning",
          confirmButtonText: t("schedulesScript.generateSchedule"),
          cancelButtonText: t("schedulesScript.cancel"),
        },
      );
      if (disposed || currentPlan() !== planId) return;
      const { data } = await http.post(
        `/schedules/plans/${planId}/auto-schedule`,
      );
      if (disposed || currentPlan() !== planId) return;
      autoJob.value = data;
      ElMessage.success(
        t("schedulesScript.schedulingJobSubmittedProgressIsAvailableOnThisPage"),
      );
      scheduleAutoSchedulePoll(data.id, planId);
    } catch (error) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  function clearAutoSchedulePoll() {
    if (autoPollTimer) clearTimeout(autoPollTimer);
    autoPollTimer = undefined;
  }

  function scheduleAutoSchedulePoll(jobId: string, planId: string) {
    clearAutoSchedulePoll();
    autoPollTimer = setTimeout(() => pollAutoScheduleJob(jobId, planId), 1000);
  }

  async function pollAutoScheduleJob(jobId: string, planId: string) {
    try {
      const { data } = await http.get(`/schedules/auto-schedule-jobs/${jobId}`);
      if (disposed || currentPlan() !== planId) return;
      autoJob.value = data;
      if (data.status === "Queued" || data.status === "Running") {
        scheduleAutoSchedulePoll(jobId, planId);
        return;
      }
      clearAutoSchedulePoll();
      if (data.status === "Succeeded") {
        await refresh(planId);
        if (data.messages.length) {
          ElMessage.warning(
            t("schedulesScript.completeManual", {
              entries: data.createdEntries,
              tasks: data.messages.length,
            }),
          );
        } else {
          ElMessage.success(
            t("schedulesScript.complete", { entries: data.createdEntries }),
          );
        }
      } else {
        ElMessage.error(
          data.errorMessage ||
            t("schedulesScript.backgroundSchedulingFailedTryAgainLater"),
        );
      }
    } catch {
      if (!disposed && currentPlan() === planId) {
        scheduleAutoSchedulePoll(jobId, planId);
      }
    }
  }

  async function resumeAutoSchedule(planId: string) {
    clearAutoSchedulePoll();
    autoJob.value = null;
    const { data } = await http.get(
      `/schedules/plans/${planId}/auto-schedule-job`,
    );
    if (disposed || currentPlan() !== planId || !data) return;
    autoJob.value = data;
    scheduleAutoSchedulePoll(data.id, planId);
  }

  onBeforeUnmount(() => {
    disposed = true;
    clearAutoSchedulePoll();
  });

  return { autoJob, autoLoading, autoProgress, autoProgressStatus, autoStatusText,
    autoSchedule, clearAutoSchedulePoll, resumeAutoSchedule };
}
