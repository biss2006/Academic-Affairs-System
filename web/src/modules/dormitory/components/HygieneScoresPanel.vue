<script setup lang="ts">
import { enumCode } from "../enumCode"
import CustomExportDialog from "../../../components/CustomExportDialog.vue"
import { Download, Upload } from "@element-plus/icons-vue"
import { useHygieneScoresPanel, type HygieneScoresPanelProps } from '../composables/useHygieneScoresPanel'

const props = defineProps<HygieneScoresPanelProps>()
const {
  t, editingBatch, scoreFile, saving, batches, selectedBatch, scores, scoreSummary, batchDialog,
  scoreDialog, batchPage, batchPageSize, batchTotal, scorePage, scorePageSize, scoreTotal,
  hygieneBuilding, hygieneFloor, batchForm, scoreRooms, scoreForm, scoreRoomsLoading,
  hygieneFloors, loadBatches, openBatch, openBatchForm, saveBatch, deleteBatch, searchScoreRooms,
  newScore, saveScore, publish, downloadScoreTemplate, exportSelected,
  openScoresExport, importScores,
} = useHygieneScoresPanel(props)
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
