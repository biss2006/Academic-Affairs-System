import { computed, onBeforeUnmount, ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";

interface PublishJob {
  id: string;
  status: string;
  totalSteps: number;
  completedSteps: number;
  currentStep?: string;
  errorMessage?: string;
}

export function useSchedulePublication(
  currentPlan: () => string | undefined,
  refresh: () => Promise<void>,
) {
  const { t } = useI18n();
  const publishJob = ref<PublishJob | null>(null);
  const submitting = ref(false);
  let version = 0;
  let disposed = false;
  let publishPollTimer: ReturnType<typeof setTimeout> | undefined;
  const publishLoading = computed(
    () =>
      submitting.value || publishJob.value?.status === "Queued" ||
      publishJob.value?.status === "Running",
  );
  const publishProgress = computed(() => {
    if (!publishJob.value?.totalSteps) return 0;
    return Math.min(
      100,
      Math.round(
        (publishJob.value.completedSteps / publishJob.value.totalSteps) * 100,
      ),
    );
  });
  const publishProgressStatus = computed(() => {
    if (publishJob.value?.status === "Succeeded") return "success";
    if (publishJob.value?.status === "Failed") return "exception";
    return undefined;
  });
  const publishStatusText = computed(() => {
    if (!publishJob.value) return "";
    if (publishJob.value.status === "Queued")
      return t("schedulesScript.publicationQueuedForBackgroundChecks");
    if (publishJob.value.status === "Running") {
      return (
        publishJob.value.currentStep ||
        t("schedulesScript.checkingAndPublishingTheTimetable")
      );
    }
    if (publishJob.value.status === "Succeeded")
      return t("schedulesScript.checksPassedTimetablePublished");
    return (
      publishJob.value.errorMessage || t("schedulesScript.timetableCheckFailed")
    );
  });

  function clearPublishPoll() {
    version++;
    clearTimeout(publishPollTimer);
    publishPollTimer = undefined;
    publishJob.value = null;
    submitting.value = false;
  }

  function isCurrent(planId: string, request: number) {
    return !disposed && version === request && currentPlan() === planId;
  }

  function schedulePublishPoll(jobId: string, planId: string, request: number) {
    clearTimeout(publishPollTimer);
    publishPollTimer = setTimeout(() => pollPublishJob(jobId, planId, request), 1000);
  }

  async function pollPublishJob(jobId: string, planId: string, request: number) {
    try {
      const { data } = await http.get<PublishJob>(`/schedules/publish-jobs/${jobId}`);
      if (!isCurrent(planId, request)) return;
      publishJob.value = data;
      if (data.status === "Queued" || data.status === "Running") {
        schedulePublishPoll(jobId, planId, request);
        return;
      }
      if (data.status === "Succeeded") {
        ElMessage.success(
          t("schedulesScript.timetableChecksPassedAndItWasPublished"),
        );
        await refresh();
      } else {
        ElMessage.error(
          data.errorMessage ||
            t(
              "schedulesScript.timetableChecksFailedAdjustTheScheduleAndTryAgain",
            ),
        );
      }
    } catch {
      if (isCurrent(planId, request) && publishLoading.value) {
        schedulePublishPoll(jobId, planId, request);
      }
    }
  }

  async function resumePublish(planId: string) {
    if (disposed) return;
    clearPublishPoll();
    const request = version;
    const { data } = await http.get<PublishJob | null>(`/schedules/plans/${planId}/publish-job`);
    if (!isCurrent(planId, request) || !data) return;
    publishJob.value = data;
    if (data.status === "Queued" || data.status === "Running") {
      schedulePublishPoll(data.id, planId, request);
    }
  }

  async function publishPlan() {
    const planId = currentPlan();
    if (disposed || !planId || publishLoading.value) return;
    const request = ++version;
    submitting.value = true;
    try {
      await ElMessageBox.confirm(
        t(
          "schedulesScript.allInstructorClassAndRoomConflictsWillBeCheckedPublishingLocksThisVersionAndReplacesThePreviousTimetableARevisionCanBeCreatedAfterward",
        ),
        t("schedulesScript.publishTimetable"),
        {
          type: "warning",
          confirmButtonText: t("schedulesScript.checkAndPublish"),
          cancelButtonText: t("schedulesScript.cancel"),
        },
      );
      if (!isCurrent(planId, request)) return;
      const { data } = await http.post<PublishJob>(`/schedules/plans/${planId}/publish`);
      if (!isCurrent(planId, request)) return;
      publishJob.value = data;
      ElMessage.success(
        t(
          "schedulesScript.checkAndPublicationJobSubmittedProgressIsAvailableHere",
        ),
      );
      schedulePublishPoll(data.id, planId, request);
    } catch (error) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    } finally {
      if (isCurrent(planId, request)) submitting.value = false;
    }
  }

  onBeforeUnmount(() => {
    disposed = true;
    clearPublishPoll();
  });

  return {
    publishJob, publishLoading, publishProgress, publishProgressStatus, publishStatusText,
    clearPublishPoll, resumePublish, publishPlan,
  };
}
