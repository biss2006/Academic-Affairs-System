import { onBeforeUnmount, ref, watch } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { experimentRecordPayload, type ExperimentGradeSheet } from "../gradeRecords";

const autoSaveDelay = 60_000;

export function useGradeSheet() {
  const { t } = useI18n();
  const detail = ref<ExperimentGradeSheet>();
  let sheetId = "";
  let request: AbortController | undefined;
  const detailLoading = ref(false);
  const saving = ref(false);
  const autoSaveState = ref<"idle" | "saving" | "saved" | "error">("idle");
  let autoSaveTimer: ReturnType<typeof setTimeout> | undefined;
  let savedRecordSnapshot = "";
  let disposed = false;
  const autoSaving = ref(false);
  onBeforeUnmount(() => {
    request?.abort();
    disposed = true;
    clearTimeout(autoSaveTimer);
  });
  const detailDrawer = ref(false);
  const recordPage = ref(1);
  const recordPageSize = ref(50);
  const recordKeyword = ref("");

  async function openDetail(id: string) {
    clearTimeout(autoSaveTimer);
    sheetId = id;
    detail.value = undefined;
    detailDrawer.value = true;
    recordPage.value = 1;
    recordKeyword.value = "";
    await loadDetail();
  }

  async function loadDetail() {
    if (!sheetId || disposed) return;
    request?.abort();
    const current = new AbortController();
    request = current;
    clearTimeout(autoSaveTimer);
    detailLoading.value = true;
    try {
      const { data } = await http.get(`/experiment-grades/sheets/${sheetId}`, {
        signal: current.signal,
        params: {
          recordPage: recordPage.value,
          recordPageSize: recordPageSize.value,
          studentKeyword: recordKeyword.value.trim() || undefined,
        },
      });
      if (current.signal.aborted) return;
      detail.value = {
        ...data.sheet,
        canEdit: data.canEdit,
        canReview: data.canReview,
        canPublish: data.canPublish,
      };
      autoSaveState.value = "idle";
      savedRecordSnapshot = experimentRecordSnapshot();
    } catch (error) {
      if (!current.signal.aborted) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === current) {
        detailLoading.value = false;
        scheduleAutoSave();
      }
    }
  }

  function experimentRecordSnapshot() {
    return detail.value ? JSON.stringify(experimentRecordPayload(detail.value.records)) : "";
  }

  function scheduleAutoSave() {
    clearTimeout(autoSaveTimer);
    if (disposed || detailLoading.value || saving.value || autoSaving.value ||
        !detail.value?.canEdit || experimentRecordSnapshot() === savedRecordSnapshot) return;
    if (autoSaveState.value !== "error") autoSaveState.value = "idle";
    autoSaveTimer = setTimeout(() => void saveRecords(true), autoSaveDelay);
  }

  async function saveRecords(automatic = false, submitting = false) {
    const sheet = detail.value;
    if (disposed || detailLoading.value || !sheet?.canEdit || saving.value || autoSaving.value) return false;
    clearTimeout(autoSaveTimer);
    const records = experimentRecordPayload(sheet.records);
    const snapshot = JSON.stringify(records);
    if (automatic) {
      autoSaving.value = true;
      autoSaveState.value = "saving";
    } else saving.value = true;
    try {
      await http.put(`/experiment-grades/sheets/${sheet.id}/records`, { records });
      if (disposed || detail.value !== sheet) return false;
      savedRecordSnapshot = snapshot;
      if (automatic) autoSaveState.value = "saved";
      else if (!submitting) {
        ElMessage.success(t("experimentGradesScript.labGradesOnThisPageSaved"));
        if (experimentRecordSnapshot() === snapshot) await loadDetail();
      }
      return experimentRecordSnapshot() === snapshot;
    } catch (error) {
      if (automatic) {
        if (detail.value === sheet) autoSaveState.value = "error";
      } else ElMessage.error(apiErrorMessage(error));
      return false;
    } finally {
      if (automatic) autoSaving.value = false;
      else saving.value = false;
      scheduleAutoSave();
    }
  }

  async function beforeSubmit() {
    if (disposed || detailLoading.value || !detail.value?.canEdit || autoSaving.value || saving.value) return false;
    clearTimeout(autoSaveTimer);
    return experimentRecordSnapshot() === savedRecordSnapshot || saveRecords(false, true);
  }

  watch(() => detail.value?.records, scheduleAutoSave, { deep: true });

  watch(saving, scheduleAutoSave);

  return {
    detail, detailDrawer, detailLoading, recordPage, recordPageSize, recordKeyword,
    saving, autoSaving, autoSaveState, openDetail, loadDetail, saveRecords, beforeSubmit,
  };
}
