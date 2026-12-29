<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed } from "vue";
import { CircleCheck, DataAnalysis, UserFilled, Warning } from "@element-plus/icons-vue";
import { gradeCode, scoreText, specialRecordCount, statusCode, type BatchSummary } from "../records";

const { t } = useI18n();
const { summary, gradeLabels } = defineProps<{
  summary?: BatchSummary;
  gradeLabels: Record<number, string>;
  statusLabels: Record<number, string>;
}>();
const specialCount = computed(() => specialRecordCount(summary));
const gradeDistribution = computed(() =>
  [4, 3, 2, 1].map((grade) => ({
    grade,
    label: gradeLabels[grade],
    count:
      summary?.gradeDistribution.find(
        (item) => gradeCode(item.grade) === grade,
      )?.count ?? 0,
  })),
);
function percentText(value: number | undefined) {
  return value == null ? "—" : `${Number(value).toFixed(1)}%`;
}
function gradePercent(count: number) {
  return summary?.scoredCount
    ? Math.round((count * 100) / summary.scoredCount)
    : 0;
}
</script>

<template>
  <div class="summary-grid">
    <article>
      <div class="summary-icon teal"><UserFilled /></div>
      <div>
        <small>{{ t("fitnessTemplate.visibleRecords") }}</small
        ><strong>{{ summary?.totalCount ?? 0 }}</strong
        ><span>{{ t("fitnessTemplate.currentDataScope") }}</span>
      </div>
    </article>
    <article>
      <div class="summary-icon blue"><DataAnalysis /></div>
      <div>
        <small>{{ t("academicOverview.metric.average") }}</small
        ><strong>{{ scoreText(summary?.averageScore) }}</strong
        ><span>{{
          t("fitnessTemplate.countValidScores", {
            count: summary?.scoredCount ?? 0,
          })
        }}</span>
      </div>
    </article>
    <article>
      <div class="summary-icon green"><CircleCheck /></div>
      <div>
        <small>{{ t("workflowBatch.passRate") }}</small
        ><strong>{{ percentText(summary?.passRate) }}</strong
        ><span>{{
          t("fitnessTemplate.countPassed", {
            count: summary?.passCount ?? 0,
          })
        }}</span>
      </div>
    </article>
    <article>
      <div class="summary-icon amber"><Warning /></div>
      <div>
        <small>{{ t("dataQuality.severities.warning") }}</small
        ><strong>{{
          specialCount +
          (summary?.gradeDistribution.find(
            (item) => gradeCode(item.grade) === 1,
          )?.count ?? 0)
        }}</strong
        ><span>{{ t("fitnessTemplate.failedOrSpecialStatus") }}</span>
      </div>
    </article>
  </div>
  <div class="analytics-row">
    <section class="distribution-card">
      <div class="section-heading">
        <div>
          <h3>{{ t("fitnessTemplate.gradeDistribution") }}</h3>
          <p>
            {{
              t(
                "fitnessTemplate.onlyNormalRecordsWithCompletedScoresAreCounted",
              )
            }}
          </p>
        </div>
        <strong>{{
          t("fitnessTemplate.highestScore", {
            score: scoreText(summary?.highestScore),
          })
        }}</strong>
      </div>
      <div class="grade-bars">
        <div v-for="item in gradeDistribution" :key="item.grade">
          <span>{{ item.label }}</span>
          <div>
            <i
              :class="`grade-${item.grade}`"
              :style="{ width: `${gradePercent(item.count)}%` }"
            ></i>
          </div>
          <b>{{ item.count }} {{ t("graduationAudits.people") }}</b
          ><small>{{ gradePercent(item.count) }}%</small>
        </div>
      </div>
    </section>
    <section class="quality-card">
      <h3>{{ t("fitnessTemplate.dataQuality") }}</h3>
      <p>
        {{
          t("fitnessTemplate.reviewExceptionalRecordsBeforePublishing")
        }}
      </p>
      <dl>
        <div v-for="code in [1, 2, 3, 4]" :key="code">
          <dt>
            <i :class="`status-${code}`"></i>{{ statusLabels[code] }}
          </dt>
          <dd>
            {{
              summary?.statusDistribution.find(
                (item) => statusCode(item.status) === code,
              )?.count ?? 0
            }}
          </dd>
        </div>
      </dl>
    </section>
  </div>
</template>

<style scoped>
.section-heading p {
  margin: 0;
  color: var(--muted);
  line-height: 1.65;
}
.summary-grid {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: 12px;
  padding: 20px 24px 14px;
  background: #f8fbfa;
}
.summary-grid article {
  display: flex;
  align-items: center;
  gap: 13px;
  padding: 16px;
  background: var(--surface);
  border: 1px solid #e5eeec;
  border-radius: var(--radius-card);
}
.summary-icon {
  display: grid;
  place-items: center;
  width: 40px;
  height: 40px;
  border-radius: var(--radius-xl);
}
.summary-icon svg {
  width: 19px;
}
.summary-icon.teal {
  background: #e6f5f2;
  color: #087f78;
}
.summary-icon.blue {
  background: #edf3fb;
  color: #35658b;
}
.summary-icon.green {
  background: #edf8ef;
  color: #3e8050;
}
.summary-icon.amber {
  background: #fff4e5;
  color: #aa6814;
}
.summary-grid small,
.summary-grid strong,
.summary-grid span {
  display: block;
}
.summary-grid small,
.summary-grid span {
  color: var(--muted);
  font-size: 11px;
}
.summary-grid strong {
  margin: 3px 0;
  font:
    700 25px ui-monospace,
    Consolas,
    monospace;
}
.analytics-row {
  display: grid;
  grid-template-columns: 1.55fr 0.75fr;
  gap: 14px;
  padding: 0 24px 20px;
  background: #f8fbfa;
}
.distribution-card,
.quality-card {
  padding: 19px 20px;
  border: 1px solid #e5eeec;
  border-radius: var(--radius-card);
  background: var(--surface);
}
.section-heading {
  display: flex;
  justify-content: space-between;
}
.section-heading h3,
.quality-card h3 {
  margin: 0 0 4px;
  font-size: 15px;
}
.section-heading p,
.quality-card p {
  font-size: 12px;
}
.section-heading > strong {
  font-size: 12px;
  color: var(--teal);
  background: var(--soft);
  padding: 6px 9px;
  border-radius: var(--radius-control);
}
.grade-bars {
  display: grid;
  gap: 9px;
  margin-top: 17px;
}
.grade-bars > div {
  display: grid;
  grid-template-columns: 48px 1fr 48px 34px;
  align-items: center;
  gap: 8px;
  font-size: 12px;
}
.grade-bars > div > div {
  height: 7px;
  border-radius: var(--radius-sm);
  background: #edf2f1;
  overflow: hidden;
}
.grade-bars i {
  display: block;
  height: 100%;
  min-width: 2px;
}
.grade-4 {
  background: #26946c;
}
.grade-3 {
  background: #3d7da5;
}
.grade-2 {
  background: #d49b38;
}
.grade-1 {
  background: #cf5c55;
}
.grade-bars small {
  color: var(--muted);
  text-align: right;
}
.quality-card dl {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 9px;
  margin: 16px 0 0;
}
.quality-card dl div {
  display: flex;
  justify-content: space-between;
  padding: 9px;
  background: #f7faf9;
  border-radius: var(--radius-control);
}
.quality-card dt {
  display: flex;
  align-items: center;
  gap: 6px;
  color: var(--muted);
  font-size: 12px;
}
.quality-card dt i {
  width: 7px;
  height: 7px;
  border-radius: 50%;
}
.status-1 {
  background: #29956f;
}
.status-2,
.status-3 {
  background: #dd8b31;
}
.status-4 {
  background: #84948f;
}
.quality-card dd {
  margin: 0;
  font-weight: 700;
}
@media (max-width: 1000px) {
  .summary-grid {
    grid-template-columns: 1fr 1fr;
  }
  .analytics-row {
    grid-template-columns: 1fr;
  }
}
@media (max-width: 760px) {
  .summary-grid {
    padding: 14px;
  }
  .analytics-row {
    padding: 0 14px 14px;
  }
}
@media (max-width: 480px) {
  .summary-grid {
    grid-template-columns: 1fr;
  }
  .grade-bars > div {
    grid-template-columns: 42px 1fr 42px;
  }
  .grade-bars small {
    display: none;
  }
}
</style>
