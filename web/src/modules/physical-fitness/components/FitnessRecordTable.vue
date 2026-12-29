<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { gradeCode, itemCode, scoreText, statusCode, type EnumValue, type Item, type RecordRow } from "../records";
import { useFitnessDisplay } from "../composables/useFitnessDisplay";

defineProps<{
  records: RecordRow[];
  loading: boolean;
  canManage: boolean;
  genderLabel: (gender: EnumValue) => string;
}>();
const emit = defineEmits<{ edit: [id: string]; remove: [id: string] }>();
const { t } = useI18n();
const { statusLabels, gradeLabels, itemLabels, statusType, gradeType, duration } = useFitnessDisplay();
</script>

<template>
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
        ><el-button link type="primary" @click="emit('edit', row.id)">{{
          t("businessLabels.edit")
        }}</el-button
        ><el-button link type="danger" @click="emit('remove', row.id)">{{
          t("businessLabels.delete")
        }}</el-button></template
      ></el-table-column
    ></el-table
  >
</template>

<style scoped>
.student-cell b,
.student-cell small {
  display: block;
}
.student-cell small {
  margin-top: 4px;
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
}
@media (max-width: 760px) {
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
