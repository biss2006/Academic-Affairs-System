import { onBeforeUnmount, ref } from "vue";
import http from "../../../api/http";

export function useExamPlanSelection(endpoint: "/exams" | "/makeup-exams") {
  const selectedSessionIds = ref<string[]>([]);
  let version = 0;
  let disposed = false;

  let listVersion = 0;
  function beginList() {
    const request = ++listVersion;
    return () => !disposed && request === listVersion;
  }

  function beginSelection() {
    listVersion++;
    version++;
    return captureSelection();
  }
  function captureSelection() {
    const request = version;
    return () => !disposed && request === version;
  }
  onBeforeUnmount(() => { disposed = true; });

  async function loadPlanResources(academicTermId: string) {
    const [tasks, slots] = await Promise.all([
      http.get("/teaching-tasks/options", { params: { academicTermId, status: "Published" } }),
      http.get(endpoint + "/time-slots-for-term", { params: { academicTermId } }),
    ]);
    return { tasks: tasks.data, timeSlots: slots.data };
  }

  function clearSessionSelection() {
    selectedSessionIds.value = [];
  }
  function toggleSessionSelection(id: string, checked: boolean) {
    selectedSessionIds.value = checked
      ? Array.from(new Set([...selectedSessionIds.value, id]))
      : selectedSessionIds.value.filter((value) => value !== id);
  }

  return { beginList, beginSelection, captureSelection, loadPlanResources, selectedSessionIds, clearSessionSelection, toggleSessionSelection };
}
