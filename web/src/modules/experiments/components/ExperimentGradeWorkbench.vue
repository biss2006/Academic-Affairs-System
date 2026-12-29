<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed, ref } from "vue";
import { Download, EditPen, Refresh, Setting, Upload } from "@element-plus/icons-vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import ExperimentRecordTable from "./ExperimentRecordTable.vue";
import ExperimentReviewActions from "./ExperimentReviewActions.vue";
import ExperimentSchemeDialog from "./ExperimentSchemeDialog.vue";
import { previewTotal } from "../gradeRecords";
import { useGradeSheet } from "../composables/useGradeSheet";
import { useGradeImport } from "../composables/useGradeImport";

const props = defineProps<{
  load: () => Promise<void>;
  projectScheduleLabel: (project: any) => string;
  modeLabels: Record<string, string>;
  statusLabels: Record<string, string>;
  statusTypes: Record<string, string>;
  participationLabels: Record<string, string>;
}>();
const { t } = useI18n();
const schemeEditor = ref<InstanceType<typeof ExperimentSchemeDialog>>();
const reviewing = ref(false);
const {
  detail, detailDrawer, detailLoading, recordPage, recordPageSize, recordKeyword,
  saving, autoSaving, autoSaveState, openDetail, loadDetail, saveRecords, beforeSubmit,
} = useGradeSheet();
const { chooseImportFile, handleImport, downloadTemplate } =
  useGradeImport(detail, saving, autoSaving, loadDetail);

const metrics = computed(() => {
  const sheet = detail.value;
  let scored = 0;
  let total = 0;
  let passed = 0;
  if (sheet) {
    for (const record of sheet.records) {
      const score = previewTotal(record, sheet.items);
      if (score == null) continue;
      scored++;
      total += score;
      if (score >= Number(sheet.passScore) && !record.safetyViolation) passed++;
    }
  }
  return { average: scored ? (total / scored).toFixed(1) : "—", passed };
});

async function refreshSheet() {
  await loadDetail();
  await props.load();
}

async function syncParticipants() {
  if (!detail.value) return;
  try {
    const result = (
      await http.post(
        `/experiment-grades/sheets/${detail.value.id}/sync-participants`,
      )
    ).data;
    ElMessage.success(
      t("experimentGradesScript.synced", {
        added: result.added,
        removed: result.removed,
        total: result.total,
      }),
    );
    recordPage.value = 1;
    await loadDetail();
    await props.load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function openCreate(project: { id: string; name: string }) {
  schemeEditor.value?.openCreate(project);
}
defineExpose({ openDetail, openCreate });
</script>

<template>
  <ExperimentSchemeDialog ref="schemeEditor" :load="load" :load-detail="loadDetail" />

  <el-drawer
    v-model="detailDrawer"
    :title="t('workflowBatch.labGradingWorkspace')"
    size="94%"
    class="experiment-grade-drawer"
  >
    <div v-if="!detail && detailLoading" v-loading="true" class="grade-workbench"></div>
    <div v-else-if="!detail"><el-button @click="loadDetail">{{ t("common.reload") }}</el-button></div>
    <div v-else v-loading="detailLoading || reviewing || saving" class="grade-workbench">
      <header class="workbench-head">
        <div>
          <span
            >{{ detail.projectCode }} ·
            {{ modeLabels[detail.arrangementMode] }}</span
          >
          <h3>{{ detail.projectName }}</h3>
          <p>
            {{ detail.courseCode }} · {{ detail.courseName }} ·
            {{ detail.termName }}
          </p>
          <p class="project-schedule">{{ projectScheduleLabel(detail) }}</p>
        </div>
        <div class="workbench-status">
          <el-tag :type="statusTypes[detail.status] as any" effect="dark">{{
            statusLabels[detail.status]
          }}</el-tag>
          <small>{{
            t("experimentGradeTemplate.weightValuePassingThresholdScore", {
              weight: t("workflowBatch.projectContributionWeight"),
              value: detail.contributionWeight,
              score: detail.passScore,
            })
          }}</small>
        </div>
      </header>

      <section class="workbench-metrics">
        <div>
          <span>{{ t("eventAnalytics.students") }}</span
          ><b>{{ detail.recordTotal }}</b>
        </div>
        <div>
          <span>{{ t("workflowBatch.pageAverage") }}</span
          ><b>{{ metrics.average }}</b>
        </div>
        <div>
          <span>{{ t("workflowBatch.passedOnThisPage") }}</span
          ><b>{{ metrics.passed }}</b>
        </div>
        <div>
          <span>{{ t("workflowBatch.scoringItems") }}</span
          ><b>{{ detail.items.length }}</b>
        </div>
      </section>

      <div class="record-toolbar">
        <el-input
          v-model="recordKeyword"
          clearable
          :placeholder="t('workflowBatch.searchStudentNumberNameOrClass')"
          @keyup.enter="
            recordPage = 1;
            loadDetail();
          "
          @clear="
            recordPage = 1;
            loadDetail();
          "
        />
        <el-button
          @click="
            recordPage = 1;
            loadDetail();
          "
          >{{ t("businessLabels.search") }}</el-button
        >
        <el-button
          v-if="detail.canEdit"
          :icon="Refresh"
          @click="syncParticipants"
          >{{ t("workflowBatch.syncParticipants") }}</el-button
        >
        <el-button
          v-if="detail.canEdit"
          :icon="Setting"
          @click="detail && schemeEditor?.openSettings(detail)"
          >{{ t("workflowBatch.scoringRubric") }}</el-button
        >
      </div>

      <ExperimentRecordTable
        v-model="detail.records"
        :items="detail.items"
        :pass-score="detail.passScore"
        :can-edit="!!detail.canEdit"
        :participation-labels="participationLabels"
      />

      <el-pagination
        v-model:current-page="recordPage"
        v-model:page-size="recordPageSize"
        :total="detail.recordTotal"
        :page-sizes="[20, 50, 100]"
        layout="total, sizes, prev, pager, next"
        @current-change="loadDetail"
        @size-change="
          recordPage = 1;
          loadDetail();
        "
      />

      <input
        ref="importFileInput"
        type="file"
        accept=".xlsx"
        style="display: none"
        @change="handleImport"
      />

      <footer class="workbench-actions">
        <div>
          <b v-if="detail.reviewComment">{{
            t("experimentGradeTemplate.reviewCommentComment", {
              comment: detail.reviewComment,
            })
          }}</b>
          <span>{{
            t("experimentGradeTemplate.offeringCollegeCollege", {
              college: detail.courseCollegeName,
            })
          }}</span>
          <small v-if="detail.canEdit" class="autosave-state">
            {{
              autoSaveState === "saving"
                ? t("experimentGradeTemplate.autosaving")
                : autoSaveState === "saved"
                  ? t("experimentGradeTemplate.autosaved")
                  : autoSaveState === "error"
                    ? t("experimentGradeTemplate.autosaveFailedSaveManually")
                    : t(
                        "experimentGradeTemplate.autosavesAfterOneMinuteOfInactivity",
                      )
            }}
          </small>
        </div>
        <div>
          <el-button
            text
            type="primary"
            @click="
              $router.push({
                path: '/approvals',
                query: {
                  progressType: 'ExperimentGradeSheet',
                  progressId: detail.id,
                },
              })
            "
            >{{ t("approvalProgress.title") }}</el-button
          >
          <el-button
            v-if="detail.canEdit"
            :icon="Download"
            @click="downloadTemplate"
            >{{ t("businessLabels.downloadTemplate") }}</el-button
          >
          <el-button
            v-if="detail.canEdit"
            :icon="Upload"
            :loading="saving"
            :disabled="autoSaving || detailLoading"
            @click="chooseImportFile"
            >{{ t("courses.excelImport") }}</el-button
          >
          <el-button
            v-if="detail.canEdit"
            :icon="EditPen"
            :loading="saving || autoSaving"
            @click="saveRecords()"
            >{{ t("workflowBatch.saveThisPage") }}</el-button
          >
          <ExperimentReviewActions
            v-model:busy="reviewing"
            :sheet-id="detail.id"
            :can-edit="detail.canEdit"
            :can-review="detail.canReview"
            :can-publish="detail.canPublish"
            :disabled="saving || autoSaving || detailLoading"
            :before-submit="beforeSubmit"
            :refresh="refreshSheet"
          />
        </div>
      </footer>
    </div>
  </el-drawer>
</template>

<style scoped>
.grade-workbench {
  min-height: 100%;
  display: grid;
  align-content: start;
  gap: 15px;
  background: #f4f7f8;
}
.workbench-head {
  padding: 18px 22px;
  display: flex;
  justify-content: space-between;
  gap: 20px;
  border-bottom: 1px solid #d9e3e6;
  background: var(--surface);
}
.workbench-head span {
  color: #5d7c89;
  font:
    700 10px/1.3 Consolas,
    monospace;
}
.workbench-head h3 {
  margin: 5px 0;
  color: var(--grade-ink);
  font-size: 21px;
}
.workbench-head p {
  margin: 0;
  color: var(--muted);
}
.workbench-status {
  display: grid;
  justify-items: end;
  align-content: center;
  gap: 8px;
}
.workbench-status :deep(.el-tag) {
  font-weight: 700;
  letter-spacing: 0.02em;
}
.workbench-status small {
  color: #43596c;
  font-size: 12px;
  font-weight: 600;
}
.workbench-metrics {
  margin: 0 18px;
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  border: 1px solid #d9e4e6;
  background: var(--surface);
}
.workbench-metrics div {
  padding: 12px 16px;
  display: grid;
  gap: 3px;
  border-right: 1px solid #e2e9eb;
}
.workbench-metrics div:last-child {
  border-right: 0;
}
.workbench-metrics span {
  color: var(--muted);
  font-size: 11px;
}
.workbench-metrics b {
  color: var(--grade-ink);
  font-size: 20px;
}
.record-toolbar {
  margin: 0 18px;
  display: flex;
  gap: 8px;
}
.record-toolbar .el-input {
  max-width: 320px;
}
.grade-workbench > .el-pagination {
  margin: 0 18px;
  justify-content: flex-end;
}
.workbench-actions {
  padding: 15px 20px;
  display: flex;
  justify-content: space-between;
  gap: 14px;
  border-top: 1px solid #d9e3e6;
  background: var(--surface);
}
.workbench-actions > div {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}
.workbench-actions b {
  color: #a24f36;
  font-size: 12px;
}
.workbench-actions span {
  color: var(--muted);
  font-size: 12px;
}
@media (max-width: 700px) {
  .workbench-head,
  .workbench-actions {
    align-items: stretch;
    flex-direction: column;
  }
  .workbench-status {
    justify-items: start;
  }
  .workbench-metrics {
    grid-template-columns: repeat(2, 1fr);
  }
  .record-toolbar {
    flex-wrap: wrap;
  }
  .record-toolbar .el-input {
    max-width: none;
    flex: 1 1 100%;
  }
}
</style>
