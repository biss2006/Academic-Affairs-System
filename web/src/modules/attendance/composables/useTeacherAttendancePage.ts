import { useAttendanceSelection } from "../composables/useAttendanceSelection"
import AttendanceSheetDialog from "../components/AttendanceSheetDialog.vue"
import { serverUtcTime, useCheckInClock } from "../composables/useCheckInClock"
import { useI18n } from "vue-i18n"
import { computed, ref, useTemplateRef } from "vue"
import CheckInQrDialog from "../components/CheckInQrDialog.vue"
import http, { apiErrorMessage } from "../../../api/http"
import { downloadApiFile, importExcel } from "../../../api/excel"

export function useTeacherAttendancePage() {
  const { t } = useI18n();

  const {
    loading, detailLoading, terms, tasks,
    sheets, selectedTask, selectedSheet, sheetDetail,
    termId, taskKeyword, taskClassKeyword, taskPage,
    taskPageSize, taskTotal, sheetKeyword, sheetStatus,
    sheetMethod, sheetPage, sheetPageSize, sheetTotal,
    studentKeyword, classFilter, attentionFilter, changeTaskPage,
    loadTasks, selectTask, resetTaskFilters, resetSheetFilters,
    loadSheets, selectSheet,
  } = useAttendanceSelection();

  const sheetEditor = ref<InstanceType<typeof AttendanceSheetDialog>>();
  const eligibilityDialog = ref(false);
  const eligibilityRows = ref<any[]>([]);
  const qrDialog = ref<InstanceType<typeof CheckInQrDialog>>();
  const { now, remainingTime } = useCheckInClock();
  const fileInput = useTemplateRef<HTMLInputElement>("fileInput");
  const activeMode = ref<"rollcall" | "statistics">("rollcall");

  const statusOptions = computed(() => [
    { value: "Present", label: t("teacherAttendanceScript.present") },
    { value: "Absent", label: t("teacherAttendanceScript.absent") },
    { value: "Late", label: t("teacherAttendanceScript.late") },
    { value: "Leave", label: t("teacherAttendanceScript.leave") },
    { value: "Excused", label: t("teacherAttendanceScript.excused") },
  ]);
  const numericStatusNames: Record<number, string> = {
    1: "Present",
    2: "Absent",
    3: "Late",
    4: "Leave",
    5: "Excused",
  };
  const statusLabels = computed<Record<string, string>>(() =>
    Object.fromEntries(
      statusOptions.value.map((item) => [item.value, item.label]),
    ),
  );

  async function loadEligibility() {
    try {
      eligibilityRows.value = (await http.get(`/attendance/tasks/${selectedTask.value.id}/exam-eligibility`)).data;
      eligibilityDialog.value = true;
    } catch (error) { ElMessage.error(apiErrorMessage(error)); }
  }

  async function reviewEligibility(row: any, cancelled: boolean) {
    try {
      const result = await ElMessageBox.prompt(
        t(cancelled ? 'examEligibility.cancelPrompt' : 'examEligibility.exemptPrompt', { name: row.name }),
        t('examEligibility.confirm'), { inputType: 'textarea', inputValidator: (value: string) => !!value?.trim() || t('examEligibility.commentRequired') });
      await http.put(`/attendance/tasks/${selectedTask.value.id}/exam-eligibility/${row.studentId}`, { cancelled, comment: result.value });
      await loadEligibility();
      ElMessage.success(t('examEligibility.saved'));
    } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)); }
  }

  async function changePeriodCount() {
    try {
      const result = await ElMessageBox.prompt(t('examEligibility.periodPrompt'), t('examEligibility.editPeriods'), {
        inputValue: String(sheetDetail.value.sheet.periodCount), inputPattern: /^(?:[1-9]|1\d|2[0-4])$/, inputErrorMessage: t('examEligibility.periodError'),
      });
      await http.put(`/attendance/sheets/${selectedSheet.value.id}/period-count`, { periodCount: Number(result.value) });
      await selectSheet(selectedSheet.value);
      await loadSheets();
      ElMessage.success(t('examEligibility.saved'));
    } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)); }
  }

  async function onSheetCreated(data: { id: string; checkInMethod: string }) {
    const task = selectedTask.value;
    await selectTask(task);
    if (selectedTask.value?.id !== task.id) return;
    const sheet = sheets.value.find((item) => item.id === data.id);
    if (!sheet) return;
    await selectSheet(sheet);
    if (data.checkInMethod === "QrCode" && selectedSheet.value?.id === data.id)
      await qrDialog.value?.show();
  }

  function isOnlineMethod(method: string | number) {
    return (
      method === "QrCode" || method === "Location" || method === 2 || method === 3
    );
  }

  function methodLabel(method: string | number) {
    if (method === "QrCode" || method === 2)
      return t("teacherAttendanceScript.qrCodeCheckIn");
    if (method === "Location" || method === 3)
      return t("teacherAttendanceScript.locationCheckIn");
    return t("teacherAttendanceScript.teacherRollCall");
  }

  function isQrCode(method: string | number) {
    return method === "QrCode" || method === 2;
  }

  function isCheckInOpen(sheet: any) {
    if (!sheet || !isDraft(sheet.status) || !isOnlineMethod(sheet.checkInMethod))
      return false;
    const start = serverUtcTime(sheet.checkInStartsAt);
    const end = serverUtcTime(sheet.checkInEndsAt);
    return start <= now.value && now.value < end;
  }

  function remainingLabel(sheet: { checkInEndsAt?: string }) {
    if (!sheet?.checkInEndsAt) return "";
    const time = remainingTime(sheet.checkInEndsAt);
    return time
      ? t("teacherAttendanceScript.countdown", time)
      : t("teacherAttendanceScript.checkInHasEnded");
  }

  async function closeCheckIn() {
    if (!sheetDetail.value?.sheet) return;
    try {
      await ElMessageBox.confirm(
        t(
          "teacherAttendanceScript.afterEndingCheckInStudentsCanNoLongerCheckInByQRCodeOrLocationTeachersCanStillAdjustTheList",
        ),
        t("teacherAttendanceScript.endCheckInEarly"),
        {
          type: "warning",
          confirmButtonText: t("teacherAttendanceScript.endCheckIn"),
          cancelButtonText: t("teacherAttendanceScript.continueCheckIn"),
        },
      );
      await http.post(
        `/attendance/sheets/${sheetDetail.value.sheet.id}/close-check-in`,
      );
      ElMessage.success(t("teacherAttendanceScript.checkInHasEnded"));
      qrDialog.value?.close();
      await selectTask(selectedTask.value);
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function saveRecords() {
    if (!sheetDetail.value) return;
    try {
      await http.put(`/attendance/sheets/${sheetDetail.value.sheet.id}/records`, {
        records: sheetDetail.value.sheet.records.map((record: any) => ({
          studentId: record.studentId,
          status: record.status,
          notes: record.notes,
        })),
      });
      ElMessage.success(t("attendanceBatch.attendanceRecordsSaved"));
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function submitSheet() {
    try {
      await http.post(`/attendance/sheets/${sheetDetail.value.sheet.id}/submit`);
      ElMessage.success(t("attendanceBatch.attendanceSheetSubmitted"));
      await selectTask(selectedTask.value);
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function removeSheet(sheet: any) {
    try {
      await ElMessageBox.confirm(
        t("teacherAttendanceScript.deleteQuestion", { name: sheet.name }),
        t("teacherAttendanceScript.deleteAttendanceSheet"),
        {
          type: "warning",
          confirmButtonText: t("teacherAttendanceScript.delete"),
          cancelButtonText: t("teacherAttendanceScript.cancel"),
        },
      );
      await http.delete(`/attendance/sheets/${sheet.id}`);
      ElMessage.success(t("attendanceBatch.attendanceSheetDeleted"));
      await selectTask(selectedTask.value);
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  function chooseImportFile() {
    fileInput.value?.click();
  }

  async function handleImport(event: Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = "";
    if (!file || !sheetDetail.value) return;
    try {
      const { data } = await importExcel(
        `/attendance/sheets/${sheetDetail.value.sheet.id}/import`,
        file,
      );
      ElMessage.success(
        t("teacherAttendanceScript.updated", { count: data.updated }),
      );
      await selectSheet(selectedSheet.value);
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function exportSheet() {
    if (!selectedSheet.value) return;
    try {
      await downloadApiFile(
        `/attendance/sheets/${selectedSheet.value.id}/export.xlsx`,
        t("teacherAttendanceScript.sheetFile", {
          name: selectedSheet.value.name,
        }),
      );
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  function normalizeStatus(status: string | number) {
    return typeof status === "number" ? numericStatusNames[status] : status;
  }

  function statusLabel(status: string | number) {
    return (
      statusLabels.value[normalizeStatus(status)] ??
      t("teacherAttendanceScript.unknown")
    );
  }

  function isSubmitted(status: string | number) {
    return normalizeStatus(status) === "Submitted" || status === 2;
  }

  function isDraft(status: string | number) {
    return normalizeStatus(status) === "Draft" || status === 1;
  }

  return {
    t, loading, detailLoading, terms, tasks, sheets, selectedTask, selectedSheet, sheetDetail,
    termId, taskKeyword, taskClassKeyword, taskPage, taskPageSize, taskTotal, sheetKeyword,
    sheetStatus, sheetMethod, sheetPage, sheetPageSize, sheetTotal, studentKeyword, classFilter,
    attentionFilter, changeTaskPage, loadTasks, selectTask, resetTaskFilters, resetSheetFilters,
    loadSheets, selectSheet, sheetEditor, eligibilityDialog, eligibilityRows, qrDialog, now,
    activeMode, statusOptions, loadEligibility, reviewEligibility, changePeriodCount,
    onSheetCreated, isOnlineMethod, methodLabel, isQrCode, isCheckInOpen, remainingLabel,
    closeCheckIn, saveRecords, submitSheet, removeSheet, chooseImportFile, handleImport, exportSheet,
    normalizeStatus, statusLabel, isSubmitted, isDraft,
  }
}
