import { onUnmounted } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";

export function usePublicationPolling(load: () => Promise<void>) {
  const { t } = useI18n();
  const controller = new AbortController();
  const timers = new Set<number>();
  onUnmounted(() => {
    controller.abort();
    timers.forEach(timer => window.clearTimeout(timer));
  });

  async function pollPublishJob(jobId: string) {
    try {
      const { data } = await http.get<{ status: string; errorMessage?: string }>(
        `/experiments/batch/publish-jobs/${jobId}`, { signal: controller.signal },
      );
      if (controller.signal.aborted) return;
      if (data.status === "Succeeded") {
        ElMessage.success(t("experimentsScript.labProjectsPublished"));
        await load();
        return;
      }
      if (data.status === "Failed") {
        ElMessage.error(
          data.errorMessage || t("experimentsScript.labProjectPublicationFailed"),
        );
        await load();
        return;
      }
      const timer = window.setTimeout(() => {
        timers.delete(timer);
        void pollPublishJob(jobId);
      }, 1200);
      timers.add(timer);
    } catch (error) {
      if (!controller.signal.aborted) ElMessage.error(apiErrorMessage(error));
    }
  }

  return pollPublishJob;
}
