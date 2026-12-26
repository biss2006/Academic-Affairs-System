<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import { safe } from "../api/safe";
import { ref, watch } from "vue";
import CustomExportDialog from "../../../components/CustomExportDialog.vue";
import { downloadApiFile } from "../../../api/excel";
import http from "../../../api/http";
import { useAssessmentResults } from "../composables/useAssessmentResults";
import { exportUrl, pageSize } from "../api/results";
import type { ResultFilters } from "../types/results";

const props = defineProps<{ active: boolean; formatDate: (value?: string) => string }>();
const emit = defineEmits<{ loaded: [] }>();
const { t } = useI18n();
const {
  selectedBatch, resultMode, results, resultPage, resultTotal, resultFilterOptions,
  resultFilters, appliedFilters, resultMajors, resultClasses, reloadResults, clearFilters,
  openResults, openLiveResults,
} = useAssessmentResults(() => emit("loaded"));
defineExpose({ openResults, openLiveResults });

function onResultGradeChange() {
  resultFilters.classId = undefined;
}
function onResultCollegeChange() {
  resultFilters.majorId = undefined;
  resultFilters.classId = undefined;
}
function onResultMajorChange() {
  resultFilters.classId = undefined;
}
function resetResultFilters() {
  clearFilters();
  return reloadResults();
}

const exportDialog = ref<InstanceType<typeof CustomExportDialog>>();
let exportRequest: { url: string; filters: ResultFilters } | undefined;
let revision = 0;
watch([appliedFilters, () => props.active], () => revision++);

async function openExportDialog() {
  const batch = selectedBatch.value;
  if (!batch) return;
  const request = ++revision;
  const url = exportUrl(batch.id, resultMode.value);
  const filters = appliedFilters.value;
  await safe(async () => {
    const { data } = await http.get<string[]>(url, { params: { ...filters, columnsOnly: true } });
    if (request !== revision) return;
    const suffix = resultMode.value === "live" ? t("assessmentScript.liveAssessmentEstimate") : t("assessmentScript.officialAssessmentResults");
    exportRequest = { url, filters };
    exportDialog.value?.open(data, `${batch.name}-${suffix}.xlsx`);
  });
}

async function exportResults(columns: number[], filename: string, format: string) {
  const request = exportRequest;
  if (!request) return;
  await safe(async () => {
    const params = { ...request.filters, columns: columns.join(","), format };
    await downloadApiFile(request.url, filename, { params }, filename);
    ElMessage.success(t("assessmentScript.exportedAllRecordsMatchingTheFilters"));
  });
}
</script>

<template>
  <section v-if="active" class="panel result-review">
    <div class="title">
      <div>
        <h2>
          {{ selectedBatch?.name || t("batchBusiness.resultReview") }}
          <el-tag
            v-if="selectedBatch"
            :type="resultMode === 'live' ? 'warning' : 'success'"
            >{{
              resultMode === "live"
                ? t("assessmentTemplate.liveEstimate")
                : t("assessmentTemplate.finalResult")
            }}</el-tag
          >
        </h2>
        <p>
          {{
            resultMode === "live"
              ? t(
                  "assessmentTemplate.forProgressChecksOnlyNoOfficialRankingIsProducedExpandAStudentToInspectEachDimension",
                )
              : t(
                  "assessmentTemplate.statisticsAndRankingsCoverTheEntireAuthorizedScopeIndependentOfPagination",
                )
          }}
        </p>
      </div>
      <div class="search">
        <el-input
          v-model="resultFilters.keyword"
          :placeholder="t('batchBusiness.nameStudentNumberOrClass')"
          clearable
          @keyup.enter="reloadResults(1)"
        /><el-button :disabled="!selectedBatch" @click="reloadResults(1)">{{
          t("businessLabels.search")
        }}</el-button
        ><el-button :disabled="!selectedBatch" @click="openExportDialog">{{
          t("businessLabels.exportFiltered")
        }}</el-button>
      </div>
    </div>
    <el-empty
      v-if="!selectedBatch"
      :description="
        t(
          'assessmentTemplate.selectLiveOrFinalResultsFromAnAssessmentBatch',
        )
      "
    />
    <template v-else>
      <div class="result-filter-bar">
        <el-select
          v-model="resultFilters.grade"
          clearable
          :placeholder="t('businessLabels.allGrades')"
          @change="onResultGradeChange"
          ><el-option
            v-for="x in resultFilterOptions.grades"
            :key="x"
            :label="t('assessmentTemplate.enrolledYear', { year: x })"
            :value="x"
        /></el-select>
        <el-select
          v-model="resultFilters.collegeId"
          clearable
          :placeholder="t('businessLabels.allColleges')"
          @change="onResultCollegeChange"
          ><el-option
            v-for="x in resultFilterOptions.colleges"
            :key="x.collegeId"
            :label="x.name"
            :value="x.collegeId"
        /></el-select>
        <el-select
          v-model="resultFilters.majorId"
          clearable
          :placeholder="t('businessLabels.allMajors')"
          @change="onResultMajorChange"
          ><el-option
            v-for="x in resultMajors"
            :key="x.id"
            :label="x.name"
            :value="x.id"
        /></el-select>
        <el-select
          v-model="resultFilters.classId"
          clearable
          :placeholder="t('businessLabels.allClasses')"
          ><el-option
            v-for="x in resultClasses"
            :key="x.id"
            :label="x.name"
            :value="x.id"
        /></el-select>
        <el-button type="primary" @click="reloadResults(1)">{{
          t("assessmentTemplate.applyFilters")
        }}</el-button><el-button @click="resetResultFilters">{{
          t("businessLabels.reset")
        }}</el-button>
      </div>
      <el-alert
        v-if="resultMode === 'live'"
        class="workflow-alert"
        type="warning"
        :closable="false"
        :title="
          t(
            'assessmentTemplate.liveCalculationsChangeWithSourceDataDoNotShowRankingsAndDoNotReplaceLockingOrFinalAssessment',
          )
        "
      />
      <el-table :data="results">
        <el-table-column
          v-if="resultMode === 'live'"
          type="expand"
          width="48"
          ><template #default="{ row }"
            ><div class="live-detail-list">
              <div v-for="detail in row.details" :key="detail.id">
                <span
                  ><b>{{ detail.name }}</b
                  ><small>{{ detail.explanation }}</small></span
                ><span
                  >{{ detail.rawScore ?? "—" }} × {{ detail.weight }}%</span
                ><strong>{{ detail.weightedScore }}</strong
                ><el-tag
                  size="small"
                  :type="detail.isLocked ? 'success' : 'info'"
                  >{{
                    detail.isLocked
                      ? t("assessmentTemplate.lockedVVersion", {
                          version: detail.lockVersion,
                        })
                      : t("assessmentTemplate.live")
                  }}</el-tag
                >
              </div>
            </div></template
          ></el-table-column
        >
        <el-table-column
          prop="studentNumber"
          :label="t('businessLabels.studentNumber')"
        /><el-table-column
          prop="name"
          :label="t('businessLabels.name')"
        /><el-table-column
          prop="className"
          :label="t('businessLabels.class')"
        />
        <el-table-column
          :prop="
            resultMode === 'live' ? 'estimatedTotalScore' : 'totalScore'
          "
          :label="
            resultMode === 'live'
              ? t('assessmentTemplate.currentEstimatedScore')
              : t('batchBusiness.totalScore')
          "
        />
        <template v-if="resultMode === 'final'"
          ><el-table-column
            prop="classRank"
            :label="
              t('academicOverview.columns.classRank')
            " /><el-table-column
            prop="majorRank"
            :label="
              t('academicOverview.columns.majorRank')
            " /><el-table-column
            prop="collegeRank"
            :label="t('academicOverview.columns.collegeRank')"
        /></template>
        <el-table-column
          v-else
          :label="t('batchBusiness.calculationTime')"
          min-width="135"
          ><template #default="{ row }">{{
            formatDate(row.calculatedAt)
          }}</template></el-table-column
        >
        <el-table-column :label="t('batchBusiness.dataStatus')"
          ><template #default="{ row }"
            ><el-tag
              :type="
                row.missingRequiredDimensionCount ? 'warning' : 'success'
              "
              >{{
                row.missingRequiredDimensionCount
                  ? t("assessmentTemplate.countMissing", {
                      count: row.missingRequiredDimensionCount,
                    })
                  : t("assessmentTemplate.complete")
              }}</el-tag
            ></template
          ></el-table-column
        >
      </el-table>
      <el-pagination
        :current-page="resultPage"
        :page-size="pageSize"
        :total="resultTotal"
        layout="prev, pager, next, total"
        @current-change="reloadResults"
      />
    </template>
  </section>
  <CustomExportDialog ref="exportDialog" @export="exportResults" />
</template>

<style scoped>
.live-detail-list {
  padding: 8px 18px 14px 48px;
}
.live-detail-list > div {
  display: grid;
  grid-template-columns: minmax(220px, 1fr) auto 70px 100px;
  align-items: center;
  gap: 16px;
  padding: 11px 0;
  border-bottom: 1px solid #edf1f3;
}
.live-detail-list > div > span:first-child {
  display: flex;
  flex-direction: column;
}
.live-detail-list small {
  margin-top: 3px;
  color: var(--muted);
}
.live-detail-list strong {
  color: #087f5b;
}
@media (max-width: 760px) {
  .live-detail-list {
    padding-left: 12px;
  }
  .live-detail-list > div {
    grid-template-columns: 1fr auto;
  }
  .live-detail-list > div > span:first-child {
    grid-column: 1/-1;
  }
}
.result-filter-bar {
  display: grid;
  grid-template-columns: repeat(4, minmax(150px, 1fr)) auto auto;
  gap: 10px;
  margin: 0 0 16px;
  padding: 14px;
  border: 1px solid #e3ebe9;
  border-radius: var(--radius-xl);
  background: #f7faf9;
}
@media (max-width: 1100px) {
  .result-filter-bar {
    grid-template-columns: repeat(2, 1fr) auto auto;
  }
}
@media (max-width: 760px) {
  .result-filter-bar {
    grid-template-columns: 1fr 1fr;
  }
  .result-filter-bar .el-button {
    margin-left: 0;
  }
}
</style>
<style scoped src="../panel.css"></style>
