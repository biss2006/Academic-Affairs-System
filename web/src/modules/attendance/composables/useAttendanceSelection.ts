import http, { apiErrorMessage } from "../../../api/http";
import { onMounted, ref } from "vue";
import { defaultAcademicTermId } from "../../../utils/academicTerms";

export function useAttendanceSelection() {
  const loading = ref(false);
  const detailLoading = ref(false);
  const terms = ref<any[]>([]);
  const tasks = ref<any[]>([]);
  const sheets = ref<any[]>([]);
  const selectedTask = ref<any>(null);
  const selectedSheet = ref<any>(null);
  const sheetDetail = ref<any>(null);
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
  const studentKeyword = ref("");
  const classFilter = ref("");
  const attentionFilter = ref("");

  let taskRequest = 0;
  let sheetRequest = 0;
  let detailRequest = 0;

  function clearDetail() {
    detailRequest++;
    detailLoading.value = false;
    selectedSheet.value = null;
    sheetDetail.value = null;
  }

  function clearSheets() {
    sheetRequest++;
    sheets.value = [];
    sheetTotal.value = 0;
    clearDetail();
  }

  function changeTaskPage(page: number) {
    taskPage.value = page;
    loadTasks();
  }

  async function loadTasks(resetPage = false) {
    const request = ++taskRequest;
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
      if (request !== taskRequest) return;
      tasks.value = response.items;
      taskTotal.value = response.total;
      const preferred =
        tasks.value.find((item: any) => item.id === selectedTask.value?.id) ??
        tasks.value[0];
      if (preferred) await selectTask(preferred);
      else {
        selectedTask.value = null;
        clearSheets();
      }
    } catch (error) {
      if (request !== taskRequest) return;
      ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === taskRequest) loading.value = false;
    }
  }

  async function selectTask(task: any) {
    selectedTask.value = task;
    clearSheets();
    studentKeyword.value = "";
    classFilter.value = "";
    attentionFilter.value = "";
    sheetPage.value = 1;
    sheetKeyword.value = "";
    sheetStatus.value = undefined;
    sheetMethod.value = undefined;
    await loadSheets();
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
    const request = ++sheetRequest;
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
      if (request !== sheetRequest) return;
      sheets.value = response.items;
      sheetTotal.value = response.total;
      if (
        !sheets.value.some((sheet: any) => sheet.id === selectedSheet.value?.id)
      ) {
        clearDetail();
      }
    } catch (error) {
      if (request !== sheetRequest) return;
      clearSheets();
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function selectSheet(sheet: any) {
    const request = ++detailRequest;
    if (!sheet) return clearDetail();
    if (selectedSheet.value?.id !== sheet.id) sheetDetail.value = null;
    selectedSheet.value = sheet;
    detailLoading.value = true;
    try {
      const detail = (await http.get(`/attendance/sheets/${sheet.id}`)).data;
      if (request === detailRequest) sheetDetail.value = detail;
    } catch (error) {
      if (request !== detailRequest) return;
      sheetDetail.value = null;
      ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === detailRequest) detailLoading.value = false;
    }
  }

  onMounted(async () => {
    terms.value = (await http.get("/base-data/terms")).data;
    termId.value = defaultAcademicTermId(terms.value);
    await loadTasks();
  });

  return {
    loading, detailLoading, terms, tasks,
    sheets, selectedTask, selectedSheet, sheetDetail,
    termId, taskKeyword, taskClassKeyword, taskPage,
    taskPageSize, taskTotal, sheetKeyword, sheetStatus,
    sheetMethod, sheetPage, sheetPageSize, sheetTotal,
    studentKeyword, classFilter, attentionFilter, changeTaskPage,
    loadTasks, selectTask, resetTaskFilters, resetSheetFilters,
    loadSheets, selectSheet,
  };
}
