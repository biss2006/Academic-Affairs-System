import { useFitnessDisplay } from "../composables/useFitnessDisplay"
import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import { useI18n } from "vue-i18n"
import { computed, onMounted, ref, useTemplateRef } from "vue"
import FitnessRecordDialog from "../components/FitnessRecordDialog.vue"
import { genderCode, type EnumValue, type RecordRow } from "../records"
import { ElMessage, ElMessageBox } from "element-plus"
import http, { apiErrorMessage } from "../../../api/http"
import { downloadApiFile } from "../../../api/excel"
import { useAuthStore } from "../../../stores/auth"
import type { BatchSummary } from "../records"

export function usePhysicalFitnessPage() {
  const { t } = useI18n();

  const auth = useAuthStore();
  const roles = computed(() => auth.user?.roles ?? []);
  const isStudent = computed(() => roles.value.includes("Student"));
  const canManage = computed(() =>
    roles.value.some((role) =>
      ["SuperAdmin", "AcademicAdmin", "PhysicalEducationAdmin"].includes(role),
    ),
  );
  const loading = ref(false);
  const batches = ref<any[]>([]);
  const batchKeyword = ref("");
  const batchStatus = ref<number>();
  const batchPage = ref(1);
  const batchCursors = ref<string[]>([]);
  const nextBatchCursor = ref<string>();
  const batchHasMore = ref(false);
  const selected = ref<any>();
  const summary = ref<BatchSummary>();
  const records = ref<RecordRow[]>([]);
  const recordKeyword = ref("");
  const recordStatus = ref<number>();
  const recordGrade = ref<number>();
  const recordStudentGrade = ref<number>();
  const recordCollegeId = ref("");
  const recordMajorId = ref("");
  const recordClassId = ref("");
  const recordFilterOptions = ref<any>({
    grades: [],
    colleges: [],
    majors: [],
    classes: [],
  });
  const recordFilterBatchId = ref("");
  const attentionOnly = ref(false);
  const recordPage = ref(1);
  const recordCursors = ref<string[]>([]);
  const nextRecordCursor = ref<string>();
  const recordHasMore = ref(false);
  const mine = ref<any[]>([]);
  const batchDialog = ref(false);
  const recordEditor = ref<InstanceType<typeof FitnessRecordDialog>>();
  const publishDialog = ref(false);
  const saving = ref(false);

  const { statusLabels, gradeLabels, formatDate } = useFitnessDisplay();
  const recordMajors = computed(() =>
    recordFilterOptions.value.majors.filter(
      (item: any) =>
        !recordCollegeId.value || item.collegeId === recordCollegeId.value,
    ),
  );
  const recordClasses = computed(() =>
    recordFilterOptions.value.classes.filter(
      (item: any) =>
        (!recordStudentGrade.value || item.grade === recordStudentGrade.value) &&
        (!recordMajorId.value
          ? !recordCollegeId.value ||
            recordMajors.value.some((major: any) => major.id === item.majorId)
          : item.majorId === recordMajorId.value),
    ),
  );

  function genderLabel(value: EnumValue) {
    return genderCode(value) === 1
      ? t("physicalFitnessScript.male")
      : genderCode(value) === 2
        ? t("physicalFitnessScript.female")
        : t("physicalFitnessScript.notSpecified");
  }

  async function load(reset = false) {
    loading.value = true;
    try {
      if (isStudent.value) {
        mine.value = (await http.get("/physical-fitness/mine")).data.records;
        return;
      }
      if (reset) {
        batchPage.value = 1;
        batchCursors.value = [];
      }
      const { data } = await http.get("/physical-fitness/batches", {
        params: {
          keyword: batchKeyword.value.trim() || undefined,
          status: batchStatus.value,
          cursor: batchCursors.value.at(-1),
          pageSize: 20,
        },
      });
      batches.value = data.items;
      nextBatchCursor.value = data.nextCursor;
      batchHasMore.value = data.hasMore;
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      loading.value = false;
    }
  }
  let recordRequest = 0;
  async function openBatch(batch: { id: string }, reset = true) {
    const request = ++recordRequest;
    if (selected.value?.id !== batch.id) {
      publishDialog.value = false;
      summary.value = undefined;
      records.value = [];
    }
    selected.value = batch;
    if (reset) {
      recordPage.value = 1;
      recordCursors.value = [];
    }
    loading.value = true;
    try {
      if (recordFilterBatchId.value !== batch.id) {
        const options = (
          await http.get(
            `/physical-fitness/batches/${batch.id}/record-filter-options`,
          )
        ).data;
        if (request !== recordRequest) return;
        recordFilterOptions.value = options;
        recordFilterBatchId.value = batch.id;
        recordStudentGrade.value = undefined;
        recordCollegeId.value = "";
        recordMajorId.value = "";
        recordClassId.value = "";
      }
      const { data } = await http.get(
        `/physical-fitness/batches/${batch.id}/records`,
        { params: recordRequestParams(true) },
      );
      if (request !== recordRequest) return;
      selected.value = { ...selected.value, ...data.batch };
      summary.value = data.summary;
      records.value = data.page.items;
      nextRecordCursor.value = data.page.nextCursor;
      recordHasMore.value = data.page.hasMore;
    } catch (error) {
      if (request === recordRequest) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === recordRequest) loading.value = false;
    }
  }
  function recordRequestParams(includePage: boolean) {
    return {
      keyword: recordKeyword.value.trim() || undefined,
      status: recordStatus.value,
      grade: recordGrade.value,
      studentGrade: recordStudentGrade.value,
      collegeId: recordCollegeId.value || undefined,
      majorId: recordMajorId.value || undefined,
      administrativeClassId: recordClassId.value || undefined,
      attentionOnly: attentionOnly.value || undefined,
      cursor: includePage ? recordCursors.value.at(-1) : undefined,
      pageSize: includePage ? 30 : undefined,
    };
  }
  function onRecordCollegeChange() {
    recordMajorId.value = "";
    recordClassId.value = "";
  }
  function onRecordMajorChange() {
    recordClassId.value = "";
  }
  function resetRecordFilters() {
    recordKeyword.value = "";
    recordStatus.value = undefined;
    recordGrade.value = undefined;
    recordStudentGrade.value = undefined;
    recordCollegeId.value = "";
    recordMajorId.value = "";
    recordClassId.value = "";
    attentionOnly.value = false;
    if (selected.value) void openBatch(selected.value);
  }
  const exportDialog = useTemplateRef<InstanceType<typeof CustomExportDialog>>("exportDialog")
  async function openExportDialog() {
    if (!selected.value) return; try {
      const { data } = await http.get<string[]>('/physical-fitness/export-columns')
      exportDialog.value?.open(data, t("physicalFitnessScript.recordFile", { name: selected.value.name }))
    } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  }
  async function exportRecords(columns: number[], filename: string, format: string) {
    if (!selected.value) return;
    try {
      await downloadApiFile(
        `/physical-fitness/batches/${selected.value.id}/export.xlsx`,
        t("physicalFitnessScript.recordFile", { name: selected.value.name }),
        { params: { ...recordRequestParams(false), columns: columns.join(','), format } },
        filename,
      );
      ElMessage.success(
        t(
          "physicalFitnessScript.allFitnessRecordsMatchingTheFiltersWereExported",
        ),
      );
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }
  async function nextBatch() {
    if (!nextBatchCursor.value) return;
    batchCursors.value.push(nextBatchCursor.value);
    batchPage.value++;
    await load();
  }
  async function previousBatch() {
    if (!batchCursors.value.length) return;
    batchCursors.value.pop();
    batchPage.value--;
    await load();
  }
  async function nextRecords() {
    if (!nextRecordCursor.value) return;
    recordCursors.value.push(nextRecordCursor.value);
    recordPage.value++;
    await openBatch(selected.value, false);
  }
  async function previousRecords() {
    if (!recordCursors.value.length) return;
    recordCursors.value.pop();
    recordPage.value--;
    await openBatch(selected.value, false);
  }
  async function refreshRecords(batchId: string) {
    if (selected.value?.id === batchId) await openBatch(selected.value);
    await load();
  }
  function editRecord(id: string) {
    const record = records.value.find(row => row.id === id);
    if (record) recordEditor.value?.editRecord(record);
  }
  async function removeRecord(id: string) {
    const row = records.value.find(record => record.id === id);
    if (!row) return;
    try {
      await ElMessageBox.confirm(
        t("physicalFitnessScript.deleteQuestion", { name: row.name }),
        t("physicalFitnessScript.deleteRecord"),
        {
          type: "warning",
          confirmButtonText: t("physicalFitnessScript.confirmDeletion"),
        },
      );
      await http.delete(`/physical-fitness/records/${row.id}`);
      ElMessage.success(t("physicalFitnessScript.recordDeleted"));
      await openBatch(selected.value);
      await load();
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }
  async function downloadTemplate() {
    try {
      await downloadApiFile(
        `/physical-fitness/batches/${selected.value.id}/template`,
        t("physicalFitnessScript.templateFile", {
          year: selected.value.academicYear,
        }),
      );
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }
  async function importExcel(event: Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = "";
    if (!file) return;
    const body = new FormData();
    body.append("file", file);
    saving.value = true;
    try {
      await http.post(
        `/physical-fitness/batches/${selected.value.id}/import`,
        body,
        { headers: { "Content-Type": "multipart/form-data" } },
      );
      ElMessage.success(t("physicalFitnessScript.fitnessDataImportedAndScored"));
      await openBatch(selected.value);
      await load();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      saving.value = false;
    }
  }
  onMounted(() => load());

  return {
    t, isStudent, canManage, loading, batches, batchKeyword, batchStatus, batchPage, batchCursors,
    batchHasMore, selected, summary, records, recordKeyword, recordStatus, recordGrade,
    recordStudentGrade, recordCollegeId, recordMajorId, recordClassId, recordFilterOptions,
    attentionOnly, recordPage, recordCursors, recordHasMore, mine, batchDialog, recordEditor,
    publishDialog, saving, statusLabels, gradeLabels, formatDate, recordMajors, recordClasses,
    genderLabel, load, openBatch, onRecordCollegeChange, onRecordMajorChange, resetRecordFilters,
    openExportDialog, exportRecords, nextBatch, previousBatch, nextRecords,
    previousRecords, refreshRecords, editRecord, removeRecord, downloadTemplate, importExcel,
  }
}
