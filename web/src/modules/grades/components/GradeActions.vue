<script setup lang="ts">
import { useI18n } from "vue-i18n";
import type { GradeReview, RegisterAction, OperationalSheet } from "../types/operations";
import { computed, reactive, ref } from "vue";
import { ElMessage } from "element-plus";
import { Check, DocumentChecked, Download, EditPen, Promotion, Refresh, Upload } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";
import CustomExportDialog from "../../../components/CustomExportDialog.vue";
import { useGradeFiles } from "../composables/useGradeFiles";

const { t } = useI18n();
const props = defineProps<{
  detail: OperationalSheet;
  review: GradeReview;
  withGradeRegister: RegisterAction;
  statusLabels: Record<string, string>;
  registerBusy: boolean;
  autoSaveState: string;
  saveRecords: () => Promise<boolean>;
  loadDetail: () => Promise<void>;
}>();
const experimentGradeItemId = defineModel<string>({ required: true });
const {
  selectedGradeRecords, partialSubmitDialog, partialSubmitForm,
  openPartialSubmit, submitPartialGrades, submitSelectedStudentsForReview, submitSheet,
  returnDialog, returnComment, returnBatchId, approveSheet, openReturn, returnSheet, publishSheet,
} = props.review;
const evaluationToolDialog = ref(false);
const evaluationToolForm = reactive({
  passScore: 60,
  aMinimum: 90,
  bMinimum: 80,
  cMinimum: 70,
  dMinimum: 60,
});
const statusMeta = computed<
  Record<string, { icon: string; description: string }>
>(() => ({
  Draft: {
    icon: "📝",
    description: t("gradesScript.theInstructorIsEnteringGrades"),
  },
  Submitted: {
    icon: "📤",
    description: t("gradesScript.submittedForCollegeReview"),
  },
  Approved: {
    icon: "✅",
    description: t(
      "gradesScript.approvedByTheCollegeAwaitingUniversityPublication",
    ),
  },
  Published: {
    icon: "📢",
    description: t("gradesScript.gradesPublishedToStudents"),
  },
  Returned: {
    icon: "↩️",
    description: t(
      "gradesScript.returnedByTheCollegeTheInstructorMustReviseAndResubmit",
    ),
  },
}));

async function applyEvaluationTool() {
  try {
    const response = (
      await http.post(
        `/grades/sheets/${props.detail.id}/apply-evaluation-tool`,
        evaluationToolForm,
      )
    ).data;
    evaluationToolDialog.value = false;
    ElMessage.success(
      t("gradesScript.evaluations", { count: response.updated }),
    );
    await props.loadDetail();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function importExperimentScores() {
  if (!experimentGradeItemId.value) {
    ElMessage.warning(
      t("gradesScript.selectTheCourseGradeItemThatWillReceiveLabGrades"),
    );
    return;
  }

  try {
    const result = (
      await http.post(
        `/grades/sheets/${props.detail.id}/import-experiment-scores`,
        { gradeItemId: experimentGradeItemId.value },
      )
    ).data;
    const missingHint =
      result.missingCount > 0
        ? t("gradesScript.missing", { count: result.missingCount })
        : "";
    const lockedHint =
      result.lockedCount > 0
        ? t("gradesScript.lockedHint", { count: result.lockedCount })
        : "";
    ElMessage.success(
      t("gradesScript.importLab", {
        projects: result.publishedProjectCount,
        students: result.importedCount,
        missing: missingHint,
        locked: lockedHint,
      }),
    );
    await props.loadDetail();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

const { downloadTemplate, openGradeExport, exportGrades, chooseImportFile, handleImport } =
  useGradeFiles(() => props.detail, props.withGradeRegister, props.loadDetail);

defineExpose({ openGradeExport });
</script>

<template>
  <input
    ref="importFileInput"
    type="file"
    accept=".xlsx"
    style="display: none"
    @change="handleImport"
  />

  <footer class="grade-actions">
    <div class="workflow-status">
      <span
        >{{ statusMeta[detail.status]?.icon }}
        {{ statusLabels[detail.status] }}</span
      >
      <small>{{ statusMeta[detail.status]?.description }}</small>
      <small
        v-if="
          detail.needsCollegeReview &&
          (detail.status === 'Submitted' ||
            detail.status === 'Approved')
        "
        class="college-hint"
      >
        {{
          t("gradesTemplate.offeringCollegeCollege", {
            college: detail.needsCollegeReview,
          })
        }}
      </small>
      <small v-if="detail.canEdit" class="autosave-state">
        {{
          autoSaveState === "saving"
            ? t("experimentGradeTemplate.autosaving")
            : autoSaveState === "saved"
              ? t("experimentGradeTemplate.autosaved")
              : autoSaveState === "error"
                ? t(
                    "experimentGradeTemplate.autosaveFailedSaveManually",
                  )
                : t(
                    "experimentGradeTemplate.autosavesAfterOneMinuteOfInactivity",
                  )
        }}
      </small>
    </div>
    <div class="grade-actions-buttons">
      <div
        v-if="detail.canEdit && detail.items?.length"
        class="experiment-import"
      >
        <el-select
          v-model="experimentGradeItemId"
          :placeholder="
            t('gradesTemplate.selectACourseGradeComponent')
          "
          :aria-label="t('gradesTemplate.labGradeImportTarget')"
        >
          <el-option
            v-for="item in detail.items"
            :key="item.id"
            :label="`${item.name} ${item.weight}%`"
            :value="item.id"
          />
        </el-select>
        <el-button :icon="Refresh" @click="withGradeRegister(importExperimentScores)">{{
          t("workflowBatch.importLabGrades")
        }}</el-button>
      </div>
      <el-button
        v-if="detail.canEdit"
        :icon="Download"
        @click="downloadTemplate"
        >{{ t("businessLabels.downloadTemplate") }}</el-button
      >
      <el-button
        v-if="detail.canEdit"
        :icon="Upload"
        @click="chooseImportFile"
        >{{ t("workflowBatch.importExcel") }}</el-button
      >
      <el-button
        v-if="
          detail.canEdit && detail.evaluationMethod !== 'Percentage'
        "
        :icon="Refresh"
        @click="evaluationToolDialog = true"
        >{{ t("workflowBatch.gradingTool") }}</el-button
      >
      <el-button
        v-if="detail.canEdit"
        :icon="EditPen"
        @click="saveRecords()"
        >{{ t("workflowBatch.saveGrades") }}</el-button
      >
      <el-button
        v-if="detail.canEdit"
        plain
        :icon="DocumentChecked"
        @click="openPartialSubmit"
        >{{ t("workflowBatch.submitSelectedComponents") }}</el-button
      >
      <el-button
        v-if="detail.canEdit"
        type="primary"
        plain
        :icon="Promotion"
        @click="withGradeRegister(submitSelectedStudentsForReview)"
        >{{
          t("workflowBatch.submitSelectedStudentsForReview")
        }}</el-button
      >
      <el-button
        v-if="detail.canEdit"
        type="primary"
        :icon="Promotion"
        @click="withGradeRegister(submitSheet)"
        >{{ t("workflowBatch.submitForReview") }}</el-button
      >
      <el-button
        v-if="detail.canReview"
        type="danger"
        plain
        @click="openReturn"
        >{{ t("workflowBatch.returnForRevision") }}</el-button
      >
      <el-button
        v-if="detail.canReview"
        type="success"
        :icon="Check"
        @click="withGradeRegister(approveSheet)"
        >{{ t("workflowBatch.approve") }}</el-button
      >
      <el-button
        v-if="detail.canPublish"
        type="primary"
        :icon="Promotion"
        @click="withGradeRegister(publishSheet)"
        >{{ t("workflowBatch.publishGrades") }}</el-button
      >
    </div>
  </footer>

  <el-dialog
    v-model="partialSubmitDialog"
    :title="t('workflowBatch.submitGradesInBatches')"
    width="560px"
  >
    <el-alert
      :title="
        t('gradesTemplate.countStudentsSelected', {
          count: selectedGradeRecords.length,
        })
      "
      :description="
        t(
          'workflowBatch.theSelectedComponentsForSelectedStudentsLockImmediatelyOtherEntriesRemainEditableStudentsCannotSeeTheseGradesBeforeTheWholeSheetIsSubmittedForReview',
        )
      "
      type="info"
      :closable="false"
      show-icon
      style="margin-bottom: 16px"
    />
    <el-form label-position="top">
      <el-form-item
        :label="t('workflowBatch.selectComponentsForThisSubmission')"
        required
      >
        <el-checkbox v-model="partialSubmitForm.regularScore">
          {{
            t("gradesTemplate.courseworkWeight2", {
              weight: detail?.regularWeight,
            })
          }}
        </el-checkbox>
        <el-checkbox-group
          v-model="partialSubmitForm.gradeItemIds"
          class="partial-submit-items"
        >
          <el-checkbox
            v-for="item in detail?.items ?? []"
            :key="item.id"
            :value="item.id"
          >
            {{ item.name }}（{{ item.weight }}%）
          </el-checkbox>
        </el-checkbox-group>
        <el-checkbox v-model="partialSubmitForm.finalScore">
          {{
            t("gradesTemplate.finalExamWeight3", {
              weight: detail?.finalWeight,
            })
          }}
        </el-checkbox>
        <el-checkbox
          v-if="detail?.evaluationMethod !== 'Percentage'"
          v-model="partialSubmitForm.finalEvaluation"
        >
          {{ t("workflowBatch.finalEvaluation") }}
        </el-checkbox>
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="partialSubmitDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" :loading="registerBusy" @click="withGradeRegister(submitPartialGrades)">{{
        t("workflowBatch.confirmBatchSubmission")
      }}</el-button>
    </template>
  </el-dialog>

  <el-dialog
    v-model="evaluationToolDialog"
    :title="t('workflowBatch.instructorGradingTool')"
    width="560px"
  >
    <el-alert
      :title="
        t(
          'workflowBatch.generateFinalEvaluationsFromCurrentTotalScoresTheyCanBeAdjustedIndividuallyAfterward',
        )
      "
      type="info"
      :closable="false"
      style="margin-bottom: 16px"
    />
    <el-form
      v-if="detail?.evaluationMethod === 'PassFail'"
      label-position="top"
    >
      <el-form-item :label="t('workflowBatch.passingThreshold')">
        <el-input-number
          v-model="evaluationToolForm.passScore"
          :min="0"
          :max="100"
        />
      </el-form-item>
    </el-form>
    <el-form v-else label-position="top">
      <div class="form-grid">
        <el-form-item
          :label="t('gradesTemplate.minimumScoreForGrade', { grade: 'A' })"
          ><el-input-number
            v-model="evaluationToolForm.aMinimum"
            :min="0"
            :max="100"
        /></el-form-item>
        <el-form-item
          :label="t('gradesTemplate.minimumScoreForGrade', { grade: 'B' })"
          ><el-input-number
            v-model="evaluationToolForm.bMinimum"
            :min="0"
            :max="100"
        /></el-form-item>
        <el-form-item
          :label="t('gradesTemplate.minimumScoreForGrade', { grade: 'C' })"
          ><el-input-number
            v-model="evaluationToolForm.cMinimum"
            :min="0"
            :max="100"
        /></el-form-item>
        <el-form-item
          :label="t('gradesTemplate.minimumScoreForGrade', { grade: 'D' })"
          ><el-input-number
            v-model="evaluationToolForm.dMinimum"
            :min="0"
            :max="100"
        /></el-form-item>
      </div>
      <p class="field-hint">
        {{
          t(
            "workflowBatch.scoresBelowTheDThresholdAreAssignedEEIsAFailingGrade",
          )
        }}
      </p>
    </el-form>
    <template #footer>
      <el-button @click="evaluationToolDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" :loading="registerBusy" @click="withGradeRegister(applyEvaluationTool)">{{
        t("workflowBatch.generateEvaluations")
      }}</el-button>
    </template>
  </el-dialog>

  <el-dialog
    v-model="returnDialog"
    :title="
      returnBatchId
        ? t('gradesTemplate.returnSelectedStudentsGrades')
        : t('gradesTemplate.returnGradeSheet')
    "
    width="560px"
  >
    <el-form label-position="top">
      <el-form-item :label="t('workflowBatch.revisionInstructions')" required>
        <el-input
          v-model="returnComment"
          type="textarea"
          :rows="4"
          maxlength="500"
          show-word-limit
        />
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="returnDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="danger" :loading="registerBusy" @click="withGradeRegister(returnSheet)">{{
        t("workflowBatch.confirmReturn")
      }}</el-button>
    </template>
  </el-dialog>
  <CustomExportDialog ref="exportDialog" :hint="t('gradesScript.teachingClassExportHint')" @export="exportGrades" />
</template>

<style scoped>
.partial-submit-items {
  display: grid;
  width: 100%;
  padding-left: 24px;
}
.workflow-status {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.workflow-status span {
  font-weight: 650;
  font-size: 13px;
}
.workflow-status small {
  color: var(--muted);
  font-size: 11px;
}
.workflow-status .college-hint {
  color: #6b4e16;
  font-weight: 600;
}
.grade-actions {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
  padding: 12px 16px;
  border-top: 1px solid var(--line);
  background: #fafbfc;
}
.grade-actions-buttons {
  display: flex;
  gap: 8px;
  flex-wrap: wrap;
}
.experiment-import {
  display: flex;
  gap: 6px;
  align-items: center;
  padding-right: 8px;
  border-right: 1px solid var(--line);
}
.experiment-import .el-select {
  width: 165px;
}
@media (max-width: 760px) {
  .experiment-import {
    width: 100%;
    padding-right: 0;
    padding-bottom: 8px;
    border-right: 0;
    border-bottom: 1px solid var(--line);
  }
  .experiment-import .el-select {
    flex: 1;
    width: auto;
  }
}
</style>
