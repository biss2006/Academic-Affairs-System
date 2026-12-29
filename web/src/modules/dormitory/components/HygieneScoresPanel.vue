<script setup lang="ts">
import { computed, onMounted, reactive, ref } from "vue";
import { useI18n } from "vue-i18n";
import { localDateValue } from "../localDateValue";
import type { Building } from "../types/housing";
import { enumCode } from "../enumCode";
import http, { apiErrorMessage } from "../../../api/http";
import CustomExportDialog from "../../../components/CustomExportDialog.vue";
import { ElMessage, ElMessageBox } from "element-plus";
import { downloadApiFile, importExcel } from "../../../api/excel";
import { Download, Upload } from "@element-plus/icons-vue";

const { t } = useI18n();
const { buildings, safe } = defineProps<{
  buildings: Building[];
  canManage: boolean;
  fmt: (value?: string) => string;
  gradeLabel: (value: string | number) => string;
  safe: (action: () => Promise<void>) => Promise<void>;
}>();
type Batch = { id: string; name: string; status: string | number; inspectionDate: string; inspector?: string; scoreCount?: number };
type ScoreRoom = { id: string; buildingName: string; roomNumber: string };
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
type Score = typeof scoreForm & Pick<ScoreRoom, "buildingName" | "roomNumber">;
let scoreRequest = 0;
onMounted(() => safe(() => loadBatches()));

const hygieneFloors = computed(() =>
  [
    ...new Set(
      buildings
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
  await safe(async () => {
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
  await safe(async () => {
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
    await safe(async () =>
      downloadApiFile(
        `/dormitory-hygiene/batches/${batch.id}/template`,
        t("dormScript.templateFile", { name: batch.name }),
      ),
    );
}
const exportDialog = ref<InstanceType<typeof CustomExportDialog>>();
const exportBatchId = ref("");
const exportScoreFilters = ref<{ buildingId: unknown; floor: unknown }>({ buildingId: undefined, floor: undefined });
async function exportSelected(columns: number[], filename: string, format: string) {
  await safe(async () => {
    const url = `/dormitory-hygiene/batches/${exportBatchId.value}/export.xlsx`;
    const filters = exportScoreFilters.value;
    await downloadApiFile(url, filename, { params: { ...filters, columns: columns.join(","), format } }, filename);
  });
}

async function openScoresExport() {
  if (!selectedBatch.value) return;
  const batch = selectedBatch.value;
  await safe(async () => {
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
  await safe(async () => {
    const { data } = await importExcel(
      `/dormitory-hygiene/batches/${batch.id}/import`,
      file,
    );
    ElMessage.success(t("dormScript.importScores", { count: data.imported }));
    await Promise.all([selectedBatch.value?.id === batch.id && openBatch(batch), loadBatches()]);
  });
  saving.value = false;
}
</script>

<template>
  <section class="panel">
    <div class="title">
      <div>
        <h2>{{ t("dormTemplate.hygieneInspectionBatches") }}</h2>
        <p>
          {{
            t(
              "dormTemplate.editingAPublishedBatchOrScoreRetainsItsPublishedStatusPublishedBatchesCannotBeDeleted",
            )
          }}
        </p>
      </div>
      <el-button
        v-if="canManage"
        type="primary"
        @click="openBatchForm()"
        >{{ t("dormTemplate.newBatch") }}</el-button
      >
    </div>
    <el-table :data="batches" @row-click="(row) => openBatch(row)"
      ><el-table-column
        prop="name"
        :label="t('batchBusiness.batch')"
      /><el-table-column :label="t('businessLabels.date')"
        ><template #default="{ row }">{{
          fmt(row.inspectionDate)
        }}</template></el-table-column
      ><el-table-column :label="t('businessLabels.score')"
        ><template #default="{ row }">{{
          t(
            "dormTemplateCounts.countRoomsAverageAverageViolationsViolations",
            {
              count: row.scoreCount,
              average: row.averageScore ?? "—",
              violations: row.violationCount ?? 0,
            },
          )
        }}</template></el-table-column
      ><el-table-column :label="t('businessLabels.status')"
        ><template #default="{ row }">{{
          enumCode(row.status, { Draft: 1, Published: 2 }) === 2
            ? t("teachingMonitoring.published")
            : t("adjustmentBatch.draft")
        }}</template></el-table-column
      ><el-table-column
        v-if="canManage"
        :label="t('businessLabels.actions')"
        width="130"
        ><template #default="{ row, $index }"
          ><el-button link @click.stop="openBatchForm(batches[$index])">{{
            t("dormTemplate.edit")
          }}</el-button
          ><el-button
            link
            type="danger"
            :disabled="
              enumCode(row.status, { Draft: 1, Published: 2 }) === 2
            "
            @click.stop="deleteBatch(batches[$index])"
            >{{ t("businessLabels.delete") }}</el-button
          ></template
        ></el-table-column
      ></el-table
    ><el-pagination
      class="student-pagination"
      background
      :current-page="batchPage"
      :page-size="batchPageSize"
      :total="batchTotal"
      layout="total, prev, pager, next"
      @current-change="loadBatches"
    />
  </section>
  <section v-if="selectedBatch" class="panel">
    <div class="title">
      <div>
        <h2>{{ selectedBatch.name }}</h2>
        <p>
          {{
            t("dormTemplate.averageAverageCountRoomsWithViolations", {
              average: scoreSummary?.averageScore ?? 0,
              count: scoreSummary?.violationCount ?? 0,
            })
          }}
        </p>
      </div>
      <div class="tools">
        <el-button
          v-if="canManage"
          :icon="Download"
          @click="downloadScoreTemplate"
          >{{ t("dormTemplate.importTemplate") }}</el-button
        ><el-button
          v-if="canManage"
          :icon="Upload"
          :loading="saving" @click="scoreFile?.click()"
          >{{ t("businessLabels.batchImport") }}</el-button
        ><input
          ref="scoreFile"
          hidden
          type="file"
          accept=".xlsx"
          @change="importScores"
        /><el-button :icon="Download" @click="openScoresExport">{{
          t("dormTemplate.exportScores")
        }}</el-button
        ><el-button v-if="canManage" @click="newScore()">{{
          t("dormTemplate.enter")
        }}</el-button
        ><el-button v-if="canManage" type="success" @click="publish">{{
          t("businessLabels.publish")
        }}</el-button>
      </div>
    </div>
    <div class="filters">
      <el-select
        v-model="hygieneBuilding"
        clearable
        :placeholder="t('batchBusiness.allBuildings')"
        @change="hygieneFloor = undefined"
        ><el-option
          v-for="b in buildings"
          :key="b.id"
          :label="b.name"
          :value="b.id" /></el-select
      ><el-select
        v-model="hygieneFloor"
        clearable
        :placeholder="t('batchBusiness.allFloors')"
        ><el-option
          v-for="floor in hygieneFloors"
          :key="floor"
          :label="t('dormTemplate.floorFloor', { floor })"
          :value="floor" /></el-select
      ><el-button @click="openBatch(selectedBatch)">{{
        t("dormTemplate.filterByFloor")
      }}</el-button>
    </div>
    <el-table :data="scores"
      ><el-table-column :label="t('batchBusiness.dormitory')"
        ><template #default="{ row }"
          >{{ row.buildingName }} · {{ row.roomNumber }}</template
        ></el-table-column
      ><el-table-column
        prop="floor"
        :label="t('shared.bed.floor')"
        width="75"
        ><template #default="{ row }">{{
          t("dormTemplate.floorFloor", { floor: row.floor })
        }}</template></el-table-column
      ><el-table-column
        prop="floorScore"
        :label="t('batchBusiness.floor')"
      /><el-table-column
        prop="beddingScore"
        :label="t('batchBusiness.bedding')"
      /><el-table-column
        prop="belongingsScore"
        :label="t('batchBusiness.belongings')"
      /><el-table-column
        prop="facilitiesScore"
        :label="t('batchBusiness.facilities')"
      /><el-table-column
        prop="safetyScore"
        :label="t('batchBusiness.safety')"
      /><el-table-column :label="t('batchBusiness.violation')" width="75"
        ><template #default="{ row }"
          ><el-tag v-if="row.isViolation" type="danger">{{
            t("businessLabels.yes")
          }}</el-tag
          ><span v-else>{{ t("businessLabels.no") }}</span></template
        ></el-table-column
      ><el-table-column :label="t('batchBusiness.totalScore')"
        ><template #default="{ row }"
          ><b>{{ row.totalScore }}</b>
          {{ gradeLabel(row.grade) }}</template
        ></el-table-column
      ><el-table-column
        prop="issues"
        :label="t('batchBusiness.issuesAndImprovements')"
      /><el-table-column v-if="canManage" width="70"
        ><template #default="{ $index }"
          ><el-button link @click="newScore(scores[$index])">{{
            t("businessLabels.edit")
          }}</el-button></template
        ></el-table-column
      ></el-table
    ><el-pagination
      class="student-pagination"
      background
      :current-page="scorePage"
      :page-size="scorePageSize"
      :total="scoreTotal"
      layout="total, prev, pager, next"
      @current-change="(page) => selectedBatch && openBatch(selectedBatch, page)"
    /></section>
  <el-dialog
    v-model="batchDialog"
    :title="
      editingBatch
        ? t('dormTemplate.editInspectionBatch')
        : t('dormTemplate.newInspectionBatch')
    "
    width="500"
    ><el-form label-position="top"
      ><el-form-item :label="t('baseData.name')"
        ><el-input v-model="batchForm.name" /></el-form-item
      ><el-form-item :label="t('businessLabels.date')"
        ><el-date-picker
          v-model="batchForm.inspectionDate"
          value-format="YYYY-MM-DD" /></el-form-item
      ><el-form-item :label="t('dormTemplate.inspector')"
        ><el-input v-model="batchForm.inspector" /></el-form-item></el-form
    ><template #footer
      ><el-button @click="batchDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="saveBatch">{{
        t("businessLabels.save")
      }}</el-button></template
    ></el-dialog
  >
  <el-dialog
    v-model="scoreDialog"
    :title="t('dormTemplate.enterHygieneScores')"
    width="650"
    ><el-form label-position="top"
      ><el-form-item :label="t('batchBusiness.dormitory')"
        ><el-select
          v-model="scoreForm.dormitoryRoomId"
          filterable
          remote
          :remote-method="searchScoreRooms"
          :loading="scoreRoomsLoading"
          :placeholder="t('dormTemplate.searchBuildingOrRoomNumber')"
          ><el-option
            v-for="x in scoreRooms"
            :key="x.id"
            :label="`${x.buildingName} · ${x.roomNumber}`"
            :value="x.id" /></el-select
      ></el-form-item>
      <div class="form-grid">
        <el-form-item
          v-for="x in [
            { k: 'floorScore', n: t('batchBusiness.floor') },
            { k: 'beddingScore', n: t('batchBusiness.bedding') },
            { k: 'belongingsScore', n: t('batchBusiness.belongings') },
            { k: 'facilitiesScore', n: t('batchBusiness.facilities') },
            { k: 'safetyScore', n: t('batchBusiness.safety') },
          ] as const"
          :key="x.k"
          :label="x.n"
          ><el-input-number
            v-model="scoreForm[x.k]"
            :min="0"
            :max="20"
        /></el-form-item>
      </div>
      <el-form-item :label="t('dormTemplate.violation')"
        ><el-switch
          v-model="scoreForm.isViolation"
          inline-prompt
          :active-text="t('businessLabels.yes')"
          :inactive-text="t('businessLabels.no')" /></el-form-item
      ><el-form-item :label="t('batchBusiness.issuesAndImprovements')"
        ><el-input
          v-model="scoreForm.issues"
          type="textarea" /></el-form-item></el-form
    ><template #footer
      ><el-button @click="scoreDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="saveScore">{{
        t("businessLabels.save")
      }}</el-button></template
    ></el-dialog
  >
  <CustomExportDialog ref="exportDialog" @export="exportSelected" />
</template>
<style scoped src="../formGrid.css"></style>
<style scoped src="../panel.css"></style>
<style scoped src="../section.css"></style>
