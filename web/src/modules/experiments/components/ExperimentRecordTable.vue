<script setup lang="ts">
import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";
import { useScoreGridNavigation } from "../../../utils/scoreGridNavigation";
import { itemScore, previewTotal, type GradeItem, type GradeRecord } from "../gradeRecords";

const { t } = useI18n();
const records = defineModel<GradeRecord[]>({ required: true });
const props = defineProps<{
  items: GradeItem[];
  passScore: number;
  canEdit: boolean;
  participationLabels: Record<string, string>;
}>();
const { handleScoreGridKeydown } = useScoreGridNavigation(
  "experiment-grade-entry",
);
function failed(row: GradeRecord) {
  const total = previewTotal(row, props.items);
  return total != null && total < props.passScore;
}
</script>

<template>
  <el-table
    :data="records"
    row-key="id"
    border
    class="grade-record-table"
  >
    <el-table-column type="expand" width="48">
      <template #default="{ $index }">
        <div class="record-evidence">
          <label>
            <span>{{ t("workflowBatch.submissionOrReportURL") }}</span>
            <el-input
              v-if="canEdit"
              v-model="records[$index].submissionReference"
              maxlength="500"
            />
            <b v-else>{{
              records[$index].submissionReference ||
              t("experimentGradeTemplate.notRecorded")
            }}</b>
          </label>
          <label>
            <span>{{ t("workflowBatch.submittedAt") }}</span>
            <el-date-picker
              v-if="canEdit"
              v-model="records[$index].submittedAt"
              type="datetime"
              value-format="YYYY-MM-DDTHH:mm:ss"
              :placeholder="t('workflowBatch.notRecorded')"
            />
            <b v-else>{{
              records[$index].submittedAt
                ? new Date(records[$index].submittedAt).toLocaleString(
                    getDisplayLocale(),
                  )
                : t("experimentGradeTemplate.notRecorded")
            }}</b>
          </label>
          <label>
            <span>{{ t("workflowBatch.lateSubmission") }}</span>
            <el-switch v-if="canEdit" v-model="records[$index].isLate" />
            <b v-else>{{
              records[$index].isLate
                ? t("experimentGradeTemplate.yes")
                : t("experimentGradeTemplate.no")
            }}</b>
          </label>
          <label class="comment-field">
            <span>{{ t("workflowBatch.instructorComments") }}</span>
            <el-input
              v-if="canEdit"
              v-model="records[$index].teacherComment"
              type="textarea"
              maxlength="500"
              show-word-limit
            />
            <b v-else>{{
              records[$index].teacherComment || t("experimentGradeTemplate.none")
            }}</b>
          </label>
          <label
            v-for="item in items"
            :key="item.id"
            class="comment-field"
          >
            <span>{{
              t("experimentGradeTemplate.nameComment", {
                name: item.name,
              })
            }}</span>
            <el-input
              v-if="canEdit"
              :model-value="itemScore(records[$index], item.id)?.comment"
              maxlength="300"
              @update:model-value="
                (value: string) => {
                  const target = itemScore(records[$index], item.id);
                  if (target) target.comment = value;
                }
              "
            />
            <b v-else>{{
              itemScore(records[$index], item.id)?.comment ||
              t("experimentGradeTemplate.none")
            }}</b>
          </label>
        </div>
      </template>
    </el-table-column>
    <el-table-column
      :label="t('batchBusiness.student')"
      fixed
      min-width="180"
    >
      <template #default="{ $index }">
        <b>{{ records[$index].name }}</b>
        <small class="student-line"
          >{{ records[$index].studentNumber }} · {{ records[$index].className }}</small
        >
      </template>
    </el-table-column>
    <el-table-column
      :label="t('workflowBatch.participationStatus')"
      width="125"
    >
      <template #default="{ $index }">
        <el-select
          v-if="canEdit"
          v-model="records[$index].participationStatus"
          size="small"
        >
          <el-option
            v-for="(label, value) in participationLabels"
            :key="value"
            :label="label"
            :value="value"
          />
        </el-select>
        <span v-else>{{
          participationLabels[records[$index].participationStatus]
        }}</span>
      </template>
    </el-table-column>
    <el-table-column
      v-for="(item, columnIndex) in items"
      :key="item.id"
      :label="`${item.name} ${item.weight}%`"
      width="125"
    >
      <template #default="{ $index }">
        <div
          data-score-grid="experiment-grade-entry"
          :data-score-row="$index"
          :data-score-column="columnIndex"
          @keydown="handleScoreGridKeydown"
        >
          <el-input-number
            v-if="
              canEdit &&
              ['Completed', 'Makeup'].includes(records[$index].participationStatus)
            "
            :model-value="itemScore(records[$index], item.id)?.score"
            :min="0"
            :max="100"
            :step="0.5"
            :controls="false"
            size="small"
            @update:model-value="
              (value: number | undefined) => {
                const target = itemScore(records[$index], item.id);
                if (target) target.score = value;
              }
            "
          />
          <span v-else>{{ itemScore(records[$index], item.id)?.score ?? "—" }}</span>
        </div>
      </template>
    </el-table-column>
    <el-table-column
      :label="t('workflowBatch.safetyViolation')"
      width="105"
    >
      <template #default="{ $index }">
        <el-switch v-if="canEdit" v-model="records[$index].safetyViolation" />
        <el-tag
          v-else-if="records[$index].safetyViolation"
          type="danger"
          size="small"
          >{{ t("businessLabels.yes") }}</el-tag
        >
        <span v-else>{{ t("businessLabels.no") }}</span>
      </template>
    </el-table-column>
    <el-table-column :label="t('workflowBatch.attempts')" width="90">
      <template #default="{ $index }">
        <el-input-number
          v-if="canEdit"
          v-model="records[$index].attemptNumber"
          :min="1"
          :max="20"
          :controls="false"
          size="small"
        />
        <span v-else>{{ records[$index].attemptNumber }}</span>
      </template>
    </el-table-column>
    <el-table-column
      :label="t('workflowBatch.labTotal')"
      fixed="right"
      width="105"
    >
      <template #default="{ $index }">
        <b
          class="record-total"
          :class="{
            failed: failed(records[$index]),
          }"
        >
          {{ previewTotal(records[$index], items) ?? "—" }}
        </b>
      </template>
    </el-table-column>
  </el-table>
</template>

<style scoped>
.grade-record-table {
  width: calc(100% - 36px);
  margin: 0 18px;
}
.student-line {
  display: block;
  margin-top: 3px;
  color: var(--muted);
}
.record-total {
  color: var(--grade-teal);
  font:
    750 16px/1 Consolas,
    monospace;
}
.record-total.failed {
  color: #b5543d;
}
.record-evidence {
  padding: 14px 18px;
  display: grid;
  grid-template-columns: repeat(3, minmax(180px, 1fr));
  gap: 12px;
  background: #f7faf9;
}
.record-evidence label {
  display: grid;
  align-content: start;
  gap: 6px;
}
.record-evidence label > span {
  color: #536f78;
  font-size: 11px;
  font-weight: 700;
}
.record-evidence label > b {
  color: #304e58;
  font-size: 12px;
  font-weight: 500;
}
.record-evidence .comment-field {
  grid-column: span 2;
}
@media (max-width: 700px) {
  .record-evidence {
    grid-template-columns: 1fr;
  }
  .record-evidence .comment-field {
    grid-column: 1;
  }
}
</style>
