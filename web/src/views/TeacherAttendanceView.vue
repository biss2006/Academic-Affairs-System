<script setup lang="ts">
import { getDisplayLocale } from "../i18n";
import { useI18n } from "vue-i18n";
const { t, locale } = useI18n();
import { Capacitor } from "@capacitor/core";
import { Geolocation } from "@capacitor/geolocation";
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from "vue";
import {
  Check,
  Clock,
  Download,
  Grid,
  Location,
  Plus,
  Refresh,
  Search,
  Upload,
  Warning,
} from "@element-plus/icons-vue";
import * as QRCode from "qrcode";
import * as echarts from "echarts/core";
import { LineChart, PieChart } from "echarts/charts";
import {
  GridComponent,
  LegendComponent,
  TooltipComponent,
} from "echarts/components";
import { CanvasRenderer } from "echarts/renderers";
import http, { apiErrorMessage } from "../api/http";
import { downloadApiFile, importExcel } from "../api/excel";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from "../utils/academicTerms";

echarts.use([
  LineChart,
  PieChart,
  GridComponent,
  LegendComponent,
  TooltipComponent,
  CanvasRenderer,
]);

const loading = ref(false);
const detailLoading = ref(false);
const statisticsLoading = ref(false);
const terms = ref<any[]>([]);
const tasks = ref<any[]>([]);
const sheets = ref<any[]>([]);
const selectedTask = ref<any>(null);
const selectedSheet = ref<any>(null);
const sheetDetail = ref<any>(null);
const statistics = ref<any>(null);
const createDialog = ref(false);
const eligibilityDialog = ref(false);
const eligibilityRows = ref<any[]>([]);
const qrDialog = ref(false);
const createSubmitting = ref(false);
const teacherLocationLoading = ref(false);
const qrDataUrl = ref("");
const qrCheckInUrl = ref("");
const qrChallengeExpiresAt = ref(0);
const isNativeApp = Capacitor.isNativePlatform();
const now = ref(Date.now());
const fileInput = ref<HTMLInputElement>();
const termId = ref<string>();
const taskKeyword = ref("");
const taskClassKeyword = ref("");
const taskPage = ref(1);
const taskPageSize = 12;
const taskTotal = ref(0);
const sheetKeyword = ref("");
const sheetStatus = ref<string>();
const sheetMethod = ref<string>();
const sheetPage = ref(1);
const sheetPageSize = 12;
const sheetTotal = ref(0);
const activeMode = ref<"rollcall" | "statistics">("rollcall");
const studentKeyword = ref("");
const classFilter = ref("");
const attentionFilter = ref("");
const statusChartEl = ref<HTMLElement>();
const trendChartEl = ref<HTMLElement>();
const createForm = ref({
  name: "",
  attendanceDate: "",
  periodCount: 1,
  checkInMethod: "Manual",
  checkInDurationMinutes: 15,
  targetLatitude: null as number | null,
  targetLongitude: null as number | null,
  locationRadiusMeters: 100,
  locationAccuracyMeters: null as number | null,
});
const chartInstances: echarts.ECharts[] = [];
let clockTimer: number | undefined;
let qrRefreshTimer: number | undefined;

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

const classOptions = computed(() => {
  const names = (statistics.value?.students ?? []).map(
    (item: any) => item.className,
  );
  return [...new Set<string>(names)].sort((a, b) =>
    a.localeCompare(b, getDisplayLocale()),
  );
});

const filteredStudents = computed(() => {
  const keyword = studentKeyword.value.trim().toLocaleLowerCase();
  return (statistics.value?.students ?? []).filter((student: any) => {
    if (keyword) {
      const text =
        `${student.studentNumber} ${student.studentName}`.toLocaleLowerCase();
      if (!text.includes(keyword)) return false;
    }
    if (classFilter.value && student.className !== classFilter.value)
      return false;
    if (
      attentionFilter.value === "abnormal" &&
      student.absentCount === 0 &&
      student.lateCount === 0
    )
      return false;
    if (
      attentionFilter.value === "below90" &&
      (student.attendanceRate === null || student.attendanceRate >= 90)
    )
      return false;
    return true;
  });
});

async function loadTasks(resetPage = false) {
  loading.value = true;
  try {
    if (resetPage) taskPage.value = 1;
    const response = (
      await http.get("/attendance/my-tasks", {
        params: {
          academicTermId: termId.value || undefined,
          keyword: taskKeyword.value.trim() || undefined,
          classKeyword: taskClassKeyword.value.trim() || undefined,
          page: taskPage.value,
          pageSize: taskPageSize,
        },
      })
    ).data;
    tasks.value = response.items;
    taskTotal.value = response.total;
    const preferred =
      tasks.value.find((item: any) => item.id === selectedTask.value?.id) ??
      tasks.value[0];
    if (preferred) await selectTask(preferred);
    else {
      selectedTask.value = null;
      sheets.value = [];
      sheetTotal.value = 0;
      statistics.value = null;
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    loading.value = false;
  }
}

async function selectTask(task: any) {
  selectedTask.value = task;
  selectedSheet.value = null;
  sheetDetail.value = null;
  statistics.value = null;
  studentKeyword.value = "";
  classFilter.value = "";
  attentionFilter.value = "";
  sheetPage.value = 1;
  sheetKeyword.value = "";
  sheetStatus.value = undefined;
  sheetMethod.value = undefined;
  await loadSheets();
  if (activeMode.value === "statistics") await loadStatistics();
}

function resetTaskFilters() {
  taskKeyword.value = "";
  taskClassKeyword.value = "";
  termId.value = defaultAcademicTermId(terms.value);
  loadTasks(true);
}

function resetSheetFilters() {
  sheetKeyword.value = "";
  sheetStatus.value = undefined;
  sheetMethod.value = undefined;
  loadSheets(true);
}

async function loadSheets(resetPage = false) {
  if (!selectedTask.value) return;
  try {
    if (resetPage) sheetPage.value = 1;
    const response = (
      await http.get("/attendance/sheets", {
        params: {
          teachingTaskId: selectedTask.value.id,
          keyword: sheetKeyword.value.trim() || undefined,
          status: sheetStatus.value,
          checkInMethod: sheetMethod.value,
          page: sheetPage.value,
          pageSize: sheetPageSize,
        },
      })
    ).data;
    sheets.value = response.items;
    sheetTotal.value = response.total;
    if (
      !sheets.value.some((sheet: any) => sheet.id === selectedSheet.value?.id)
    ) {
      selectedSheet.value = null;
      sheetDetail.value = null;
    }
  } catch (error) {
    sheets.value = [];
    sheetTotal.value = 0;
    ElMessage.error(apiErrorMessage(error));
  }
}

async function selectSheet(sheet: any) {
  selectedSheet.value = sheet;
  detailLoading.value = true;
  try {
    sheetDetail.value = (await http.get(`/attendance/sheets/${sheet.id}`)).data;
  } catch (error) {
    sheetDetail.value = null;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    detailLoading.value = false;
  }
}

async function loadStatistics() {
  if (!selectedTask.value) return;
  statisticsLoading.value = true;
  try {
    statistics.value = (
      await http.get(`/attendance/tasks/${selectedTask.value.id}/statistics`)
    ).data;
    await nextTick();
    renderStatisticsCharts();
  } catch (error) {
    statistics.value = null;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    statisticsLoading.value = false;
  }
}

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

function openCreate() {
  createForm.value = {
    name: "",
    attendanceDate: new Date().toISOString().slice(0, 10),
    periodCount: 1,
    checkInMethod: "Manual",
    checkInDurationMinutes: 15,
    targetLatitude: null,
    targetLongitude: null,
    locationRadiusMeters: 100,
    locationAccuracyMeters: null,
  };
  createDialog.value = true;
}

async function captureTeacherLocation() {
  if (isNativeApp) {
    teacherLocationLoading.value = true;
    try {
      let permission = await Geolocation.checkPermissions();
      if (permission.location !== "granted") {
        permission = await Geolocation.requestPermissions({
          permissions: ["location"],
        });
      }
      if (permission.location !== "granted") {
        throw Object.assign(new Error("permission denied"), { code: 1 });
      }
      const position = await Geolocation.getCurrentPosition({
        enableHighAccuracy: true,
        timeout: 12000,
        maximumAge: 0,
      });
      applyTeacherLocation(position);
      return true;
    } catch (error: any) {
      const message =
        error?.code === 1
          ? t(
              "teacherAttendanceScript.locationAccessWasDeniedAllowPreciseLocationForThisAppInSystemSettings",
            )
          : t(
              "teacherAttendanceScript.locationIsUnavailableCheckYourPhoneSLocationServicesAndTryAgain",
            );
      ElMessage.error(message);
      return false;
    } finally {
      teacherLocationLoading.value = false;
    }
  }
  if (!navigator.geolocation) {
    ElMessage.error(
      t(
        "teacherAttendanceScript.locationIsUnavailableOnThisComputerUseTheTeacherMobileAppToStartLocationCheckIn",
      ),
    );
    return false;
  }
  teacherLocationLoading.value = true;
  try {
    const position = await new Promise<GeolocationPosition>(
      (resolve, reject) => {
        navigator.geolocation.getCurrentPosition(resolve, reject, {
          enableHighAccuracy: true,
          timeout: 12000,
          maximumAge: 0,
        });
      },
    );
    applyTeacherLocation(position);
    return true;
  } catch (error: any) {
    const message =
      error?.code === 1
        ? t(
            "teacherAttendanceScript.locationAccessWasDeniedAllowThisSiteToUseLocationInYourBrowser",
          )
        : error?.code === 3
          ? t(
              "teacherAttendanceScript.locationRequestTimedOutMoveToALocationWithABetterSignalAndTryAgain",
            )
          : t(
              "teacherAttendanceScript.locationIsUnavailableCheckYourSystemLocationServices",
            );
    ElMessage.error(message);
    return false;
  } finally {
    teacherLocationLoading.value = false;
  }
}

function applyTeacherLocation(position: {
  coords: { latitude: number; longitude: number; accuracy: number };
}) {
  createForm.value.targetLatitude = Number(position.coords.latitude.toFixed(7));
  createForm.value.targetLongitude = Number(
    position.coords.longitude.toFixed(7),
  );
  createForm.value.locationAccuracyMeters = Math.round(
    position.coords.accuracy,
  );
  ElMessage.success(t("attendanceBatch.teacherPhoneLocationObtained"));
}

async function createSheet() {
  if (!createForm.value.name.trim()) {
    ElMessage.warning(t("attendanceBatch.enterAnAttendanceSheetName"));
    return;
  }
  if (
    createForm.value.checkInMethod === "Location" &&
    (createForm.value.targetLatitude === null ||
      createForm.value.targetLongitude === null) &&
    !(await captureTeacherLocation())
  )
    return;
  createSubmitting.value = true;
  try {
    const { data } = await http.post("/attendance/sheets", {
      teachingTaskId: selectedTask.value.id,
      name: createForm.value.name,
      attendanceDate: new Date(createForm.value.attendanceDate).toISOString(),
      periodCount: createForm.value.periodCount,
      checkInMethod: createForm.value.checkInMethod,
      checkInDurationMinutes:
        createForm.value.checkInMethod === "Manual"
          ? null
          : createForm.value.checkInDurationMinutes,
      targetLatitude:
        createForm.value.checkInMethod === "Location"
          ? createForm.value.targetLatitude
          : null,
      targetLongitude:
        createForm.value.checkInMethod === "Location"
          ? createForm.value.targetLongitude
          : null,
      locationRadiusMeters:
        createForm.value.checkInMethod === "Location"
          ? createForm.value.locationRadiusMeters
          : null,
    });
    createDialog.value = false;
    ElMessage.success(
      createForm.value.checkInMethod === "Manual"
        ? t("teacherAttendanceScript.attendanceSheetCreated")
        : t("teacherAttendanceScript.checkInStarted"),
    );
    await selectTask(selectedTask.value);
    const createdSheet = sheets.value.find(
      (sheet: any) => sheet.id === data.id,
    );
    if (createdSheet) {
      await selectSheet(createdSheet);
      if (data.checkInMethod === "QrCode") await showQrCode();
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    createSubmitting.value = false;
  }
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

function serverUtcTime(value: string | null | undefined) {
  if (!value) return Number.NaN;
  const normalized = /(?:Z|[+-]\d{2}:\d{2})$/i.test(value)
    ? value
    : `${value}Z`;
  return new Date(normalized).getTime();
}

function formatServerTime(value: string) {
  return new Date(serverUtcTime(value)).toLocaleTimeString(getDisplayLocale(), {
    hour: "2-digit",
    minute: "2-digit",
  });
}

function isCheckInOpen(sheet: any) {
  if (!sheet || !isDraft(sheet.status) || !isOnlineMethod(sheet.checkInMethod))
    return false;
  const start = serverUtcTime(sheet.checkInStartsAt);
  const end = serverUtcTime(sheet.checkInEndsAt);
  return start <= now.value && now.value < end;
}

function remainingLabel(sheet: any) {
  if (!sheet?.checkInEndsAt) return "";
  const remaining = serverUtcTime(sheet.checkInEndsAt) - now.value;
  if (remaining <= 0) return t("teacherAttendanceScript.checkInHasEnded");
  const minutes = Math.floor(remaining / 60000);
  const seconds = Math.floor((remaining % 60000) / 1000);
  return t("teacherAttendanceScript.countdown", {
    minutes,
    seconds: String(seconds).padStart(2, "0"),
  });
}

async function refreshQrCode(showError: boolean) {
  const sheet = sheetDetail.value?.sheet;
  if (!sheet || !isCheckInOpen(sheet)) return false;
  try {
    const { data } = await http.get(
      `/attendance/sheets/${sheet.id}/qr-challenge`,
    );
    const publicBase =
      import.meta.env.VITE_PUBLIC_BASE_URL ?? window.location.origin;
    qrCheckInUrl.value = `${publicBase}/my-attendance?token=${encodeURIComponent(data.token)}`;
    qrDataUrl.value = await QRCode.toDataURL(qrCheckInUrl.value, {
      width: 360,
      margin: 2,
      errorCorrectionLevel: "M",
      color: { dark: "#172b4d", light: "#ffffff" },
    });
    qrChallengeExpiresAt.value = serverUtcTime(data.expiresAt);
    return true;
  } catch (error) {
    if (showError) ElMessage.error(apiErrorMessage(error));
    return false;
  }
}

async function showQrCode() {
  stopQrRefresh();
  if (!(await refreshQrCode(true))) return;
  qrDialog.value = true;
  qrRefreshTimer = window.setInterval(async () => {
    if (!qrDialog.value || !isCheckInOpen(sheetDetail.value?.sheet)) return;
    await refreshQrCode(false);
  }, 10000);
}

function stopQrRefresh() {
  if (qrRefreshTimer) {
    window.clearInterval(qrRefreshTimer);
    qrRefreshTimer = undefined;
  }
}

function qrChallengeRemainingLabel() {
  const seconds = Math.max(
    0,
    Math.ceil((qrChallengeExpiresAt.value - now.value) / 1000),
  );
  return t("teacherAttendanceScript.validSeconds", { seconds });
}

const riskLabels = computed<Record<string, string>>(() => ({
  SharedDevice: t("teacherAttendanceScript.sharedDevice"),
  HighFrequency: t("teacherAttendanceScript.frequentAttempts"),
  RepeatedFailures: t("teacherAttendanceScript.repeatedFailures"),
  MissingDeviceId: t("teacherAttendanceScript.missingDeviceID"),
}));

function devicePlatformLabel(value: string | null | undefined) {
  if (value === "android") return "Android App";
  if (value === "ios") return "iOS App";
  if (value === "web") return t("teacherAttendanceScript.browser");
  return value || t("teacherAttendanceScript.unknownDevice");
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
    qrDialog.value = false;
    stopQrRefresh();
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

async function exportStatistics() {
  if (!selectedTask.value) return;
  try {
    await downloadApiFile(
      `/attendance/tasks/${selectedTask.value.id}/statistics.xlsx`,
      t("teacherAttendanceScript.statisticsFile", {
        number: selectedTask.value.taskNumber,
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

function batchStatus(status: string) {
  if (!sheetDetail.value?.sheet?.records) return;
  sheetDetail.value.sheet.records.forEach((record: any) => {
    record.status = status;
  });
}

function countStatus(status: string) {
  return (
    sheetDetail.value?.sheet?.records?.filter(
      (record: any) => normalizeStatus(record.status) === status,
    ).length ?? 0
  );
}

function distributionClass(status: string | number) {
  return `status-${normalizeStatus(status).toLocaleLowerCase()}`;
}

function formatRate(value: number | null | undefined) {
  return value === null || value === undefined
    ? t("teacherAttendanceScript.notAvailable")
    : `${value.toFixed(1)}%`;
}

function rateClass(value: number | null) {
  if (value === null) return "no-rate";
  if (value < 80) return "low-rate";
  if (value < 90) return "mid-rate";
  return "good-rate";
}

function statusShare(count: number) {
  const total = statistics.value?.summary?.recordCount ?? 0;
  return total > 0 ? `${(count * 100) / total}%` : "0%";
}

function formatChartDate(value: string) {
  return new Intl.DateTimeFormat(getDisplayLocale(), {
    month: "numeric",
    day: "numeric",
  }).format(new Date(value));
}

function disposeCharts() {
  chartInstances.splice(0).forEach((chart) => chart.dispose());
}

function renderStatisticsCharts() {
  disposeCharts();
  if (!statistics.value || statistics.value.summary.submittedSheetCount === 0)
    return;

  const palette = ["#2d8975", "#b34e48", "#c78724", "#79579a", "#718096"];
  if (statusChartEl.value) {
    const chart = echarts.init(statusChartEl.value);
    chart.setOption({
      color: palette,
      tooltip: {
        trigger: "item",
        formatter: `{b}<br/>{c} ${t("teacherAttendanceScript.chartCount")} · {d}%`,
      },
      legend: {
        bottom: 0,
        itemWidth: 10,
        itemHeight: 10,
        textStyle: { color: "#5f6b7a", fontSize: 11 },
      },
      series: [
        {
          name: t("teacherAttendanceScript.attendanceStatus"),
          type: "pie",
          radius: ["54%", "74%"],
          center: ["50%", "44%"],
          avoidLabelOverlap: true,
          label: {
            formatter: "{b}\n{d}%",
            color: "#344054",
            fontSize: 11,
            lineHeight: 16,
          },
          labelLine: { length: 10, length2: 8 },
          data: statistics.value.statusDistribution.map((item: any) => ({
            name: statusLabel(item.status),
            value: item.count,
          })),
        },
      ],
    });
    chartInstances.push(chart);
  }

  if (trendChartEl.value) {
    const chart = echarts.init(trendChartEl.value);
    chart.setOption({
      color: ["#176b87"],
      tooltip: {
        trigger: "axis",
        valueFormatter: (value: any) =>
          value === null
            ? t("teacherAttendanceScript.notAvailable")
            : `${value}%`,
      },
      grid: { left: 42, right: 18, top: 18, bottom: 48 },
      xAxis: {
        type: "category",
        boundaryGap: false,
        data: statistics.value.sessions.map((item: any) =>
          formatChartDate(item.attendanceDate),
        ),
        axisLine: { lineStyle: { color: "#d8dee7" } },
        axisLabel: { color: "#667085", fontSize: 10 },
      },
      yAxis: {
        type: "value",
        min: 0,
        max: 100,
        interval: 25,
        axisLabel: { formatter: "{value}%", color: "#667085", fontSize: 10 },
        splitLine: { lineStyle: { color: "#edf0f4" } },
      },
      series: [
        {
          name: t("teacherAttendanceScript.attendanceRate"),
          type: "line",
          smooth: 0.25,
          symbolSize: 7,
          data: statistics.value.sessions.map(
            (item: any) => item.attendanceRate,
          ),
          lineStyle: { width: 3 },
          areaStyle: { color: "rgba(23, 107, 135, 0.10)" },
        },
      ],
    });
    chartInstances.push(chart);
  }
}

function resizeCharts() {
  chartInstances.forEach((chart) => chart.resize());
}

watch(activeMode, async (mode) => {
  if (mode === "statistics" && selectedTask.value) {
    await loadStatistics();
  } else {
    disposeCharts();
  }
});

watch(locale, async () => {
  if (activeMode.value === "statistics" && statistics.value) {
    await nextTick();
    renderStatisticsCharts();
  }
});

onMounted(async () => {
  window.addEventListener("resize", resizeCharts);
  clockTimer = window.setInterval(() => {
    now.value = Date.now();
  }, 1000);
  terms.value = (await http.get("/base-data/terms")).data;
  termId.value = defaultAcademicTermId(terms.value);
  await loadTasks();
});

onUnmounted(() => {
  window.removeEventListener("resize", resizeCharts);
  if (clockTimer) window.clearInterval(clockTimer);
  stopQrRefresh();
  disposeCharts();
});
</script>

<template>
  <div class="page-stack attendance-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.attendance') }}</span>
        <h2>{{ t("dashboard.admin.actions.attendance.label") }}</h2>
        <p>
          {{
            t(
              "attendanceBatch.takeAttendanceAndMonitorEachStudentSAttendanceInThisCourse",
            )
          }}
        </p>
      </div>
      <el-button :icon="Refresh" @click="() => loadTasks()">{{
        t("businessLabels.refresh")
      }}</el-button>
    </section>

    <section class="attendance-toolbar">
      <el-input
        v-model="taskKeyword"
        clearable
        :placeholder="t('attendanceBatch.courseTaskNumberOrTeachingClass')"
        @keyup.enter="loadTasks(true)"
        @clear="loadTasks(true)"
      />
      <el-select
        v-model="termId"
        clearable
        :placeholder="t('businessLabels.allTerms')"
        @change="loadTasks(true)"
      >
        <el-option
          v-for="term in terms"
          :key="term.id"
          :label="academicTermLabel(term)"
          :value="term.id"
          :class="academicTermOptionClass(term)"
        />
      </el-select>
      <el-input
        v-model="taskClassKeyword"
        clearable
        :placeholder="t('attendanceBatch.administrativeClassMajorOrClassCode')"
        @keyup.enter="loadTasks(true)"
        @clear="loadTasks(true)"
      />
      <el-button :icon="Search" @click="loadTasks(true)">{{
        t("businessLabels.search")
      }}</el-button>
      <el-button :icon="Refresh" @click="resetTaskFilters">{{
        t("businessLabels.reset")
      }}</el-button>
      <span>{{
        t("teacherAttendanceTemplate.countTeachingClasses", {
          count: taskTotal,
        })
      }}</span>
      <el-radio-group v-model="activeMode" class="mode-switch" size="small">
        <el-radio-button value="rollcall">{{
          t("attendanceBatch.attendanceRecords")
        }}</el-radio-button>
        <el-radio-button value="statistics">{{
          t("attendanceBatch.courseStatistics")
        }}</el-radio-button>
      </el-radio-group>
      <el-button v-if="selectedTask" size="small" @click="loadEligibility">{{ t('examEligibility.title') }}</el-button>
    </section>

    <section
      class="attendance-workspace"
      :class="{ 'statistics-mode': activeMode === 'statistics' }"
      v-loading="loading"
    >
      <aside class="attendance-task-list">
        <button
          v-for="task in tasks"
          :key="task.id"
          type="button"
          :class="{
            active: selectedTask?.id === task.id,
            'is-archived': task.status === 'Closed',
          }"
          @click="selectTask(task)"
        >
          <span>{{ task.courseCode }} · {{ task.taskNumber }}</span>
          <b>{{ task.courseName }}</b>
          <small>{{
            t(
              "teacherAttendanceTemplate.termStudentsStudentsSheetsAttendanceSheetsArchived",
              {
                term: task.termName,
                students: task.studentCount,
                sheets: task.sheetCount,
                archived:
                  task.status === "Closed"
                    ? t("teacherAttendanceTemplate.archived")
                    : "",
              },
            )
          }}</small>
        </button>
        <el-empty
          v-if="!tasks.length"
          :description="
            t('attendanceBatch.noTeachingClassesAreAvailableForAttendance')
          "
        />
        <el-pagination
          v-if="taskTotal > taskPageSize"
          small
          background
          layout="prev, pager, next"
          :current-page="taskPage"
          :page-size="taskPageSize"
          :total="taskTotal"
          @current-change="
            (page: number) => {
              taskPage = page;
              loadTasks();
            }
          "
        />
      </aside>

      <template v-if="activeMode === 'rollcall'">
        <main class="attendance-detail">
          <template v-if="!selectedTask">
            <el-empty :description="t('teacherRoster.selectTask')" />
          </template>
          <template v-else>
            <header class="attendance-subhead">
              <div>
                <strong>{{ selectedTask.courseName }}</strong>
                <span>{{
                  t("teacherAttendanceTemplate.taskCountStudents", {
                    task: selectedTask.taskNumber,
                    count: selectedTask.studentCount,
                  })
                }}</span>
              </div>
              <el-button
                type="primary"
                :icon="Plus"
                :disabled="selectedTask.status !== 'Published'"
                @click="openCreate"
                >{{ t("attendanceBatch.newAttendanceSheet") }}</el-button
              >
            </header>
            <div class="attendance-sheet-filters">
              <el-input
                v-model="sheetKeyword"
                clearable
                :placeholder="t('attendanceBatch.attendanceSheetNameOrNotes')"
                @keyup.enter="loadSheets(true)"
                @clear="loadSheets(true)"
              />
              <el-select
                v-model="sheetStatus"
                clearable
                :placeholder="t('businessLabels.allStatus')"
                @change="loadSheets(true)"
              >
                <el-option :label="t('businessLabels.draft')" value="Draft" />
                <el-option
                  :label="t('attendanceBatch.submitted')"
                  value="Submitted"
                />
              </el-select>
              <el-select
                v-model="sheetMethod"
                clearable
                :placeholder="t('otherExams.allMetrics')"
                @change="loadSheets(true)"
              >
                <el-option
                  :label="t('attendanceBatch.teacherRollCall')"
                  value="Manual"
                />
                <el-option
                  :label="t('attendanceBatch.qrCheckIn')"
                  value="QrCode"
                />
                <el-option
                  :label="t('attendanceBatch.locationCheckIn')"
                  value="Location"
                />
              </el-select>
              <el-button :icon="Search" @click="loadSheets(true)">{{
                t("businessLabels.filter")
              }}</el-button>
              <el-button :icon="Refresh" @click="resetSheetFilters">{{
                t("businessLabels.reset")
              }}</el-button>
            </div>
            <div class="attendance-sheet-list">
              <button
                v-for="sheet in sheets"
                :key="sheet.id"
                type="button"
                :class="{ active: selectedSheet?.id === sheet.id }"
                @click="selectSheet(sheet)"
              >
                <div>
                  <b>
                    {{ sheet.name }}
                    <span
                      v-if="isOnlineMethod(sheet.checkInMethod)"
                      class="method-mark"
                      >{{ methodLabel(sheet.checkInMethod) }}</span
                    >
                  </b>
                  <span>{{
                    new Date(sheet.attendanceDate).toLocaleDateString(
                      getDisplayLocale(),
                    )
                  }}</span>
                </div>
                <div class="sheet-stats">
                  <span
                    v-if="isOnlineMethod(sheet.checkInMethod)"
                    class="checked-in"
                    >{{ t("studentAttendanceExtra.checkedIn") }}
                    {{ sheet.checkedInCount }}</span
                  >
                  <span class="present"
                    >{{ t("businessLabels.present") }}
                    {{ sheet.presentCount }}</span
                  >
                  <span class="absent" v-if="sheet.absentCount"
                    >{{ t("businessLabels.absent") }}
                    {{ sheet.absentCount }}</span
                  >
                  <span class="late" v-if="sheet.lateCount"
                    >{{ t("businessLabels.late") }} {{ sheet.lateCount }}</span
                  >
                  <span class="leave" v-if="sheet.leaveCount"
                    >{{ t("businessLabels.leave") }}
                    {{ sheet.leaveCount }}</span
                  >
                </div>
                <i>{{
                  isSubmitted(sheet.status)
                    ? t("experimentGradeTemplate.submitted")
                    : t("adjustmentBatch.draft")
                }}</i>
                <el-button
                  v-if="isDraft(sheet.status)"
                  link
                  type="danger"
                  size="small"
                  @click.stop="removeSheet(sheet)"
                  >{{ t("businessLabels.delete") }}</el-button
                >
              </button>
              <el-empty
                v-if="!sheets.length"
                :description="
                  t(
                    'attendanceBatch.noAttendanceSheetsYetUseTheButtonAboveToCreateOne',
                  )
                "
              />
            </div>
            <el-pagination
              v-if="sheetTotal > sheetPageSize"
              small
              background
              layout="total, prev, pager, next"
              :current-page="sheetPage"
              :page-size="sheetPageSize"
              :total="sheetTotal"
              @current-change="
                (page: number) => {
                  sheetPage = page;
                  loadSheets();
                }
              "
            />
          </template>
        </main>

        <aside
          v-if="sheetDetail"
          class="attendance-panel"
          v-loading="detailLoading"
        >
          <header>
            <div>
              <strong>{{ sheetDetail.sheet.name }}</strong>
              <span
                >{{ sheetDetail.sheet.courseCode }} ·
                {{ sheetDetail.sheet.taskNumber }}</span
              >
              <small>
                {{
                  new Date(sheetDetail.sheet.attendanceDate).toLocaleDateString(
                    getDisplayLocale(),
                  )
                }}
                · {{ methodLabel(sheetDetail.sheet.checkInMethod) }} ·
                {{
                  isSubmitted(sheetDetail.sheet.status)
                    ? t("experimentGradeTemplate.submitted")
                    : t("adjustmentBatch.draft")
                }}
              </small>
            </div>
            <div class="panel-actions">
              <el-button v-if="sheetDetail.canManagePeriods" size="small" @click="changePeriodCount">{{ t('examEligibility.periodEdit', { count: sheetDetail.sheet.periodCount }) }}</el-button>
              <el-button
                v-if="
                  sheetDetail.canEdit &&
                  isQrCode(sheetDetail.sheet.checkInMethod)
                "
                size="small"
                :icon="Grid"
                @click="showQrCode"
                >{{ t("attendanceBatch.showCheckInCode") }}</el-button
              >
              <el-button
                v-if="sheetDetail.canEdit && isCheckInOpen(sheetDetail.sheet)"
                size="small"
                type="warning"
                plain
                @click="closeCheckIn"
                >{{ t("attendanceBatch.endEarly") }}</el-button
              >
              <el-button
                v-if="sheetDetail.canEdit"
                size="small"
                :icon="Upload"
                @click="chooseImportFile"
                >{{ t("attendanceBatch.importExcel") }}</el-button
              >
              <input
                ref="fileInput"
                class="visually-hidden"
                type="file"
                accept=".xlsx"
                @change="handleImport"
              />
              <el-button size="small" :icon="Download" @click="exportSheet">{{
                t("teacherRoster.export")
              }}</el-button>
              <el-button
                v-if="sheetDetail.canEdit"
                type="primary"
                size="small"
                :icon="Check"
                @click="saveRecords"
                >{{ t("businessLabels.save") }}</el-button
              >
              <el-button
                v-if="sheetDetail.canEdit"
                type="success"
                size="small"
                @click="submitSheet"
                >{{ t("businessLabels.submit") }}</el-button
              >
            </div>
          </header>
          <div
            v-if="isOnlineMethod(sheetDetail.sheet.checkInMethod)"
            class="check-in-console"
            :class="{ open: isCheckInOpen(sheetDetail.sheet) }"
          >
            <div class="check-in-signal">
              <span />
              {{
                isCheckInOpen(sheetDetail.sheet)
                  ? t("teacherAttendanceTemplate.checkInInProgress")
                  : t("studentAttendanceExtra.checkInEnded")
              }}
            </div>
            <strong>
              {{ sheetDetail.sheet.checkedInCount }}
              <small>{{
                t("teacherAttendanceTemplate.countStudentsCheckedIn", {
                  count: sheetDetail.sheet.records.length,
                })
              }}</small>
            </strong>
            <p>
              <Clock />
              {{ remainingLabel(sheetDetail.sheet) }}
              <template v-if="sheetDetail.sheet.locationRadiusMeters">
                {{
                  t(
                    "teacherAttendanceTemplate.validWithinRadiusMOfTheCheckInPoint",
                    { radius: sheetDetail.sheet.locationRadiusMeters },
                  )
                }}
              </template>
            </p>
            <p
              v-if="sheetDetail.sheet.riskSummary?.riskStudentCount"
              class="risk-summary"
            >
              <Warning />
              {{
                t(
                  "teacherAttendanceTemplate.riskStudentsHaveCheckInRiskSignalsIncludingSharedSharingDevices",
                  {
                    risk: sheetDetail.sheet.riskSummary.riskStudentCount,
                    shared:
                      sheetDetail.sheet.riskSummary.sharedDeviceStudentCount,
                  },
                )
              }}
            </p>
          </div>
          <div v-if="sheetDetail.canEdit" class="batch-row">
            <span>{{ t("attendanceBatch.setInBulk") }}</span>
            <el-button size="small" @click="batchStatus('Present')">{{
              t("attendanceBatch.markAllPresent")
            }}</el-button>
            <el-button size="small" @click="batchStatus('Absent')">{{
              t("attendanceBatch.markAllAbsent")
            }}</el-button>
            <el-button size="small" @click="batchStatus('Late')">{{
              t("attendanceBatch.markAllLate")
            }}</el-button>
            <small>{{
              t(
                "teacherAttendanceTemplate.presentPresentAbsentAbsentLateLateLeaveLeaveExemptExcused",
                {
                  present: countStatus("Present"),
                  absent: countStatus("Absent"),
                  late: countStatus("Late"),
                  leave: countStatus("Leave"),
                  excused: countStatus("Excused"),
                },
              )
            }}</small>
          </div>
          <el-table
            :data="sheetDetail.sheet.records"
            class="data-table"
            size="small"
          >
            <el-table-column
              :label="t('businessLabels.studentNumber')"
              width="120"
            >
              <template #default="{ row }"
                ><span class="registry-number">{{
                  row.studentNumber
                }}</span></template
              >
            </el-table-column>
            <el-table-column :label="t('businessLabels.name')" min-width="110">
              <template #default="{ row }">
                <span>{{ row.name }}</span>
                <el-tag
                  v-if="row.isExempt"
                  size="small"
                  type="success"
                  class="student-flag"
                  >{{ t("attendanceBatch.exempt") }}</el-tag
                >
                <el-tag
                  v-if="row.isDeferred"
                  size="small"
                  type="warning"
                  class="student-flag"
                  >{{ t("studentCurriculum.examStatuses.Deferred") }}</el-tag
                >
              </template>
            </el-table-column>
            <el-table-column
              :label="t('businessLabels.attendance')"
              width="110"
            >
              <template #default="{ row }">
                <el-select
                  v-if="sheetDetail.canEdit"
                  v-model="row.status"
                  size="small"
                >
                  <el-option
                    v-for="option in statusOptions"
                    :key="option.value"
                    :label="option.label"
                    :value="option.value"
                  />
                </el-select>
                <span v-else>{{ statusLabel(row.status) }}</span>
              </template>
            </el-table-column>
            <el-table-column
              v-if="isOnlineMethod(sheetDetail.sheet.checkInMethod)"
              :label="t('attendanceBatch.selfCheckIn')"
              min-width="250"
            >
              <template #default="{ row }">
                <div v-if="row.checkInAt" class="record-check-in">
                  <b>{{ methodLabel(row.checkedInMethod) }}</b>
                  <span>{{ formatServerTime(row.checkInAt) }}</span>
                  <small v-if="row.checkInDistanceMeters !== null">
                    {{
                      t("teacherAttendanceTemplate.distanceMFromCheckInPoint", {
                        distance: Math.round(row.checkInDistanceMeters),
                      })
                    }}
                  </small>
                  <small v-if="row.checkInAudit">
                    {{ devicePlatformLabel(row.checkInAudit.devicePlatform) }}
                    {{
                      t("teacherAttendanceTemplate.deviceDevice", {
                        device:
                          row.checkInAudit.deviceCode ||
                          t("teacherAttendanceTemplate.unknown"),
                      })
                    }}
                  </small>
                  <small v-if="row.checkInAudit?.ipAddress">
                    {{ t('displayLabels.ip') }} {{ row.checkInAudit.ipAddress }}
                    <template v-if="row.checkInAudit.sameIpStudentCount > 1">
                      {{
                        t(
                          "teacherAttendanceTemplate.countStudentsShareThisIP",
                          { count: row.checkInAudit.sameIpStudentCount },
                        )
                      }}
                    </template>
                  </small>
                  <div v-if="row.riskFlags?.length" class="check-in-risks">
                    <el-tag
                      v-for="flag in row.riskFlags"
                      :key="flag"
                      size="small"
                      type="danger"
                      >{{ riskLabels[flag] || flag }}</el-tag
                    >
                  </div>
                  <small v-if="row.failedAttemptCount">
                    {{
                      t(
                        "teacherAttendanceTemplate.attemptsAttemptsFailedFailed",
                        {
                          attempts: row.attemptCount,
                          failed: row.failedAttemptCount,
                        },
                      )
                    }}
                  </small>
                </div>
                <span v-else class="muted-cell">{{
                  t("attendanceBatch.notCheckedIn")
                }}</span>
              </template>
            </el-table-column>
            <el-table-column :label="t('businessLabels.notes')" min-width="120">
              <template #default="{ row }">
                <el-input
                  v-if="sheetDetail.canEdit"
                  v-model="row.notes"
                  size="small"
                  maxlength="300"
                />
                <span v-else>{{ row.notes || "—" }}</span>
              </template>
            </el-table-column>
          </el-table>
        </aside>
      </template>

      <main v-else class="attendance-statistics" v-loading="statisticsLoading">
        <el-empty
          v-if="!selectedTask"
          :description="
            t('attendanceBatch.selectATeachingClassToViewStatistics')
          "
        />
        <template v-else-if="statistics">
          <header class="statistics-head">
            <div>
              <span>{{ t("attendanceBatch.courseAttendanceRecord") }}</span>
              <strong>{{ statistics.course.courseName }}</strong>
              <small
                >{{ statistics.course.courseCode }} ·
                {{ statistics.course.taskNumber }} ·
                {{ statistics.course.termName }}</small
              >
            </div>
            <el-button
              :icon="Download"
              type="primary"
              plain
              @click="exportStatistics"
            >
              {{ t("attendanceBatch.exportStatisticsToExcel") }}
            </el-button>
          </header>

          <section class="summary-ledger">
            <div class="rate-signal">
              <span>{{
                t("attendanceBatch.overallCourseAttendanceRate")
              }}</span>
              <strong>{{
                formatRate(statistics.summary.overallAttendanceRate)
              }}</strong>
              <small>{{
                t("attendanceBatch.presentAndLateBothCountAsAttendance")
              }}</small>
            </div>
            <div class="summary-facts">
              <div>
                <b>{{ statistics.summary.studentCount }}</b
                ><span>{{ t("attendanceBatch.students") }}</span>
              </div>
              <div>
                <b>{{ statistics.summary.submittedSheetCount }}</b
                ><span>{{ t("attendanceBatch.submittedSessions") }}</span>
              </div>
              <div>
                <b>{{ statistics.summary.perfectAttendanceCount }}</b
                ><span>{{
                  t("attendanceBatch.studentsWithPerfectAttendance")
                }}</span>
              </div>
              <div>
                <b>{{ statistics.summary.abnormalStudentCount }}</b
                ><span>{{ t("attendanceBatch.studentsAbsentOrLate") }}</span>
              </div>
            </div>
            <div
              class="status-rail"
              :aria-label="t('attendanceBatch.attendanceStatusDistribution')"
            >
              <span
                v-for="item in statistics.statusDistribution"
                :key="item.status"
                :class="distributionClass(item.status)"
                :style="{ width: statusShare(item.count) }"
                :title="
                  t('teacherAttendanceTemplate.labelCountRecords', {
                    label: statusLabel(item.status),
                    count: item.count,
                  })
                "
              />
            </div>
            <p>
              {{
                t(
                  "attendanceBatch.onlySubmittedSessionsAreCountedExemptStudentsAreExcludedFromRequiredAttendanceLeaveCountsAsRequiredButNotAttended",
                )
              }}
            </p>
          </section>

          <template v-if="statistics.summary.submittedSheetCount > 0">
            <section class="statistics-charts">
              <article>
                <header>
                  <strong>{{
                    t("teacherAttendanceTemplate.attendanceStatusDistribution")
                  }}</strong>
                  <span>{{
                    t("teacherAttendanceTemplate.countRecordsTotal", {
                      count: statistics.summary.recordCount,
                    })
                  }}</span>
                </header>
                <div ref="statusChartEl" class="statistics-chart" />
              </article>
              <article>
                <header>
                  <strong>{{
                    t("teacherAttendanceTemplate.attendanceRateBySession")
                  }}</strong>
                  <span>{{
                    t("teacherAttendanceTemplate.shownInAttendanceDateOrder")
                  }}</span>
                </header>
                <div ref="trendChartEl" class="statistics-chart" />
              </article>
            </section>
          </template>
          <div v-else class="statistics-empty">
            <strong>{{
              t("teacherAttendanceTemplate.noStatisticsAvailableYet")
            }}</strong>
            <span>{{
              t(
                "teacherAttendanceTemplate.statusDistributionAndAttendanceTrendsAppearAfterTheFirstSheetIsSubmitted",
              )
            }}</span>
          </div>

          <section class="student-statistics">
            <header>
              <div>
                <strong>{{
                  t("teacherAttendanceTemplate.studentAttendanceDetails")
                }}</strong>
                <span>{{
                  t(
                    "teacherAttendanceTemplate.showingShownTotalStudentsLowestAttendanceFirst",
                    {
                      shown: filteredStudents.length,
                      total: statistics.students.length,
                    },
                  )
                }}</span>
              </div>
              <div class="student-filters">
                <el-input
                  v-model="studentKeyword"
                  :prefix-icon="Search"
                  clearable
                  :placeholder="t('batchBusiness.searchStudentNumberOrName')"
                />
                <el-select
                  v-model="classFilter"
                  clearable
                  :placeholder="t('businessLabels.allClasses')"
                >
                  <el-option
                    v-for="name in classOptions"
                    :key="name"
                    :label="name"
                    :value="name"
                  />
                </el-select>
                <el-select
                  v-model="attentionFilter"
                  clearable
                  :placeholder="t('batchBusiness.allStudents')"
                >
                  <el-option
                    :label="t('attendanceBatch.studentsAbsentOrLate')"
                    value="abnormal"
                  />
                  <el-option
                    :label="t('batchBusiness.attendanceBelow90')"
                    value="below90"
                  />
                </el-select>
              </div>
            </header>
            <el-table :data="filteredStudents" size="small" max-height="520">
              <el-table-column
                prop="studentNumber"
                :label="t('businessLabels.studentNumber')"
                width="128"
                fixed
              >
                <template #default="{ row }">
                  <span class="registry-number">{{ row.studentNumber }}</span>
                </template>
              </el-table-column>
              <el-table-column
                prop="studentName"
                :label="t('businessLabels.name')"
                width="105"
                fixed
              />
              <el-table-column
                prop="className"
                :label="t('businessLabels.administrativeClass')"
                min-width="145"
                show-overflow-tooltip
              />
              <el-table-column
                :label="t('batchBusiness.attendanceRate')"
                min-width="180"
                sortable
                :sort-method="
                  (a: any, b: any) =>
                    (a.attendanceRate ?? 101) - (b.attendanceRate ?? 101)
                "
              >
                <template #default="{ row }">
                  <div
                    class="student-rate"
                    :class="rateClass(row.attendanceRate)"
                  >
                    <div>
                      <span :style="{ width: `${row.attendanceRate ?? 0}%` }" />
                    </div>
                    <b>{{ formatRate(row.attendanceRate) }}</b>
                  </div>
                </template>
              </el-table-column>
              <el-table-column
                prop="presentCount"
                :label="t('businessLabels.present')"
                width="72"
                sortable
              />
              <el-table-column
                prop="absentCount"
                :label="t('businessLabels.absent')"
                width="76"
                sortable
              >
                <template #default="{ row }">
                  <el-tag v-if="row.absentCount" size="small" type="danger">{{
                    row.absentCount
                  }}</el-tag>
                  <span v-else>0</span>
                </template>
              </el-table-column>
              <el-table-column
                prop="lateCount"
                :label="t('businessLabels.late')"
                width="76"
                sortable
              >
                <template #default="{ row }">
                  <el-tag v-if="row.lateCount" size="small" type="warning">{{
                    row.lateCount
                  }}</el-tag>
                  <span v-else>0</span>
                </template>
              </el-table-column>
              <el-table-column
                prop="leaveCount"
                :label="t('businessLabels.leave')"
                width="72"
                sortable
              />
              <el-table-column
                prop="excusedCount"
                :label="t('attendanceBatch.exempt')"
                width="72"
                sortable
              />
              <el-table-column
                prop="requiredCount"
                :label="t('batchBusiness.requiredAttendance')"
                width="72"
                sortable
              />
            </el-table>
          </section>
        </template>
      </main>
    </section>

    <el-dialog v-model="eligibilityDialog" :title="t('examEligibility.title')" width="900px">
      <p>{{ t('examEligibility.explanation') }}</p>
      <el-table :data="eligibilityRows" max-height="500">
        <el-table-column prop="studentNumber" :label="t('businessLabels.studentNumber')" width="125" />
        <el-table-column prop="name" :label="t('businessLabels.name')" width="100" />
        <el-table-column prop="className" :label="t('businessLabels.administrativeClass')" min-width="120" />
        <el-table-column :label="t('examEligibility.hours')" width="175"><template #default="{ row }">{{ row.absentPeriods }} / {{ row.leavePeriods }} / {{ row.totalHours }}</template></el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="130"><template #default="{ row }">{{ t(row.cancelled === true ? 'examEligibility.cancelled' : row.cancelled === false ? 'examEligibility.exempted' : row.eligibleForReview ? 'examEligibility.pending' : 'examEligibility.normal') }}</template></el-table-column>
        <el-table-column :label="t('businessLabels.actions')" width="180"><template #default="{ row }"><el-button v-if="row.eligibleForReview && row.cancelled !== true" link type="danger" @click="reviewEligibility(row, true)">{{ t('examEligibility.cancel') }}</el-button><el-button v-if="row.eligibleForReview || row.cancelled === true" link type="primary" @click="reviewEligibility(row, false)">{{ t('examEligibility.restore') }}</el-button></template></el-table-column>
      </el-table>
    </el-dialog>
    <el-dialog
      v-model="createDialog"
      :title="t('batchBusiness.startClassroomAttendance')"
      width="620px"
    >
      <el-form label-position="top">
        <el-form-item :label="t('batchBusiness.attendanceName')" required>
          <el-input
            v-model="createForm.name"
            :placeholder="
              t('teacherAttendanceTemplate.forExampleWeek3RollCall')
            "
            maxlength="120"
          />
        </el-form-item>
        <el-form-item :label="t('batchBusiness.attendanceDate')" required>
          <el-date-picker
            v-model="createForm.attendanceDate"
            value-format="YYYY-MM-DD"
            class="full-width"
          />
        </el-form-item>
        <el-form-item :label="t('examEligibility.periods')" required>
          <el-input-number v-model="createForm.periodCount" :min="1" :max="24" />
        </el-form-item>
        <el-form-item :label="t('batchBusiness.checkInMethod')" required>
          <div class="method-options">
            <button
              v-for="method in [
                {
                  value: 'Manual',
                  icon: Check,
                  name: t('teacherAttendanceTemplate.teacherRollCall'),
                  hint: t(
                    'teacherAttendanceTemplate.confirmIndividuallyChangesAreAllowed',
                  ),
                },
                {
                  value: 'QrCode',
                  icon: Grid,
                  name: t('teacherAttendanceTemplate.qrCheckIn'),
                  hint: t(
                    'teacherAttendanceTemplate.displayAQRCodeForStudentsToSignIn',
                  ),
                },
                {
                  value: 'Location',
                  icon: Location,
                  name: t('teacherAttendanceTemplate.locationCheckIn'),
                  hint: t(
                    'teacherAttendanceTemplate.checkInWithinTheSpecifiedRadius',
                  ),
                },
              ]"
              :key="method.value"
              type="button"
              :class="{ active: createForm.checkInMethod === method.value }"
              @click="createForm.checkInMethod = method.value"
            >
              <el-icon><component :is="method.icon" /></el-icon>
              <b>{{ method.name }}</b>
              <span>{{ method.hint }}</span>
            </button>
          </div>
        </el-form-item>
        <div
          v-if="createForm.checkInMethod !== 'Manual'"
          class="online-settings"
        >
          <el-form-item :label="t('batchBusiness.checkInDuration')" required>
            <el-input-number
              v-model="createForm.checkInDurationMinutes"
              :min="1"
              :max="180"
              :step="5"
              controls-position="right"
            />
            <span class="field-unit">{{ t("workflowBatch.minutes") }}</span>
          </el-form-item>
          <template v-if="createForm.checkInMethod === 'Location'">
            <el-form-item :label="t('batchBusiness.validRadius')" required>
              <el-input-number
                v-model="createForm.locationRadiusMeters"
                :min="20"
                :max="1000"
                :step="10"
                controls-position="right"
              />
              <span class="field-unit">{{
                t("teacherAttendanceTemplate.m")
              }}</span>
            </el-form-item>
            <div class="location-anchor">
              <div>
                <Location />
                <p>
                  <b>{{
                    t(
                      "teacherAttendanceTemplate.useTheTeacherSCurrentLocationAsTheCheckInPoint",
                    )
                  }}</b>
                  <span v-if="createForm.targetLatitude !== null">
                    {{
                      t(
                        "teacherAttendanceTemplate.locatedAccuracyApproximatelyAccuracyM",
                        { accuracy: createForm.locationAccuracyMeters },
                      )
                    }}
                  </span>
                  <span v-else>
                    {{
                      isNativeApp
                        ? t(
                            "teacherAttendanceTemplate.allowPreciseLocationAccessBeforeCreating",
                          )
                        : t(
                            "teacherAttendanceTemplate.ifThisComputerHasNoLocationServiceUseTheTeacherMobileApp",
                          )
                    }}
                  </span>
                </p>
              </div>
              <el-button
                :loading="teacherLocationLoading"
                @click="captureTeacherLocation"
                >{{
                  createForm.targetLatitude === null
                    ? t("teacherAttendanceTemplate.getLocation")
                    : t("teacherAttendanceTemplate.refreshLocation")
                }}</el-button
              >
            </div>
          </template>
        </div>
      </el-form>
      <template #footer>
        <el-button @click="createDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button
          type="primary"
          :loading="createSubmitting"
          @click="createSheet"
          >{{
            createForm.checkInMethod === "Manual"
              ? t("teacherAttendanceTemplate.createAttendanceSheet")
              : t("teacherAttendanceTemplate.startCheckInNow")
          }}</el-button
        >
      </template>
    </el-dialog>

    <el-dialog
      v-model="qrDialog"
      class="qr-dialog"
      :title="t('batchBusiness.classroomQRCheckIn')"
      width="520px"
      align-center
      @closed="stopQrRefresh"
    >
      <div v-if="sheetDetail" class="qr-stage">
        <div class="qr-course">
          <span
            >{{ sheetDetail.sheet.courseCode }} ·
            {{ sheetDetail.sheet.taskNumber }}</span
          >
          <strong>{{ sheetDetail.sheet.name }}</strong>
          <small>{{ sheetDetail.sheet.courseName }}</small>
        </div>
        <img
          :src="qrDataUrl"
          :alt="t('batchBusiness.classroomCheckInQRCode')"
        />
        <div
          class="qr-status"
          :class="{ ended: !isCheckInOpen(sheetDetail.sheet) }"
        >
          <span />
          {{
            isCheckInOpen(sheetDetail.sheet)
              ? t("teacherAttendanceTemplate.dynamicQRCodeRemaining", {
                  remaining: qrChallengeRemainingLabel(),
                })
              : t("teacherAttendanceTemplate.thisCheckInHasEnded")
          }}
        </div>
        <p>
          {{
            t(
              "teacherAttendanceTemplate.theQRCodeRefreshesEvery10SecondsExpiredScreenshotsAndOldLinksCannotBeUsed",
            )
          }}
        </p>
      </div>
      <template #footer>
        <el-button
          v-if="sheetDetail && isCheckInOpen(sheetDetail.sheet)"
          type="warning"
          plain
          @click="closeCheckIn"
          >{{ t("teacherAttendanceTemplate.endCheckInEarly") }}</el-button
        >
        <el-button type="primary" @click="qrDialog = false">{{
          t("teacherAttendanceTemplate.done")
        }}</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.attendance-toolbar {
  min-height: 56px;
  padding: 10px 16px;
  display: flex;
  align-items: center;
  gap: 12px;
  border: 1px solid var(--line);
  background: var(--surface-muted);
}
.attendance-toolbar .el-input,
.attendance-toolbar .el-select {
  width: 220px;
}
.attendance-toolbar > span {
  color: var(--muted);
  font-size: 12px;
}
.mode-switch {
  margin-left: auto;
}
.attendance-workspace {
  display: grid;
  grid-template-columns: 260px minmax(0, 1fr) 420px;
  min-height: 500px;
  border: 1px solid var(--line);
  background: white;
}
.attendance-workspace.statistics-mode {
  grid-template-columns: 260px minmax(0, 1fr);
}
.attendance-task-list {
  border-right: 1px solid var(--line);
  overflow-y: auto;
  max-height: 720px;
}
.attendance-task-list button {
  display: grid;
  gap: 3px;
  width: 100%;
  padding: 12px 14px;
  border: none;
  border-bottom: 1px solid var(--line);
  background: none;
  cursor: pointer;
  text-align: left;
  transition: background 0.15s;
}
.attendance-task-list button:hover {
  background: var(--surface-muted);
}
.attendance-task-list button.active {
  padding-left: 11px;
  color: var(--indigo);
  background: var(--selection-surface);
  border-left: 3px solid var(--selection-border);
}
.attendance-task-list button.is-archived {
  color: var(--muted);
  background: var(--surface-muted);
}
.attendance-task-list button > span {
  color: #00665e;
  font:
    700 10px/1.2 Consolas,
    monospace;
}
.attendance-task-list button > b {
  font-size: 13px;
}
.attendance-task-list button > small {
  color: var(--muted);
  font-size: 10px;
}
.attendance-detail {
  display: flex;
  flex-direction: column;
  min-width: 0;
  border-right: 1px solid var(--line);
}
.attendance-subhead {
  padding: 14px 18px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.attendance-subhead strong {
  font-size: 15px;
}
.attendance-subhead span {
  color: var(--muted);
  font-size: 11px;
  display: block;
}
.attendance-sheet-list {
  flex: 1;
  overflow-y: auto;
}
.attendance-sheet-filters {
  display: flex;
  gap: 8px;
  padding: 10px 14px;
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.attendance-sheet-filters .el-input {
  flex: 1;
  min-width: 140px;
}
.attendance-sheet-filters .el-select {
  width: 115px;
}
.attendance-task-list :deep(.el-pagination),
.attendance-detail :deep(.el-pagination) {
  justify-content: center;
  padding: 10px;
  border-top: 1px solid var(--line);
}
.attendance-sheet-list > button {
  width: 100%;
  padding: 12px 16px;
  border: none;
  border-bottom: 1px solid var(--line);
  background: none;
  cursor: pointer;
  text-align: left;
  display: grid;
  gap: 6px;
  transition: background 0.15s;
}
.attendance-sheet-list > button:hover {
  background: var(--surface-muted);
}
.attendance-sheet-list > button.active {
  padding-left: 13px;
  color: var(--indigo);
  background: var(--selection-surface);
  border-left: 3px solid var(--selection-border);
}
.attendance-sheet-list > button > div {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
}
.attendance-sheet-list > button b {
  font-size: 14px;
}
.attendance-sheet-list > button span {
  color: var(--muted);
  font-size: 11px;
}
.method-mark {
  margin-left: 5px;
  padding: 2px 5px;
  color: #176b87 !important;
  font-size: 9px !important;
  font-weight: 700;
  vertical-align: middle;
  border: 1px solid #b9d5dc;
  background: #edf7f8;
}
.attendance-sheet-list > button i {
  color: var(--indigo);
  font-size: 10px;
  font-weight: 700;
  font-style: normal;
}
.sheet-stats {
  display: flex;
  gap: 8px;
  flex-wrap: wrap;
}
.sheet-stats span {
  font-size: 10px !important;
  font-weight: 700;
}
.sheet-stats .present {
  color: #2d8975;
}
.sheet-stats .checked-in {
  color: #176b87;
}
.sheet-stats .absent {
  color: #b34e48;
}
.sheet-stats .late {
  color: #c78724;
}
.sheet-stats .leave {
  color: #79579a;
}
.attendance-panel {
  overflow-y: auto;
  max-height: 720px;
}
.attendance-panel > header {
  padding: 14px 16px;
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.attendance-panel > header strong {
  font-size: 15px;
  display: block;
}
.attendance-panel > header span {
  color: var(--muted);
  font-size: 10px;
}
.attendance-panel > header small {
  color: var(--indigo);
  font-size: 10px;
  display: block;
}
.panel-actions {
  display: flex;
  gap: 6px;
  margin-top: 8px;
  flex-wrap: wrap;
}
.check-in-console {
  padding: 13px 15px;
  display: grid;
  gap: 4px;
  color:var(--muted);
  border-bottom: 1px solid var(--line);
  background: var(--surface-muted);
}
.check-in-console.open {
  color: #d8f4ec;
  border-color: #21506d;
  background: #17395e;
}
.check-in-signal {
  display: flex;
  align-items: center;
  gap: 7px;
  font-size: 10px;
  font-weight: 800;
  letter-spacing: 0.08em;
}
.check-in-signal > span,
.qr-status > span {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: #94a3b8;
}
.check-in-console.open .check-in-signal > span,
.qr-status:not(.ended) > span {
  background: #4fe0b1;
  box-shadow: 0 0 0 4px rgba(79, 224, 177, 0.14);
}
.check-in-console > strong {
  color:var(--ink);
  font:
    700 30px/1.1 "Arial Narrow",
    "Microsoft YaHei",
    sans-serif;
}
.check-in-console.open > strong {
  color: white;
}
.check-in-console > strong small {
  font-size: 11px;
  font-weight: 500;
}
.check-in-console > p {
  margin: 0;
  display: flex;
  align-items: center;
  gap: 5px;
  font-size: 10px;
}
.check-in-console > p svg {
  width: 12px;
}
.batch-row {
  padding: 8px 14px;
  display: flex;
  align-items: center;
  gap: 6px;
  border-bottom: 1px solid var(--line);
  background: var(--surface);
}
.batch-row > span {
  font-size: 11px;
  color: var(--muted);
}
.batch-row > small {
  margin-left: auto;
  font-size: 10px;
  color: var(--muted);
}
.student-flag {
  margin-left: 4px;
}
.record-check-in {
  display: grid;
  gap: 1px;
  line-height: 1.25;
}
.record-check-in b {
  color: #176b87;
  font-size: 10px;
}
.record-check-in span,
.record-check-in small,
.muted-cell {
  color: var(--muted);
  font-size: 10px;
}
.check-in-risks {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  margin-top: 3px;
}
.check-in-risks :deep(.el-tag) {
  height: 19px;
  font-size: 9px;
}
.risk-summary {
  color: #ffdbb0 !important;
  font-weight: 700;
}
.full-width {
  width: 100%;
}

.method-options {
  width: 100%;
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 8px;
}
.method-options > button {
  min-width: 0;
  padding: 13px 10px;
  display: grid;
  grid-template-columns: 28px minmax(0, 1fr);
  gap: 2px 7px;
  color: var(--indigo);
  text-align: left;
  border: 1px solid #d8dee7;
  background: white;
  cursor: pointer;
}
.method-options > button:hover {
  border-color: #87aeb9;
}
.method-options > button.active {
  color: var(--indigo);
  border-color: var(--selection-border);
  box-shadow: inset 0 -3px var(--selection-border);
  background: var(--selection-surface);
}
.method-options .el-icon {
  grid-row: 1 / 3;
  width: 28px;
  height: 28px;
  color: #176b87;
  font-size: 19px;
  background: #e7f2f4;
}
.method-options b {
  font-size: 12px;
}
.method-options span {
  overflow: hidden;
  color: var(--text-subtle);
  font-size: 9px;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.online-settings {
  padding: 13px 15px;
  display: grid;
  grid-template-columns: repeat(2, 1fr);
  gap: 0 16px;
  border: 1px solid var(--line);
  background: var(--surface-muted);
}
.online-settings :deep(.el-form-item) {
  margin-bottom: 10px;
}
.field-unit {
  margin-left: 8px;
  color: var(--muted);
  font-size: 11px;
}
.location-anchor {
  grid-column: 1 / -1;
  padding-top: 10px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 14px;
  border-top: 1px solid var(--line);
}
.location-anchor > div {
  min-width: 0;
  display: flex;
  align-items: center;
  gap: 9px;
}
.location-anchor svg {
  width: 22px;
  color: #176b87;
  flex: 0 0 auto;
}
.location-anchor p {
  margin: 0;
  display: grid;
}
.location-anchor b {
  color: var(--text-secondary);
  font-size: 11px;
}
.location-anchor span {
  color: var(--muted);
  font-size: 9px;
}

.qr-stage {
  display: grid;
  justify-items: center;
  gap: 11px;
  text-align: center;
}
.qr-course {
  display: grid;
  gap: 2px;
}
.qr-course span {
  color: #176b87;
  font:
    700 10px/1.2 Consolas,
    monospace;
}
.qr-course strong {
  color:var(--ink);
  font-size: 20px;
}
.qr-course small {
  color: var(--muted);
}
.qr-stage > img {
  width: min(340px, 78vw);
  aspect-ratio: 1;
  border: 10px solid white;
  box-shadow:
    0 0 0 1px #d8dee7,
    0 12px 32px rgba(23, 43, 77, 0.12);
}
.qr-status {
  display: flex;
  align-items: center;
  gap: 8px;
  color: #247261;
  font-size: 12px;
  font-weight: 800;
}
.qr-status.ended {
  color:var(--muted);
}
.qr-stage > p {
  margin: 0;
  color: var(--muted);
  font-size: 11px;
}
.qr-stage :deep(.el-input) {
  width: 100%;
}

.attendance-statistics {
  min-width: 0;
  overflow: hidden;
  background: var(--surface-muted);
}
.statistics-head {
  min-height: 76px;
  padding: 14px 20px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  border-bottom: 1px solid var(--line);
  background: white;
}
.statistics-head > div {
  display: grid;
  gap: 2px;
}
.statistics-head span {
  color: #176b87;
  font-size: 10px;
  font-weight: 800;
  letter-spacing: 0.12em;
}
.statistics-head strong {
  color:var(--ink);
  font-size: 18px;
}
.statistics-head small {
  color: var(--muted);
  font-size: 11px;
}
.summary-ledger {
  display: grid;
  grid-template-columns: minmax(210px, 0.65fr) minmax(420px, 1.35fr);
  border-bottom: 1px solid var(--line);
  background: white;
}
.rate-signal {
  padding: 22px 24px;
  display: grid;
  align-content: center;
  border-right: 1px solid var(--line);
  background: #17395e;
  color: white;
}
.rate-signal span {
  font-size: 11px;
  font-weight: 700;
  letter-spacing: 0.08em;
  opacity: 0.78;
}
.rate-signal strong {
  margin: 5px 0 1px;
  font:
    700 42px/1.05 "Arial Narrow",
    "Microsoft YaHei",
    sans-serif;
  letter-spacing: -0.04em;
}
.rate-signal small {
  font-size: 10px;
  opacity: 0.68;
}
.summary-facts {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  min-width: 0;
}
.summary-facts > div {
  padding: 22px 15px 18px;
  display: grid;
  align-content: center;
  gap: 4px;
  border-right: 1px solid var(--line);
}
.summary-facts > div:last-child {
  border-right: none;
}
.summary-facts b {
  color:var(--ink);
  font:
    700 24px/1 "Arial Narrow",
    "Microsoft YaHei",
    sans-serif;
}
.summary-facts span {
  color: var(--muted);
  font-size: 10px;
}
.status-rail {
  grid-column: 2;
  height: 6px;
  display: flex;
  overflow: hidden;
  background: #edf0f4;
}
.status-rail span {
  min-width: 0;
  transition: width 0.25s ease;
}
.status-present {
  background: #2d8975;
}
.status-absent {
  background: #b34e48;
}
.status-late {
  background: #c78724;
}
.status-leave {
  background: #79579a;
}
.status-excused {
  background: #718096;
}
.summary-ledger > p {
  grid-column: 1 / -1;
  margin: 0;
  padding: 8px 20px;
  color: var(--muted);
  font-size: 10px;
  border-top: 1px solid var(--line);
}
.statistics-charts {
  padding: 16px;
  display: grid;
  grid-template-columns: minmax(300px, 0.8fr) minmax(400px, 1.2fr);
  gap: 14px;
}
.statistics-charts article {
  min-width: 0;
  border: 1px solid var(--line);
  background: white;
}
.statistics-charts article > header {
  padding: 12px 15px 0;
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 10px;
}
.statistics-charts article > header strong {
  color:var(--ink);
  font-size: 13px;
}
.statistics-charts article > header span {
  color: var(--muted);
  font-size: 10px;
}
.statistics-chart {
  width: 100%;
  height: 270px;
}
.statistics-empty {
  margin: 16px;
  min-height: 132px;
  display: grid;
  place-content: center;
  gap: 5px;
  text-align: center;
  border: 1px dashed #cbd3df;
  background: white;
}
.statistics-empty strong {
  color: var(--text-secondary);
  font-size: 14px;
}
.statistics-empty span {
  color: var(--muted);
  font-size: 11px;
}
.student-statistics {
  margin: 0 16px 16px;
  border: 1px solid var(--line);
  background: white;
}
.student-statistics > header {
  padding: 13px 15px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  border-bottom: 1px solid var(--line);
}
.student-statistics > header > div:first-child {
  display: grid;
  gap: 2px;
}
.student-statistics > header strong {
  color:var(--ink);
  font-size: 14px;
}
.student-statistics > header span {
  color: var(--muted);
  font-size: 10px;
}
.student-filters {
  display: flex;
  justify-content: flex-end;
  gap: 8px;
  flex-wrap: wrap;
}
.student-filters .el-input {
  width: 190px;
}
.student-filters .el-select {
  width: 150px;
}
.student-rate {
  display: grid;
  grid-template-columns: minmax(70px, 1fr) 48px;
  align-items: center;
  gap: 8px;
}
.student-rate > div {
  height: 5px;
  overflow: hidden;
  background: #edf0f4;
}
.student-rate > div > span {
  display: block;
  height: 100%;
  background: #2d8975;
}
.student-rate b {
  font-size: 11px;
  font-variant-numeric: tabular-nums;
  text-align: right;
}
.student-rate.low-rate b {
  color: #b34e48;
}
.student-rate.low-rate > div > span {
  background: #b34e48;
}
.student-rate.mid-rate b {
  color: #b06f17;
}
.student-rate.mid-rate > div > span {
  background: #c78724;
}
.student-rate.good-rate b {
  color: #247261;
}
.student-rate.no-rate b {
  color: var(--muted);
}

@media (prefers-reduced-motion: reduce) {
  .attendance-task-list button,
  .attendance-sheet-list > button,
  .status-rail span {
    transition: none;
  }
}

@media (max-width: 1100px) {
  .attendance-workspace,
  .attendance-workspace.statistics-mode {
    grid-template-columns: 1fr;
  }
  .attendance-task-list {
    max-height: 200px;
    border-right: none;
    border-bottom: 1px solid var(--line);
  }
  .attendance-detail {
    border-right: none;
  }
  .attendance-sheet-list {
    max-height: 240px;
  }
  .attendance-panel {
    max-height: 440px;
  }
  .summary-ledger {
    grid-template-columns: 220px minmax(0, 1fr);
  }
  .statistics-charts {
    grid-template-columns: 1fr 1fr;
  }
  .student-statistics > header {
    align-items: flex-start;
    flex-direction: column;
  }
  .student-filters {
    width: 100%;
    justify-content: flex-start;
  }
}

@media (max-width: 720px) {
  .attendance-toolbar {
    align-items: stretch;
    flex-wrap: wrap;
  }
  .attendance-toolbar .el-input,
  .attendance-toolbar .el-select {
    width: 100%;
  }
  .attendance-sheet-filters {
    flex-wrap: wrap;
  }
  .attendance-sheet-filters .el-input,
  .attendance-sheet-filters .el-select {
    width: 100%;
    flex-basis: 100%;
  }
  .attendance-toolbar > span {
    align-self: center;
  }
  .mode-switch {
    margin-left: auto;
  }
  .statistics-head {
    align-items: flex-start;
    flex-direction: column;
  }
  .summary-ledger {
    grid-template-columns: 1fr;
  }
  .rate-signal {
    border-right: none;
  }
  .summary-facts {
    grid-template-columns: repeat(2, 1fr);
  }
  .summary-facts > div:nth-child(2) {
    border-right: none;
  }
  .summary-facts > div:nth-child(-n + 2) {
    border-bottom: 1px solid var(--line);
  }
  .status-rail {
    grid-column: 1;
  }
  .statistics-charts {
    grid-template-columns: 1fr;
    padding: 12px;
  }
  .student-statistics {
    margin: 0 12px 12px;
  }
  .student-filters .el-input,
  .student-filters .el-select {
    width: 100%;
  }
  .method-options {
    grid-template-columns: 1fr;
  }
  .method-options > button {
    grid-template-columns: 32px minmax(0, 1fr);
  }
  .online-settings {
    grid-template-columns: 1fr;
  }
  .location-anchor {
    align-items: flex-start;
  }
  .batch-row {
    align-items: flex-start;
    flex-wrap: wrap;
  }
  .batch-row > small {
    width: 100%;
    margin-left: 0;
  }
}
</style>
