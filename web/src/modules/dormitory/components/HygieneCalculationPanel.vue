<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { onBeforeUnmount, onMounted, ref, watch } from "vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { enumCode } from "../enumCode";
import { wait } from "../wait";

interface Term { id: string; name: string; isCurrent?: boolean; isEnabled?: boolean }
interface Batch { id: string; name: string; inspectionDate: string; scoreCount: number }
interface Calculation {
  id: string;
  termName: string;
  selectedBatchCount: number;
  status: string | number;
  errorMessage?: string;
}

const props = defineProps<{ terms: Term[]; fmt: (date?: string) => string }>();
const { t } = useI18n();
const saving = ref(false);
const calculationTermId = ref("");
const calculationBatchIds = ref<string[]>([]);
const calculationOptions = ref<Batch[]>([]);
const calculations = ref<Calculation[]>([]);
const selectedCalculation = ref<Calculation>();
const calculationResults = ref<object[]>([]);
const calculationResultPage = ref(1);
const calculationResultTotal = ref(0);
const calculationPage = ref(1);
const calculationPageSize = 20;
const calculationTotal = ref(0);
const lifetime = new AbortController();
const { signal } = lifetime;
let listRequest = 0;
let selection = 0;

onBeforeUnmount(() => lifetime.abort());
onMounted(() => loadCalculations());

watch(() => props.terms, terms => {
  if (terms.some(term => term.id === calculationTermId.value)) return;
  const preferred = terms.find(term => term.isCurrent) ?? terms.find(term => term.isEnabled) ?? terms[0];
  calculationTermId.value = preferred?.id ?? "";
}, { immediate: true });

watch(calculationTermId, async (term, _, onCleanup) => {
  calculationOptions.value = [];
  calculationBatchIds.value = [];
  if (!term) return;
  const controller = new AbortController();
  onCleanup(() => controller.abort());
  try {
    const { data } = await http.get(`/dormitory-hygiene/calculations/options/${term}`, {
      signal: controller.signal,
    });
    if (controller.signal.aborted) return;
    calculationOptions.value = data.batches ?? [];
    calculationBatchIds.value = calculationOptions.value.map(batch => batch.id);
  } catch (error) {
    if (!controller.signal.aborted) ElMessage.error(apiErrorMessage(error));
  }
}, { immediate: true });

async function loadCalculations(page = calculationPage.value) {
  const request = ++listRequest;
  try {
    const { data } = await http.get("/dormitory-hygiene/calculations", {
      params: { page, pageSize: calculationPageSize }, signal,
    });
    if (signal.aborted || request !== listRequest) return;
    calculationPage.value = page;
    calculations.value = data.items ?? [];
    calculationTotal.value = data.total ?? 0;
  } catch (error) {
    if (!signal.aborted && request === listRequest) ElMessage.error(apiErrorMessage(error));
  }
}

const statusCode = (status: string | number) =>
  enumCode(status, { Queued: 1, Running: 2, Succeeded: 3, Failed: 4 });

function statusTone(status: string | number) {
  const code = statusCode(status);
  return code === 3 ? "success" : code === 4 ? "danger" : "warning";
}

const calculationStatus = (v: string | number) =>
  (
    ({
      1: t("dormScript.queued"),
      2: t("dormScript.calculating"),
      3: t("dormScript.completed2"),
      4: t("dormScript.failed"),
    }) as Record<number, string>
  )[statusCode(v)] ??
  t("dormScript.unknown");

// Polling may continue after the user switches to another history row or page.
async function fetchResult(id: string, page: number, request: number) {
  const { data } = await http.get(`/dormitory-hygiene/calculations/${id}`, {
    params: { page, pageSize: 50 }, signal,
  });
  if (!signal.aborted && request === selection) {
    selectedCalculation.value = data.calculation;
    calculationResultPage.value = page;
    calculationResults.value = data.results.items ?? [];
    calculationResultTotal.value = data.results.total ?? 0;
  }
  return data.calculation as Calculation;
}

async function openCalculation(row: Calculation, page = 1) {
  const request = ++selection;
  try {
    await fetchResult(row.id, page, request);
  } catch (error) {
    if (!signal.aborted && request === selection) ElMessage.error(apiErrorMessage(error));
  }
}

async function startCalculation() {
  if (saving.value) return;
  if (!calculationTermId.value)
    return ElMessage.warning(t("businessLabels.selectTerm"));
  if (!calculationBatchIds.value.length)
    return ElMessage.warning(t("dormScript.selectAtLeastOneInspectionBatch"));
  saving.value = true;
  const request = ++selection;
  try {
    const { data } = await http.post("/dormitory-hygiene/calculations", {
      academicTermId: calculationTermId.value,
      batchIds: calculationBatchIds.value,
    });
    if (signal.aborted) return;
    ElMessage.success(t("dormScript.summaryJobQueued"));
    for (let attempt = 0; attempt < 300; attempt++) {
      await wait(1000);
      if (signal.aborted) return;
      const job = await fetchResult(data.id, 1, request);
      if (signal.aborted) return;
      const status = statusCode(job.status);
      if (status === 3 || status === 4) {
        if (status === 3) ElMessage.success(t("dormScript.termAverageHygieneScoresSaved"));
        else ElMessage.error(job.errorMessage || t("dormScript.summaryCalculationFailed"));
        await loadCalculations();
        return;
      }
    }
    ElMessage.warning(t("dormScript.calculationIsStillRunningCheckTheCalculationHistoryLater"));
    await loadCalculations();
  } catch (error) {
    if (!signal.aborted) ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}
</script>

<template>
  <section class="panel calculator">
    <div class="title">
      <div>
        <h2>{{ t("dormTemplate.termHygieneAverageCalculator2") }}</h2>
        <p>
          {{
            t(
              "dormTemplate.selectPublishedBatchesTheBackgroundCalculationUsesAccommodationHistoryOnEachInspectionDateAndSavesTraceableResultsForAssessment",
            )
          }}
        </p>
      </div>
      <el-button
        type="primary"
        :loading="saving"
        @click="startCalculation"
        >{{ t("dormTemplate.startBackgroundCalculation") }}</el-button
      >
    </div>
    <div class="filters">
      <el-select
        v-model="calculationTermId"
        :placeholder="t('batchBusiness.selectTerm')"
        ><el-option
          v-for="term in terms"
          :key="term.id"
          :label="term.name"
          :value="term.id" /></el-select
      ><el-select
        v-model="calculationBatchIds"
        multiple
        collapse-tags
        collapse-tags-tooltip
        :placeholder="t('batchBusiness.selectBatchesToInclude')"
        ><el-option
          v-for="batch in calculationOptions"
          :key="batch.id"
          :label="
            t('dormTemplateCounts.nameDateCountRooms', {
              name: batch.name,
              date: fmt(batch.inspectionDate),
              count: batch.scoreCount,
            })
          "
          :value="batch.id"
      /></el-select>
    </div>
    <el-table
      :data="calculations"
      @row-click="(row) => openCalculation(row)"
      ><el-table-column
        prop="termName"
        :label="t('businessLabels.term')"
      /><el-table-column :label="t('batchBusiness.batch')"
        ><template #default="{ row }">{{
          t("dormTemplateCounts.count", { count: row.selectedBatchCount })
        }}</template></el-table-column
      ><el-table-column :label="t('batchBusiness.student')"
        ><template #default="{ row }"
          >{{ row.studentCount }} {{ t("graduationAudits.people")
          }}<span v-if="row.studentWithoutScoreCount">{{
            t("dormTemplateCounts.countStudentsWithoutScores", {
              count: row.studentWithoutScoreCount,
            })
          }}</span></template
        ></el-table-column
      ><el-table-column :label="t('businessLabels.status')"
        ><template #default="{ row }"
          ><el-tag
            :type="statusTone(row.status)"
            >{{ calculationStatus(row.status) }}</el-tag
          ></template
        ></el-table-column
      ><el-table-column :label="t('repairManagement.completedAt')"
        ><template #default="{ row }">{{
          fmt(row.completedAt)
        }}</template></el-table-column
      ></el-table
    ><el-pagination
      class="student-pagination"
      background
      :current-page="calculationPage"
      :page-size="calculationPageSize"
      :total="calculationTotal"
      layout="total, prev, pager, next"
      @current-change="loadCalculations"
    />
  </section>
  <section v-if="selectedCalculation" class="panel">
    <div class="title">
      <div>
        <h2>
          {{
            t("dormTemplate.nameSummaryResults", {
              name: selectedCalculation.termName,
            })
          }}
        </h2>
        <p>
          {{
            t(
              "dormTemplate.includesCountBatchesMissingScoresMeanTheStudentWasHousedThatDayButNoScoreWasEnteredForThatRoomInThatBatch",
              { count: selectedCalculation.selectedBatchCount },
            )
          }}
        </p>
      </div>
      <el-tag>{{ calculationStatus(selectedCalculation.status) }}</el-tag>
    </div>
    <el-alert
      v-if="selectedCalculation.errorMessage"
      type="error"
      :title="selectedCalculation.errorMessage"
      show-icon
    /><el-table :data="calculationResults"
      ><el-table-column :label="t('batchBusiness.student')"
        ><template #default="{ row }"
          ><b>{{ row.name }}</b
          ><small class="block"
            >{{ row.studentNumber }} · {{ row.majorName }} ·
            {{ row.className }}</small
          ></template
        ></el-table-column
      ><el-table-column :label="t('courseStats.average')"
        ><template #default="{ row }"
          ><b>{{ row.averageScore ?? "—" }}</b></template
        ></el-table-column
      ><el-table-column
        prop="includedScoreCount"
        :label="t('batchBusiness.includedCount')" /><el-table-column
        prop="missingScoreCount"
        :label="t('batchBusiness.missingCount')" /><el-table-column
        prop="violationCount"
        :label="t('batchBusiness.violationCount')" /></el-table
    ><el-pagination
      class="student-pagination"
      background
      :current-page="calculationResultPage"
      :page-size="50"
      :total="calculationResultTotal"
      layout="total, prev, pager, next"
      @current-change="
        (page) => selectedCalculation && openCalculation(selectedCalculation, page)
      "
    />
  </section>
</template>

<style scoped src="../panel.css"></style>
<style scoped src="../section.css"></style>
<style scoped>
.block {
  color: #7d8984;
}
.calculator {
  border-color: #c7dfd4;
  background: linear-gradient(135deg, #fff, #f3faf6);
}
.calculator .filters .el-select:last-child {
  flex: 1;
  min-width: 320px;
}
</style>
