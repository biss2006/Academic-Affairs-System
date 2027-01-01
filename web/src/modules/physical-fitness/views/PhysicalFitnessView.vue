<script setup lang="ts">
import FitnessRecordTable from "../components/FitnessRecordTable.vue"
import StudentFitnessResults from "../components/StudentFitnessResults.vue"
import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import FitnessBatchDialog from "../components/FitnessBatchDialog.vue"
import FitnessRecordDialog from "../components/FitnessRecordDialog.vue"
import { batchCode } from "../records"
import { Download, Plus, Promotion, Refresh, Search, Upload } from "@element-plus/icons-vue"
import FitnessStatistics from "../components/FitnessStatistics.vue"
import FitnessPublishDialog from "../components/FitnessPublishDialog.vue"
import { usePhysicalFitnessPage } from '../composables/usePhysicalFitnessPage'

const {
  t, isStudent, canManage, loading, batches, batchKeyword, batchStatus, batchPage, batchCursors,
  batchHasMore, selected, summary, records, recordKeyword, recordStatus, recordGrade,
  recordStudentGrade, recordCollegeId, recordMajorId, recordClassId, recordFilterOptions,
  attentionOnly, recordPage, recordCursors, recordHasMore, mine, batchDialog, recordEditor,
  publishDialog, saving, statusLabels, gradeLabels, formatDate, recordMajors, recordClasses,
  genderLabel, load, openBatch, onRecordCollegeChange, onRecordMajorChange, resetRecordFilters,
  openExportDialog, exportRecords, nextBatch, previousBatch, nextRecords,
  previousRecords, refreshRecords, editRecord, removeRecord, downloadTemplate, importExcel,
} = usePhysicalFitnessPage()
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
          <FitnessRecordTable
            :records="records"
            :loading="loading"
            :can-manage="canManage"
            :gender-label="genderLabel"
            @edit="editRecord"
            @remove="removeRecord"
          />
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
<style scoped src="./PhysicalFitnessView.css"></style>
