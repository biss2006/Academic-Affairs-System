<script setup lang="ts">
import { useFitnessDisplay } from "../composables/useFitnessDisplay";
import StudentFitnessResults from "../components/StudentFitnessResults.vue";
import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import FitnessBatchDialog from "../components/FitnessBatchDialog.vue";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, ref } from "vue";
import FitnessRecordDialog from "../components/FitnessRecordDialog.vue";
import { batchCode, genderCode, gradeCode, itemCode, statusCode, type EnumValue, type Item, type RecordRow } from "../records";
import { ElMessage, ElMessageBox } from "element-plus";
import {
  Download,
  Plus,
  Promotion,
  Refresh,
  Search,
  Upload,
} from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";
import { downloadApiFile } from "../../../api/excel";
import { useAuthStore } from "../../../stores/auth";

import FitnessStatistics from "../components/FitnessStatistics.vue";
import FitnessPublishDialog from "../components/FitnessPublishDialog.vue";
import { scoreText, type BatchSummary } from "../records";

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

const { statusLabels, gradeLabels, itemLabels, statusType, gradeType, duration, formatDate } = useFitnessDisplay();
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
const exportDialog = ref<InstanceType<typeof CustomExportDialog>>()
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
async function removeRecord(row: any) {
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
</script>

<template>
  <main class="fitness-page">
    <header class="fitness-hero page-heading">
      <div>
        <span class="section-kicker">{{ t('displayLabels.physicalHealth') }}</span>
        <h1>
          {{
            isStudent
              ? t("fitnessTemplate.myFitnessTests")
              : t("fitnessTemplate.fitnessTestResults")
          }}
        </h1>
        <p>
          {{
            isStudent
              ? t("fitnessTemplate.understandEachResultAndTrackYourProgress")
              : t(
                  "fitnessTemplate.manageEachFitnessTestBatchFromDataCollectionAndScoringThroughReviewAndPublication",
                )
          }}
        </p>
      </div>
      <el-button
        v-if="canManage"
        type="primary"
        size="large"
        :icon="Plus"
        @click="batchDialog = true"
        >{{ t("fitnessTemplate.newFitnessTestBatch") }}</el-button
      >
    </header>

    <StudentFitnessResults v-if="isStudent" :mine="mine" :loading="loading" />

    <template v-else>
      <section class="workflow-strip">
        <article>
          <span>01</span>
          <div>
            <b>{{ t("fitnessTemplate.createBatch") }}</b
            ><small>{{
              t("fitnessTemplate.setAcademicYearAndStandardVersion")
            }}</small>
          </div>
        </article>
        <i></i>
        <article>
          <span>02</span>
          <div>
            <b>{{ t("fitnessTemplate.enterAndReview") }}</b
            ><small>{{
              t("fitnessTemplate.scoreAutomaticallyAndHandleExceptions")
            }}</small>
          </div>
        </article>
        <i></i>
        <article>
          <span>03</span>
          <div>
            <b>{{ t("businessLabels.publishResults") }}</b
            ><small>{{
              t("fitnessTemplate.studentsSeePublishedDataOnly")
            }}</small>
          </div>
        </article>
      </section>
      <section class="panel">
        <div class="panel-title">
          <div>
            <span class="eyebrow">{{ t('displayLabels.testBatches') }}</span>
            <h2>{{ t("fitnessTemplate.fitnessTestBatches") }}</h2>
            <p>
              {{
                t(
                  "fitnessTemplate.selectABatchToViewDataQualityScoreDistributionAndStudentDetails",
                )
              }}
            </p>
          </div>
          <el-button
            circle
            :icon="Refresh"
            :aria-label="t('businessLabels.refresh')"
            @click="load(true)"
          />
        </div>
        <div class="filters batch-filters">
          <el-input
            v-model="batchKeyword"
            clearable
            :placeholder="t('batchBusiness.searchBatchNameOrAcademicYear')"
            @keyup.enter="load(true)"
            ><template #prefix
              ><el-icon><Search /></el-icon></template></el-input
          ><el-select
            v-model="batchStatus"
            clearable
            :placeholder="t('batchBusiness.allPublicationStatuses')"
            ><el-option
              :label="t('businessLabels.draft')"
              :value="1" /><el-option
              :label="t('businessLabels.published')"
              :value="2" /></el-select
          ><el-button type="primary" plain @click="load(true)">{{
            t("businessLabels.search")
          }}</el-button>
        </div>
        <el-table
          :data="batches"
          v-loading="loading"
          highlight-current-row
          row-key="id"
          @row-click="(row) => openBatch(row)"
          ><el-table-column :label="t('batchBusiness.batch')" min-width="250"
            ><template #default="{ row }"
              ><div class="batch-name">
                <b>{{ row.name }}</b
                ><small
                  >{{ row.academicYear }} ·
                  {{ formatDate(row.testDate) }}</small
                >
              </div></template
            ></el-table-column
          ><el-table-column
            :label="t('fitnessTemplate.recordBreakdown')"
            min-width="180"
            ><template #default="{ row }"
              ><div class="record-composition">
                <b>{{ row.recordCount }}</b
                ><span> {{ t("graduationAudits.people") }}</span
                ><small>{{
                  t("fitnessTemplate.normalNormalExemptExempt", {
                    normal: row.normalCount,
                    exempt: row.exemptCount,
                  })
                }}</small>
              </div></template
            ></el-table-column
          ><el-table-column :label="t('businessLabels.status')" width="170"
            ><template #default="{ row }"
              ><el-tag
                :type="batchCode(row.status) === 2 ? 'success' : 'info'"
                effect="plain"
                >{{
                  batchCode(row.status) === 2
                    ? t("fitnessTemplate.publishedVersionVersion", {
                        version: row.publicationCount,
                      })
                    : t("fitnessTemplate.incompleteDraft")
                }}</el-tag
              ></template
            ></el-table-column
          ><el-table-column width="90" align="right"
            ><template #default="{ $index }"
              ><el-button link type="primary" @click.stop="openBatch(batches[$index])">{{
                t("fitnessTemplate.open")
              }}</el-button></template
            ></el-table-column
          ></el-table
        >
        <div v-if="batchCursors.length || batchHasMore" class="pager">
          <el-button :disabled="!batchCursors.length" @click="previousBatch">{{
            t("businessLabels.previous")
          }}</el-button
          ><span>{{ t("fitnessTemplate.pagePage", { page: batchPage }) }}</span
          ><el-button
            type="primary"
            plain
            :disabled="!batchHasMore"
            @click="nextBatch"
            >{{ t("businessLabels.next") }}</el-button
          >
        </div>
      </section>

      <section v-if="selected" class="batch-workspace">
        <header class="workspace-heading">
          <div>
            <span class="eyebrow"
              >{{ selected.academicYear }} ·
              {{ formatDate(selected.testDate) }}</span
            >
            <h2>{{ selected.name }}</h2>
            <p>{{ selected.standardVersion }}</p>
          </div>
          <div v-if="canManage" class="actions">
            <el-button :icon="Download" @click="downloadTemplate">{{
              t("businessLabels.downloadTemplate")
            }}</el-button
            ><label class="upload"
              ><Upload />{{ t("businessLabels.batchImport")
              }}<input
                type="file"
                accept=".xlsx"
                @change="importExcel" /></label
            ><el-button :icon="Plus" @click="recordEditor?.editRecord()">{{
              t("fitnessTemplate.addRecord")
            }}</el-button
            ><el-button
              type="success"
              :icon="Promotion"
              :disabled="!summary?.totalCount"
              @click="publishDialog = true"
              >{{
                batchCode(selected.status) === 2
                  ? t("fitnessTemplate.republish")
                  : t("businessLabels.publishResults")
              }}</el-button
            >
          </div>
        </header>
        <el-alert
          v-if="
            batchCode(selected.status) === 1 && selected.publicationCount > 0
          "
          class="republish-alert"
          type="warning"
          :closable="false"
          show-icon
          :title="
            t(
              'fitnessTemplate.correctionsReturnedThisBatchToDraftAndMadeItInvisibleToStudentsRepublishAfterReview',
            )
          "
        />
        <FitnessStatistics :summary="summary" :grade-labels="gradeLabels" :status-labels="statusLabels" />
        <section class="records-panel">
          <div class="panel-title compact">
            <div>
              <h2>{{ t("fitnessTemplate.studentResultDetails") }}</h2>
              <p>
                {{
                  t(
                    "fitnessTemplate.filtersRunOnTheServerSummaryCardsAlwaysShowTheEntireBatch",
                  )
                }}
              </p>
            </div>
            <span class="result-count">{{
              t("fitnessTemplate.countRecordsOnThisPage", {
                count: records.length,
              })
            }}</span>
          </div>
          <div class="filters">
            <el-input
              v-model="recordKeyword"
              clearable
              :placeholder="t('businessLabels.studentSearch')"
              @keyup.enter="openBatch(selected)"
              ><template #prefix
                ><el-icon><Search /></el-icon></template></el-input
            ><el-select
              v-model="recordStatus"
              clearable
              :placeholder="t('fitnessTemplate.allTestStatuses')"
              ><el-option
                v-for="(label, value) in statusLabels"
                :key="value"
                :label="label"
                :value="Number(value)" /></el-select
            ><el-select
              v-model="recordGrade"
              clearable
              :placeholder="t('batchBusiness.allGradeLevels')"
              ><el-option
                v-for="(label, value) in gradeLabels"
                :key="value"
                :label="label"
                :value="Number(value)" /></el-select
            ><el-select
              v-model="recordStudentGrade"
              clearable
              :placeholder="t('businessLabels.allGrades')"
              @change="recordClassId = ''"
              ><el-option
                v-for="value in recordFilterOptions.grades"
                :key="value"
                :label="t('fitnessTemplate.enrolledYear', { year: value })"
                :value="value" /></el-select
            ><el-select
              v-model="recordCollegeId"
              clearable
              filterable
              :placeholder="t('businessLabels.allColleges')"
              @change="onRecordCollegeChange"
              ><el-option
                v-for="item in recordFilterOptions.colleges"
                :key="item.id"
                :label="item.name"
                :value="item.id" /></el-select
            ><el-select
              v-model="recordMajorId"
              clearable
              filterable
              :placeholder="t('businessLabels.allMajors')"
              @change="onRecordMajorChange"
              ><el-option
                v-for="item in recordMajors"
                :key="item.id"
                :label="item.name"
                :value="item.id" /></el-select
            ><el-select
              v-model="recordClassId"
              clearable
              filterable
              :placeholder="t('businessLabels.allClasses')"
              ><el-option
                v-for="item in recordClasses"
                :key="item.id"
                :label="item.name"
                :value="item.id" /></el-select
            ><el-checkbox v-model="attentionOnly">{{
              t("fitnessTemplate.needsAttentionOnly")
            }}</el-checkbox
            ><el-button
              type="primary"
              plain
              :icon="Search"
              @click="openBatch(selected)"
              >{{ t("businessLabels.filter") }}</el-button
            ><el-button @click="resetRecordFilters">{{
              t("businessLabels.reset")
            }}</el-button
            ><el-button :icon="Download" @click="openExportDialog">{{
              t("businessLabels.exportFiltered")
            }}</el-button>
          </div>
          <el-table
            :data="records"
            v-loading="loading"
            row-key="id"
            :empty-text="t('batchBusiness.noRecordsMatchTheFilters')"
            ><el-table-column type="expand"
              ><template #default="{ row }"
                ><div class="record-detail">
                  <div class="detail-meta">
                    <span
                      ><small>{{ t("businessLabels.college") }}</small
                      >{{ row.collegeName }}</span
                    ><span
                      ><small>{{
                        t("businessLabels.administrativeClass")
                      }}</small
                      >{{ row.className }}</span
                    ><span
                      ><small>{{ t("batchBusiness.yearGender") }}</small
                      >{{
                        t("fitnessTemplate.universityYearGradeGender", {
                          grade: row.gradeLevel,
                          gender: genderLabel(row.gender),
                        })
                      }}</span
                    ><span v-if="row.notes"
                      ><small>{{ t("businessLabels.notes") }}</small
                      >{{ row.notes }}</span
                    >
                  </div>
                  <div v-if="statusCode(row.status) === 1" class="detail-items">
                    <article
                      v-for="item in row.items.filter(
                        (x: Item) => itemCode(x.itemCode) >= 3,
                      )"
                      :key="itemCode(item.itemCode)"
                    >
                      <span>{{ itemLabels[itemCode(item.itemCode)] }}</span
                      ><b>{{
                        itemCode(item.itemCode) === 9
                          ? duration(item.value)
                          : `${item.value} ${item.unit}`
                      }}</b
                      ><small>{{
                        t("fitnessTemplate.scoreScoreWeightedWeighted", {
                          score: scoreText(item.score),
                          weighted: scoreText(item.weightedScore),
                        })
                      }}</small>
                    </article>
                  </div>
                  <el-alert
                    v-else
                    :closable="false"
                    :title="
                      row.specialReason ||
                      t('fitnessTemplate.noSpecialStatusExplanationProvided')
                    "
                    type="warning"
                    show-icon
                  /></div></template></el-table-column
            ><el-table-column
              :label="t('batchBusiness.student')"
              min-width="180"
              fixed
              ><template #default="{ row }"
                ><div class="student-cell">
                  <b>{{ row.name }}</b
                  ><small>{{ row.studentNumber }}</small>
                </div></template
              ></el-table-column
            ><el-table-column
              prop="className"
              :label="t('businessLabels.administrativeClass')"
              min-width="170"
              show-overflow-tooltip
            /><el-table-column :label="t('businessLabels.status')" width="100"
              ><template #default="{ row }"
                ><el-tag :type="statusType(row.status)" effect="plain">{{
                  statusLabels[statusCode(row.status)]
                }}</el-tag></template
              ></el-table-column
            ><el-table-column
              :label="t('batchBusiness.standardBonus')"
              width="130"
              ><template #default="{ row }"
                ><span v-if="row.standardScore != null"
                  >{{ scoreText(row.standardScore) }}
                  <small class="plus-score"
                    >+ {{ scoreText(row.bonusScore) }}</small
                  ></span
                ><span v-else>—</span></template
              ></el-table-column
            ><el-table-column
              :label="t('batchBusiness.overallScore')"
              width="155"
              ><template #default="{ row }"
                ><div v-if="row.totalScore != null" class="table-score">
                  <b>{{ scoreText(row.totalScore) }}</b
                  ><el-tag size="small" :type="gradeType(row.grade)">{{
                    gradeLabels[gradeCode(row.grade)]
                  }}</el-tag>
                </div>
                <span v-else>—</span></template
              ></el-table-column
            ><el-table-column
              v-if="canManage"
              :label="t('businessLabels.actions')"
              width="130"
              fixed="right"
              ><template #default="{ row }"
                ><el-button link type="primary" @click="editRecord(row.id)">{{
                  t("businessLabels.edit")
                }}</el-button
                ><el-button link type="danger" @click="removeRecord(row)">{{
                  t("businessLabels.delete")
                }}</el-button></template
              ></el-table-column
            ></el-table
          >
          <div v-if="recordCursors.length || recordHasMore" class="pager">
            <el-button
              :disabled="!recordCursors.length"
              @click="previousRecords"
              >{{ t("archive.previous") }}</el-button
            ><span>{{
              t("fitnessTemplate.pagePage", { page: recordPage })
            }}</span
            ><el-button
              type="primary"
              plain
              :disabled="!recordHasMore"
              @click="nextRecords"
              >{{ t("archive.next") }}</el-button
            >
          </div>
        </section>
      </section>
      <el-empty
        v-else-if="!loading && batches.length"
        :description="
          t('fitnessTemplate.selectAFitnessBatchToOpenItsGradingWorkspace')
        "
      />
    </template>

    <FitnessBatchDialog v-model="batchDialog" v-model:saving="saving" :load="load" />
    <FitnessRecordDialog
      v-if="selected && canManage"
      :key="selected.id"
      ref="recordEditor"
      v-model:saving="saving"
      :batch-id="selected.id"
      :status-labels="statusLabels"
      :gender-label="genderLabel"
      :refresh="refreshRecords"
    />
    <FitnessPublishDialog
      v-if="canManage && selected"
      v-model="publishDialog"
      v-model:saving="saving"
      :batch-id="selected.id"
      :summary="summary"
      :refresh-records="refreshRecords"
    />
  </main>
  <CustomExportDialog ref="exportDialog" @export="exportRecords" />
</template>

<style scoped src="../formGrid.css"></style>
<style scoped>
.fitness-page {
  padding-bottom: 48px;
  color: var(--ink);
}
.fitness-hero {
  margin-bottom: 20px;
}
.eyebrow {
  display: block;
  color: var(--teal);
  font-size: 11px;
  letter-spacing: 0.17em;
  font-weight: 800;
}
.panel-title p,
.workspace-heading p {
  margin: 0;
  color: var(--muted);
  line-height: 1.65;
}
.workflow-strip {
  display: flex;
  align-items: center;
  padding: 14px 18px;
  margin-bottom: 18px;
  border: 1px solid var(--line);
  border-radius: var(--radius-2xl);
  background: var(--surface);
}
.workflow-strip article {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 170px;
}
.workflow-strip article > span {
  display: grid;
  place-items: center;
  width: 34px;
  height: 34px;
  border-radius: 50%;
  background: var(--soft);
  color: var(--teal);
  font: 700 12px monospace;
}
.workflow-strip b,
.workflow-strip small {
  display: block;
}
.workflow-strip small {
  color: var(--muted);
  font-size: 11px;
}
.workflow-strip > i {
  height: 1px;
  flex: 1;
  margin: 0 14px;
  background: linear-gradient(90deg, var(--line), var(--teal), var(--line));
}
.panel,
.batch-workspace {
  background: var(--surface);
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
  box-shadow: var(--shadow-card);
}
.panel {
  margin-bottom: 18px;
  overflow: hidden;
}
.panel-title,
.workspace-heading {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 20px;
  padding: 22px 24px 16px;
}
.panel-title h2,
.workspace-heading h2 {
  margin: 6px 0;
  font-size: 21px;
}
.actions,
.filters,
.pager {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}
.filters {
  padding: 0 24px 18px;
}
.filters .el-input {
  max-width: 300px;
}
.filters .el-select {
  width: 165px;
}
.batch-filters .el-input {
  max-width: 360px;
}
.upload {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  height: 32px;
  box-sizing: border-box;
  border: 1px solid #dcdfe6;
  border-radius: var(--radius-xs);
  padding: 0 14px;
  color:var(--muted);
  cursor: pointer;
  font-size: 14px;
}
.upload svg {
  width: 1em;
}
.upload input {
  display: none;
}
.pager {
  justify-content: flex-end;
  padding: 14px 22px;
  color: var(--muted);
  font-size: 13px;
  border-top: 1px solid #edf2f1;
}
.batch-name b,
.batch-name small,
.student-cell b,
.student-cell small {
  display: block;
}
.batch-name small,
.student-cell small {
  margin-top: 4px;
  color: var(--muted);
  font-size: 12px;
}
.record-composition b {
  font-size: 19px;
}
.record-composition span,
.record-composition small {
  color: var(--muted);
  font-size: 12px;
}
.record-composition small {
  display: block;
}
.batch-workspace {
  margin-top: 20px;
  overflow: hidden;
}
.workspace-heading {
  padding: 25px 26px;
  background: linear-gradient(120deg, #f7fbfa, #fff);
}
.workspace-heading h2 {
  font-size: 25px;
}
.actions {
  justify-content: flex-end;
}
.republish-alert {
  border-radius: 0;
}
.records-panel {
  border-top: 1px solid var(--line);
}
.result-count {
  padding: 6px 10px;
  border-radius: var(--radius-control);
  background: #f1f6f5;
  color: var(--muted);
  font-size: 12px;
}
.record-detail {
  padding: 6px 30px 18px;
}
.detail-meta {
  display: flex;
  gap: 28px;
  flex-wrap: wrap;
  margin-bottom: 15px;
}
.detail-meta span {
  font-size: 13px;
}
.detail-meta small {
  display: block;
  color: var(--muted);
  font-size: 10px;
}
.detail-items {
  display: grid;
  grid-template-columns: repeat(4, minmax(120px, 1fr));
  gap: 8px;
}
.detail-items article {
  padding: 10px 12px;
  border: 1px solid #e4eeec;
  border-radius: var(--radius-control);
  background: #fbfdfc;
}
.detail-items span,
.detail-items small,
.detail-items b {
  display: block;
}
.detail-items span,
.detail-items small {
  color: var(--muted);
  font-size: 11px;
}
.detail-items b {
  margin: 4px 0;
  font-size: 14px;
}
.plus-score {
  color: var(--teal);
}
.table-score {
  display: flex;
  align-items: center;
  gap: 8px;
}
@media (max-width: 1000px) {
  .detail-items {
    grid-template-columns: repeat(2, 1fr);
  }
  .workflow-strip article {
    min-width: 0;
  }
  .workflow-strip small {
    display: none;
  }
}
@media (max-width: 760px) {
  .fitness-hero,
  .workspace-heading {
    align-items: flex-start;
    flex-direction: column;
  }
  .fitness-hero .el-button {
    width: 100%;
  }
  .workflow-strip article {
    display: block;
    text-align: center;
  }
  .workflow-strip article > span {
    margin: auto;
  }
  .filters .el-input,
  .filters .el-select {
    width: 100%;
    max-width: none;
  }
  .actions {
    justify-content: flex-start;
    margin-top: 14px;
  }
  .detail-items {
    grid-template-columns: 1fr 1fr;
  }
}
@media (max-width: 480px) {
  .detail-items {
    grid-template-columns: 1fr;
  }
  .record-detail {
    padding: 6px 16px 16px;
  }
}
</style>
