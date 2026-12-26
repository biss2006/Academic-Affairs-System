import { useI18n } from "vue-i18n";
import http, { apiErrorMessage } from "../../../api/http";
import { onMounted, onUnmounted, ref, watch, type Ref } from "vue";
import { onBeforeRouteLeave, onBeforeRouteUpdate } from "vue-router";
import { ElMessage } from "element-plus";
import type { GradeRegister } from "../types/register";

export function useGradeRegister(
  detail: Ref<GradeRegister | null>,
  loadDetail: () => Promise<void>,
) {
  const { t } = useI18n();
  const autoSaveState = ref<"idle" | "saving" | "saved" | "error">("idle");
  const registerBusy = ref(false);
  let autoSaveTimer: ReturnType<typeof setTimeout> | undefined;
  let savedRecords = new Map<string, string>();
  let pendingSave: Promise<void> | undefined;

  function resetSnapshot() {
    savedRecords = new Map(
      gradeRecordPayload().map((record) => [record.id, JSON.stringify(record)]),
    );
    autoSaveState.value = "idle";
  }

  function gradeRecordPayload() {
    const records = detail.value?.records ?? [];
    return records
      .filter((record) => record.examStatus !== "Disqualified")
      .map((record) => ({
        id: record.id,
        regularScore: record.regularScore,
        finalScore: record.finalScore,
        itemScores: record.itemScores?.map((itemScore) => ({
          gradeItemId: itemScore.gradeItemId,
          score: itemScore.score,
        })),
        examStatus: record.examStatus,
        result: record.result,
        notes: record.notes,
      }));
  }

  function changedGradeRecords() {
    return gradeRecordPayload().filter(
      (record) => savedRecords.get(record.id) !== JSON.stringify(record),
    );
  }

  function scheduleAutoSave() {
    clearTimeout(autoSaveTimer);
    if (
      registerBusy.value ||
      !detail.value?.canEdit ||
      (!pendingSave && !changedGradeRecords().length)
    )
      return;
    if (!pendingSave) autoSaveState.value = "idle";
    autoSaveTimer = setTimeout(() => {
      void flushGradeEdits().catch(() => {
        // The status remains visible until the next edit or manual retry.
      });
    }, 60_000);
  }

  async function flushGradeEdits(): Promise<void> {
    clearTimeout(autoSaveTimer);
    if (pendingSave) {
      await pendingSave;
      return flushGradeEdits();
    }
    if (!detail.value?.canEdit) return;
    const records = changedGradeRecords();
    if (!records.length) return;
    const snapshots = records.map(
      (record) => [record.id, JSON.stringify(record)] as const,
    );
    autoSaveState.value = "saving";
    pendingSave = http.put(`/grades/sheets/${detail.value.id}/records`, { records })
      .then(() => {
        for (const [id, snapshot] of snapshots) savedRecords.set(id, snapshot);
        autoSaveState.value = changedGradeRecords().length ? "idle" : "saved";
      })
      .catch((error: unknown) => {
        autoSaveState.value = "error";
        throw error;
      })
      .finally(() => {
        pendingSave = undefined;
      });
    await pendingSave;
  }

  async function withGradeRegister(action?: () => Promise<void>) {
    if (registerBusy.value) return false;
    registerBusy.value = true;
    try {
      await flushGradeEdits();
      await action?.();
      return true;
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
      return false;
    } finally {
      registerBusy.value = false;
    }
  }

  function saveRecords() {
    return withGradeRegister(async () => {
      await loadDetail();
      autoSaveState.value = "saved";
      ElMessage.success(t("gradesScript.gradesSavedAndFinalScoresRecalculated"));
    });
  }

  onBeforeRouteLeave(() => withGradeRegister());
  onBeforeRouteUpdate((to, from) =>
    (to.query.sheetId === from.query.sheetId && to.query.taskId === from.query.taskId) ||
    withGradeRegister(),
  );

  function warnUnsavedGrades(event: BeforeUnloadEvent) {
    if (!detail.value?.canEdit || (!pendingSave && !changedGradeRecords().length))
      return;
    event.preventDefault();
    event.returnValue = "";
  }

  watch(() => detail.value?.records, scheduleAutoSave, { deep: true });

  onMounted(() => window.addEventListener("beforeunload", warnUnsavedGrades));
  onUnmounted(() => {
    clearTimeout(autoSaveTimer);
    window.removeEventListener("beforeunload", warnUnsavedGrades);
  });

  return { autoSaveState, registerBusy, resetSnapshot, withGradeRegister, saveRecords };
}
