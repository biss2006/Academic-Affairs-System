<script setup lang="ts">
import { ElTableColumn } from "element-plus";
import { computed } from "vue";
import { useI18n } from "vue-i18n";
import { previewTotal } from "../preview";
import type { EntryRecord, EntrySheet } from "../types/register";

import { useScoreGridNavigation } from "../../../utils/scoreGridNavigation";
import { scoreClass } from "../score";

const { t } = useI18n();
const EntryColumn = ElTableColumn<EntryRecord>;
const props = defineProps<{
  detail: EntrySheet;
  missingRequiredOnly: boolean;
  examStatusLabels: Record<string, string>;
  gradeResultLabels: Record<string, string>;
}>();
const emit = defineEmits<{ selectionChange: [rows: EntryRecord[]] }>();
const { handleScoreGridKeydown } = useScoreGridNavigation("course-grade-entry");
const calcPreviewTotal = (record: EntryRecord) => previewTotal(props.detail, record);

const gradeResultOptions = computed(() =>
  props.detail?.evaluationMethod === "PassFail"
    ? ["Pass", "Fail"]
    : ["A", "B", "C", "D", "E"],
);

function isSubmitted(
  record: EntryRecord,
  componentType: string,
  gradeItemId = "00000000-0000-0000-0000-000000000000",
) {
  return record.scoreSubmissions?.some(
    (submission) =>
      submission.componentType === componentType &&
      submission.gradeItemId === gradeItemId,
  );
}

function hasSubmittedComponent(record: EntryRecord) {
  return Boolean(record.scoreSubmissions?.length);
}

function canSelectGradeRecord(record: EntryRecord) {
  return (
    !record.publishedAt &&
    !record.scoreSubmissions?.some(
      (submission) => submission.gradeSubmissionBatchId,
    )
  );
}

function isFailingScore(score: number | string | null | undefined) {
  return score != null && score !== "" && Number(score) < 60;
}

function inputScore(score: number | string | null | undefined) {
  return score == null || score === "" ? undefined : Number(score);
}

function itemScore(record: EntryRecord, gradeItemId: string) {
  return record.itemScores?.find(
    (itemScore) => itemScore.gradeItemId === gradeItemId,
  );
}

function missingRequiredLabel(record: EntryRecord) {
  if (record.examStatus !== "Normal") return "";
  if (props.detail.evaluationMethod !== "Percentage") {
    return gradeResultOptions.value.includes(record.result ?? "")
      ? ""
      : t("gradesTemplate.requiredEntriesMissing", {
          entries: t("workflowBatch.finalEvaluation"),
        });
  }
  const entries: string[] = [];
  if (props.detail.regularWeight > 0 && record.regularScore == null)
    entries.push(t("gradesScript.coursework"));
  for (const item of props.detail.items) {
    const score = itemScore(record, item.id);
    if (item.weight > 0 && score && score.score == null) entries.push(item.name);
  }
  if (props.detail.finalWeight > 0 && record.finalScore == null)
    entries.push(t("gradesScript.finalExam"));
  return entries.length
    ? t("gradesTemplate.requiredEntriesMissing", {
        entries: entries.join(t("academicPlanning.separator")),
      })
    : "";
}
</script>

<template>
  <div class="grade-table-scroll">
    <el-table
      :data="detail.records"
      :empty-text="t(missingRequiredOnly ? 'gradesTemplate.noMissingRequired' : 'gradesTemplate.noMatchingRecords')"
      class="data-table grade-entry-table"
      @selection-change="emit('selectionChange', $event)"
    >
      <EntryColumn
        v-if="detail.canEdit"
        type="selection"
        fixed
        width="44"
        :selectable="canSelectGradeRecord"
      />
      <EntryColumn
        :label="t('batchBusiness.student')"
        fixed
        min-width="165"
      >
        <template #default="{ row }">
          <div class="record-name">
            <b>{{ row.name }}</b>
            <span>{{ row.studentNumber }} · {{ row.className }}</span>
            <small v-if="row.publishedAt" class="published-record">{{
              t("workflowBatch.publishedEarly")
            }}</small>
            <small v-if="detail.canEdit" class="record-missing">{{ missingRequiredLabel(row) }}</small>
          </div>
        </template>
      </EntryColumn>
      <EntryColumn
        :label="
          t('gradesTemplate.courseworkWeight', {
            weight: detail.regularWeight,
          })
        "
        width="110"
      >
        <template #default="{ row }">
          <div
            class="score-cell"
            :class="{ 'is-failed': isFailingScore(row.regularScore) }"
            data-score-grid="course-grade-entry"
            :data-score-row="detail.records.indexOf(row)"
            data-score-column="0"
            @keydown="handleScoreGridKeydown"
          >
            <el-input-number
              v-if="
                detail.canEdit &&
                !isSubmitted(row, 'RegularScore') &&
                ['Normal', 'Deferred'].includes(row.examStatus)
              "
              :model-value="inputScore(row.regularScore)"
              @update:model-value="row.regularScore = $event ?? null"
              :min="0"
              :max="100"
              :controls="false"
              size="small"
            />
            <span v-else class="item-score-readonly">
              {{ row.regularScore ?? "—" }}
              <small v-if="isSubmitted(row, 'RegularScore')">{{
                t("workflowBatch.submitted")
              }}</small>
            </span>
          </div>
        </template>
      </EntryColumn>
      <EntryColumn
        v-for="item in detail.items"
        :key="item.id"
        :label="`${item.name} ${item.weight}%${item.sourceType === 'ExperimentSummary' ? t('gradesTemplate.labSnapshot') : ''}`"
        :width="item.sourceType === 'ExperimentSummary' ? 150 : 110"
      >
        <template #default="{ row }">
          <div
            class="score-cell"
            :class="{
              'is-failed': isFailingScore(
                itemScore(row, item.id)?.score,
              ),
            }"
            data-score-grid="course-grade-entry"
            :data-score-row="detail.records.indexOf(row)"
            :data-score-column="detail.items.indexOf(item) + 1"
            @keydown="handleScoreGridKeydown"
          >
            <el-input-number
              v-if="
                detail.canEdit &&
                !isSubmitted(row, 'GradeItemScore', item.id) &&
                ['Normal', 'Deferred'].includes(row.examStatus) &&
                item.sourceType !== 'ExperimentSummary'
              "
              :model-value="inputScore(itemScore(row, item.id)?.score)"
              @update:model-value="
                (val: number | undefined) => {
                  const found = itemScore(row, item.id);
                  if (found) found.score = val;
                }
              "
              :min="0"
              :max="100"
              :controls="false"
              size="small"
            />
            <span v-else class="item-score-readonly">
              {{ itemScore(row, item.id)?.score ?? "—" }}
              <small
                v-if="isSubmitted(row, 'GradeItemScore', item.id)"
                >{{ t("workflowBatch.submitted") }}</small
              >
              <small
                v-else-if="item.sourceType === 'ExperimentSummary'"
                >{{ t("workflowBatch.locked") }}</small
              >
            </span>
          </div>
        </template>
      </EntryColumn>
      <EntryColumn
        :label="
          t('gradesTemplate.finalExamWeight2', {
            weight: detail.finalWeight,
          })
        "
        width="110"
      >
        <template #default="{ row }">
          <div
            class="score-cell"
            :class="{ 'is-failed': isFailingScore(row.finalScore) }"
            data-score-grid="course-grade-entry"
            :data-score-row="detail.records.indexOf(row)"
            :data-score-column="detail.items.length + 1"
            @keydown="handleScoreGridKeydown"
          >
            <el-input-number
              v-if="
                detail.canEdit &&
                !isSubmitted(row, 'FinalScore') &&
                row.examStatus === 'Normal'
              "
              :model-value="inputScore(row.finalScore)"
              @update:model-value="row.finalScore = $event ?? null"
              :min="0"
              :max="100"
              :controls="false"
              size="small"
            />
            <span v-else class="item-score-readonly">
              {{ row.finalScore ?? "—" }}
              <small v-if="isSubmitted(row, 'FinalScore')">{{
                t("workflowBatch.submitted")
              }}</small>
            </span>
          </div>
        </template>
      </EntryColumn>
      <EntryColumn
        :label="t('gradesTemplate.finalScore')"
        width="90"
      >
        <template #default="{ row }">
          <div
            class="score-cell"
            :class="{
              'is-failed': isFailingScore(
                detail.canEdit &&
                  ['Normal', 'Deferred'].includes(row.examStatus)
                  ? calcPreviewTotal(row)
                  : row.totalScore,
              ),
            }"
          >
            <template
              v-if="
                detail.canEdit &&
                ['Normal', 'Deferred'].includes(row.examStatus)
              "
            >
              <b
                class="total-score preview"
                :class="scoreClass(calcPreviewTotal(row))"
              >
                {{ calcPreviewTotal(row) ?? "—" }}
              </b>
            </template>
            <b
              v-else
              class="total-score"
              :class="scoreClass(row.totalScore)"
              >{{ row.totalScore ?? "—" }}</b
            >
          </div>
        </template>
      </EntryColumn>
      <EntryColumn
        v-if="detail.evaluationMethod !== 'Percentage'"
        :label="t('workflowBatch.finalEvaluation')"
        width="125"
      >
        <template #default="{ row }">
          <el-select
            v-if="
              detail.canEdit &&
              !isSubmitted(row, 'FinalEvaluation') &&
              ['Normal', 'Deferred', 'Makeup'].includes(
                row.examStatus,
              )
            "
            v-model="row.result"
            clearable
            size="small"
          >
            <el-option
              v-for="value in gradeResultOptions"
              :key="value"
              :label="gradeResultLabels[value]"
              :value="value"
            />
          </el-select>
          <span v-else class="item-score-readonly">
            <b :class="{ 'is-failed': row.isPassed === false }">{{
              gradeResultLabels[row.result ?? ""] ?? "—"
            }}</b>
            <small v-if="isSubmitted(row, 'FinalEvaluation')">{{
              t("workflowBatch.submitted")
            }}</small>
          </span>
        </template>
      </EntryColumn>
      <EntryColumn
        :label="t('workflowBatch.examStatus')"
        width="115"
      >
        <template #default="{ row }">
          <el-select
            v-if="detail.canEdit && !hasSubmittedComponent(row) && row.examStatus !== 'Disqualified'"
            v-model="row.examStatus"
            size="small"
          >
            <el-option
              v-for="(label, value) in examStatusLabels"
              :key="value"
              :label="label"
              :value="value"
              :disabled="value === 'Disqualified'"
            />
          </el-select>
          <span v-else>{{ examStatusLabels[row.examStatus] }}</span>
        </template>
      </EntryColumn>
      <EntryColumn
        :label="t('businessLabels.notes')"
        min-width="140"
      >
        <template #default="{ row }">
          <el-input
            v-if="detail.canEdit && row.examStatus !== 'Disqualified'"
            v-model="row.notes"
            maxlength="300"
            size="small"
          />
          <span v-else>{{ row.notes || "—" }}</span>
        </template>
      </EntryColumn>
    </el-table>
  </div>
</template>

<style scoped>
.record-name .published-record {
  color: #2d8975;
  font-size: 10px;
  font-weight: 700;
}

.score-cell {
  min-height: 30px;
  margin: -5px;
  padding: 5px;
  display: flex;
  align-items: center;
  justify-content: center;
  border: 1px solid transparent;
  border-radius: var(--radius-xs);
}
.score-cell.is-failed {
  color: #b42318;
  background: #fdecec;
  border-color: #f4b8b2;
  font-weight: 700;
}
.score-cell.is-failed :deep(input) {
  color: #b42318;
  font-weight: 700;
}

/* Preview total score */
.total-score.preview {
  text-decoration: underline dashed;
  text-underline-offset: 3px;
  text-decoration-color: var(--muted);
  cursor: help;
}
.item-score-readonly {
  display: inline-flex;
  flex-direction: column;
  align-items: center;
  line-height: 1.1;
}
.item-score-readonly small {
  margin-top: 3px;
  color: #2d8975;
  font-size: 10px;
  font-weight: 650;
}
.record-missing {
  color: var(--el-color-warning-dark-2);
  overflow-wrap: anywhere;
}
.record-missing:empty {
  display: none;
}
</style>
