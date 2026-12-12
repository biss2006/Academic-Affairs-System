import { computed, ref } from "vue";
import http from "../api/http";

interface ArrangementJob {
  id: string;
  planId: string;
  status: string;
  currentStep?: string;
  resultMessage?: string;
  errorMessage?: string;
}

export function useExamArrangementPolling(options: {
  endpoint: string;
  currentPlanId: () => string | undefined;
  onSuccess: () => Promise<void>;
  onTerminal: (job: ArrangementJob) => void;
}) {
  const arrangementJob = ref<ArrangementJob | null>(null);
  const arrangementJobRunning = computed(() =>
    ["Queued", "Running"].includes(arrangementJob.value?.status ?? ""),
  );
  const arrangementProgress = computed(() =>
    arrangementJob.value?.status === "Queued" ? 10 :
      arrangementJob.value?.status === "Running" ? 60 :
        arrangementJob.value?.status === "Succeeded" ? 100 : 0,
  );
  let timer: ReturnType<typeof setTimeout> | null = null;
  let generation = 0;
  function stopArrangementPolling() {
    generation++;
    if (timer) clearTimeout(timer);
    timer = null;
  }
  function scheduleArrangementPoll(notifyTerminal: boolean) {
    if (timer) clearTimeout(timer);
    const currentGeneration = generation;
    timer = setTimeout(() => void poll(notifyTerminal, currentGeneration), 1500);
  }
  async function poll(notifyTerminal: boolean, currentGeneration: number) {
    const jobId = arrangementJob.value?.id;
    const planId = options.currentPlanId();
    if (!jobId || !planId) return;
    const isCurrent = () => generation === currentGeneration &&
      options.currentPlanId() === planId && arrangementJob.value?.id === jobId;
    try {
      const { data: job } = await http.get<ArrangementJob>(`${options.endpoint}/arrangement-jobs/${jobId}`);
      if (!isCurrent()) return;
      arrangementJob.value = job;
      if (["Queued", "Running"].includes(job.status)) {
        scheduleArrangementPoll(notifyTerminal);
        return;
      }
      if (job.status === "Succeeded") await options.onSuccess();
      if (notifyTerminal) options.onTerminal(job);
    } catch {
      if (isCurrent()) scheduleArrangementPoll(notifyTerminal);
    }
  }
  async function restoreArrangementJob(planId: string) {
    const currentGeneration = generation;
    try {
      const response = await http.get<ArrangementJob>(`${options.endpoint}/plans/${planId}/arrangement-job`);
      if (generation !== currentGeneration || options.currentPlanId() !== planId) return;
      if (response.status === 204 || !response.data || !["Queued", "Running"].includes(response.data.status)) {
        arrangementJob.value = null;
        return;
      }
      arrangementJob.value = response.data;
      scheduleArrangementPoll(false);
    } catch {
      if (generation === currentGeneration && options.currentPlanId() === planId) arrangementJob.value = null;
    }
  }
  return { arrangementJob, arrangementJobRunning, arrangementProgress, stopArrangementPolling, scheduleArrangementPoll, restoreArrangementJob };
}
