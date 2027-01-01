import { computed, onMounted, reactive, ref, useTemplateRef } from "vue"
import { useI18n } from "vue-i18n"
import { localDateValue } from "../localDateValue"
import type { Building } from "../types/housing"
import { enumCode } from "../enumCode"
import http, { apiErrorMessage } from "../../../api/http"
import CustomExportDialog from "../../../components/CustomExportDialog.vue"
import { ElMessage, ElMessageBox } from "element-plus"
import { downloadApiFile, importExcel } from "../../../api/excel"

type Batch = { id: string; name: string; status: string | number; inspectionDate: string; inspector?: string; scoreCount?: number };

type ScoreRoom = { id: string; buildingName: string; roomNumber: string };

export type HygieneScoresPanelProps = {
  buildings: Building[];
  canManage: boolean;
  fmt: (value?: string) => string;
  gradeLabel: (value: string | number) => string;
  safe: (action: () => Promise<void>) => Promise<void>;
}

export function useHygieneScoresPanel(props: Readonly<HygieneScoresPanelProps>) {
  const { t } = useI18n();
  type Score = typeof scoreForm & Pick<ScoreRoom, "buildingName" | "roomNumber">;
  const editingBatch = ref<Batch>();
  const scoreFile = ref<HTMLInputElement>();
  const saving = ref(false);
  const batches = ref<Batch[]>([]),
    selectedBatch = ref<Batch>(),
    scores = ref<Score[]>([]),
    scoreSummary = ref<{ averageScore: number; violationCount: number }>(),
    batchDialog = ref(false),
    scoreDialog = ref(false);
  const batchPage = ref(1),
    batchPageSize = ref(20),
    batchTotal = ref(0),
    scorePage = ref(1),
    scorePageSize = ref(50),
    scoreTotal = ref(0);
  const hygieneBuilding = ref<string>(),
    hygieneFloor = ref<number>();
  const batchForm = reactive({
    name: "",
    inspectionDate: new Date().toISOString().slice(0, 10),
    inspector: "",
  });
  const scoreRooms = ref<ScoreRoom[]>([]),
    scoreForm = reactive({
      dormitoryRoomId: "",
      floorScore: 20,
      beddingScore: 20,
      belongingsScore: 20,
      facilitiesScore: 20,
      safetyScore: 20,
      isViolation: false,
      issues: "",
      notes: "",
    });
  const scoreRoomsLoading = ref(false);
  let scoreRoomsRequestId = 0;
  let scoreRequest = 0;
  onMounted(() => props.safe(() => loadBatches()));

  const hygieneFloors = computed(() =>
    [
      ...new Set(
        props.buildings
          .filter((b) => !hygieneBuilding.value || b.id === hygieneBuilding.value)
          .flatMap((b) => b.rooms.map((r) => r.floor)),
      ),
    ].sort((a, b) => a - b),
  );
  async function loadBatches(page = batchPage.value) {
    batchPage.value = page;
    const { data } = await http.get("/dormitory-hygiene/batches", {
      params: { page, pageSize: batchPageSize.value },
    });
    batches.value = data.items ?? [];
    batchTotal.value = data.total ?? 0;
  }
  async function openBatch(x: Batch, page = 1) {
    const request = ++scoreRequest;
    if (selectedBatch.value?.id !== x.id) {
      scores.value = [];
      scoreSummary.value = undefined;
      scoreTotal.value = 0;
    }
    selectedBatch.value = x;
    scorePage.value = page;
    const { data } = await http.get(`/dormitory-hygiene/batches/${x.id}/scores`, {
      params: {
        buildingId: hygieneBuilding.value,
        floor: hygieneFloor.value,
        page,
        pageSize: scorePageSize.value,
      },
    });
    if (request !== scoreRequest || selectedBatch.value?.id !== x.id) return;
    scores.value = data.scores.items;
    scoreTotal.value = data.scores.total ?? 0;
    scoreSummary.value = data.summary;
  }
  function openBatchForm(x?: Batch) {
    editingBatch.value = x;
    Object.assign(
      batchForm,
      x
        ? {
            name: x.name,
            inspectionDate: x.inspectionDate,
            inspector: x.inspector ?? "",
          }
        : { name: "", inspectionDate: localDateValue(), inspector: "" },
    );
    batchDialog.value = true;
  }
  async function saveBatch() {
    if (!batchForm.name.trim())
      return ElMessage.warning(t("dormScript.enterABatchName"));
    await props.safe(async () => {
      editingBatch.value
        ? await http.put(
            `/dormitory-hygiene/batches/${editingBatch.value.id}`,
            batchForm,
          )
        : await http.post("/dormitory-hygiene/batches", batchForm);
      batchDialog.value = false;
      ElMessage.success(
        editingBatch.value
          ? t("dormScript.batchUpdated")
          : t("dormScript.batchCreated"),
      );
      await loadBatches();
      if (
        editingBatch.value &&
        selectedBatch.value?.id === editingBatch.value.id
      ) {
        const updated = batches.value.find((x) => x.id === editingBatch.value?.id);
        if (updated) await openBatch(updated);
      }
    });
  }
  async function deleteBatch(x: Batch) {
    if (enumCode(x.status, { Draft: 1, Published: 2 }) === 2)
      return ElMessage.warning(t("dormScript.publishedBatchesCannotBeDeleted"));
    try {
      await ElMessageBox.confirm(
        t("dormScript.deleteBatch", { name: x.name, count: x.scoreCount ?? 0 }),
        t("dormScript.deleteInspectionBatch"),
        { type: "warning", confirmButtonText: t("dormScript.confirmDeletion") },
      );
      await http.delete(`/dormitory-hygiene/batches/${x.id}`);
      if (selectedBatch.value?.id === x.id) {
        selectedBatch.value = undefined;
        scores.value = [];
        scoreSummary.value = undefined;
      }
      await loadBatches();
      ElMessage.success(t("dormScript.inspectionBatchDeleted"));
    } catch (e) {
      if (e !== "cancel" && e !== "close") ElMessage.error(apiErrorMessage(e));
    }
  }
  async function searchScoreRooms(keyword = "") {
    const requestId = ++scoreRoomsRequestId;
    scoreRoomsLoading.value = true;
    try {
      const { data } = await http.get("/dormitory-hygiene/rooms", {
        params: { keyword: keyword.trim() || undefined, page: 1, pageSize: 50 },
      });
      if (requestId !== scoreRoomsRequestId) return;
      const selected = scoreRooms.value.find(
        (item) => item.id === scoreForm.dormitoryRoomId,
      );
      scoreRooms.value = [
        ...(selected ? [selected] : []),
        ...data.items.filter((item: ScoreRoom) => item.id !== selected?.id),
      ];
    } catch (e) {
      ElMessage.error(apiErrorMessage(e));
    } finally {
      if (requestId === scoreRoomsRequestId) scoreRoomsLoading.value = false;
    }
  }
  async function newScore(x?: Score) {
    Object.assign(
      scoreForm,
      x
        ? {
            dormitoryRoomId: x.dormitoryRoomId,
            floorScore: x.floorScore,
            beddingScore: x.beddingScore,
            belongingsScore: x.belongingsScore,
            facilitiesScore: x.facilitiesScore,
            safetyScore: x.safetyScore,
            isViolation: Boolean(x.isViolation),
            issues: x.issues ?? "",
            notes: x.notes ?? "",
          }
        : {
            dormitoryRoomId: "",
            floorScore: 20,
            beddingScore: 20,
            belongingsScore: 20,
            facilitiesScore: 20,
            safetyScore: 20,
            isViolation: false,
            issues: "",
            notes: "",
          },
    );
    scoreRooms.value = x
      ? [
          {
            id: x.dormitoryRoomId,
            buildingName: x.buildingName,
            roomNumber: x.roomNumber,
          },
        ]
      : [];
    await searchScoreRooms();
    scoreDialog.value = true;
  }
  async function saveScore() {
    const batch = selectedBatch.value;
    if (!batch || !scoreForm.dormitoryRoomId) return;
    await props.safe(async () => {
      await http.put(
        `/dormitory-hygiene/batches/${batch.id}/scores`,
        { scores: [scoreForm] },
      );
      scoreDialog.value = false;
      if (selectedBatch.value?.id === batch.id) await openBatch(batch);
      ElMessage.success(t("dormScript.scoresSaved"));
    });
  }
  async function publish() {
    const batch = selectedBatch.value;
    if (!batch) return;
    try {
      await ElMessageBox.confirm(
        t("dormScript.publishTheScoresInThisBatch"),
        t("dormScript.publishScores"),
        { type: "warning" },
      );
      await http.post(
        `/dormitory-hygiene/batches/${batch.id}/publish`,
      );
      await Promise.all([selectedBatch.value?.id === batch.id && openBatch(batch), loadBatches()]);
      ElMessage.success(t("otherExams.published"));
    } catch (e) {
      if (e !== "cancel" && e !== "close") ElMessage.error(apiErrorMessage(e));
    }
  }
  async function downloadScoreTemplate() {
    const batch = selectedBatch.value;
    if (batch)
      await props.safe(async () =>
        downloadApiFile(
          `/dormitory-hygiene/batches/${batch.id}/template`,
          t("dormScript.templateFile", { name: batch.name }),
        ),
      );
  }
  const exportDialog = useTemplateRef<InstanceType<typeof CustomExportDialog>>("exportDialog");
  const exportBatchId = ref("");
  const exportScoreFilters = ref<{ buildingId: unknown; floor: unknown }>({ buildingId: undefined, floor: undefined });
  async function exportSelected(columns: number[], filename: string, format: string) {
    await props.safe(async () => {
      const url = `/dormitory-hygiene/batches/${exportBatchId.value}/export.xlsx`;
      const filters = exportScoreFilters.value;
      await downloadApiFile(url, filename, { params: { ...filters, columns: columns.join(","), format } }, filename);
    });
  }

  async function openScoresExport() {
    if (!selectedBatch.value) return;
    const batch = selectedBatch.value;
    await props.safe(async () => {
      const { data } = await http.get<string[]>("/dormitory-hygiene/export-columns");
      exportBatchId.value = batch.id;
      exportScoreFilters.value = { buildingId: hygieneBuilding.value, floor: hygieneFloor.value };
      exportDialog.value?.open(data, t("dormScript.scoresFile", { name: batch.name }));
    });
  }

  async function importScores(event: Event) {
    const batch = selectedBatch.value;
    const input = event.target as HTMLInputElement,
      file = input.files?.[0];
    input.value = "";
    if (!file || !batch) return;
    saving.value = true;
    await props.safe(async () => {
      const { data } = await importExcel(
        `/dormitory-hygiene/batches/${batch.id}/import`,
        file,
      );
      ElMessage.success(t("dormScript.importScores", { count: data.imported }));
      await Promise.all([selectedBatch.value?.id === batch.id && openBatch(batch), loadBatches()]);
    });
    saving.value = false;
  }

  return {
    t, editingBatch, scoreFile, saving, batches, selectedBatch, scores, scoreSummary, batchDialog,
    scoreDialog, batchPage, batchPageSize, batchTotal, scorePage, scorePageSize, scoreTotal,
    hygieneBuilding, hygieneFloor, batchForm, scoreRooms, scoreForm, scoreRoomsLoading,
    hygieneFloors, loadBatches, openBatch, openBatchForm, saveBatch, deleteBatch, searchScoreRooms,
    newScore, saveScore, publish, downloadScoreTemplate, exportSelected,
    openScoresExport, importScores,
  }
}
