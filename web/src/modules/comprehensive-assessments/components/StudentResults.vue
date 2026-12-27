<script setup lang="ts">
import { ref } from "vue";
import { Clock } from "@element-plus/icons-vue";
import { useI18n } from "vue-i18n";
import type { LiveResult, StudentResult } from "../types/studentResults";
import AppealDialog from "../components/AppealDialog.vue";
import { useBatchLabels, batchStatus } from "../composables/useBatchLabels";
import { scheduleType } from "../schedule";

defineProps<{
  myResults: StudentResult[];
  myLiveResults: LiveResult[];
  formatDate: (value?: string) => string;
}>();
defineEmits<{ saved: [] }>();

const { t } = useI18n();
const appealEditor = ref<InstanceType<typeof AppealDialog>>();
const { batchStatusLabels, scheduleLabels } = useBatchLabels();

function nextMilestone(result: LiveResult) {
  const next = result.scheduleNodes?.find(node => Date.parse(node.scheduledAt) > Date.now());
  return next ? [next] : [];
}
</script>

<template>
  <section v-if="myLiveResults.length" class="result-grid live-grid">
    <article
      v-for="result in myLiveResults"
      :key="result.id"
      class="result-card live-card"
    >
      <div class="result-head">
        <div>
          <div class="eyebrow">
            <span class="pulse-dot"></span
            >{{ t("assessmentTemplate.liveEstimateNotFinal") }}
          </div>
          <h2>{{ result.batchName }}</h2>
          <small>{{
            t("assessmentTemplate.dataUpdatedDate", {
              date: formatDate(result.calculatedAt),
            })
          }}</small>
        </div>
        <strong>{{ result.estimatedTotalScore }}</strong>
      </div>
      <div v-for="node in nextMilestone(result)" :key="node.scheduledAt" class="next-node">
        <Clock />{{
          t("assessmentTemplate.nextMilestoneNameDate", {
            name: scheduleLabels[scheduleType(node.nodeType)],
            date: formatDate(node.scheduledAt),
          })
        }}
      </div>
      <div
        v-for="detail in result.details"
        :key="detail.id"
        class="dimension-row"
      >
        <div>
          <b
            >{{ detail.name }}
            <el-tag
              size="small"
              :type="detail.isLocked ? 'success' : 'info'"
              >{{
                detail.isLocked
                  ? t("assessmentTemplate.lockedVVersion", {
                      version: detail.lockVersion,
                    })
                  : t("assessmentTemplate.live")
              }}</el-tag
            ></b
          ><small>{{ detail.explanation }}</small>
        </div>
        <span>{{ detail.rawScore ?? "—" }} × {{ detail.weight }}%</span
        ><strong>{{ detail.weightedScore }}</strong>
      </div>
      <el-alert
        type="info"
        :closable="false"
        :title="
          t(
            'assessmentTemplate.estimatesUpdateWithAcademicFitnessDormitoryAndReviewDataLockedDimensionsNoLongerChange',
          )
        "
      />
    </article>
  </section>
  <section v-if="myResults.length" class="result-grid">
    <article
      v-for="result in myResults"
      :key="result.id"
      class="result-card"
    >
      <div class="result-head">
        <div>
          <small
            >{{ result.academicYear }} ·
            {{ batchStatusLabels[result.status] }}</small
          >
          <h2>{{ result.batchName }}</h2>
        </div>
        <strong>{{ result.totalScore }}</strong>
      </div>
      <div class="rank-row">
        <span>{{
          t("assessmentTemplate.classRankRank", {
            rank: result.classRank ?? "—",
          })
        }}</span
        ><span>{{
          t("assessmentTemplate.majorRankRank", {
            rank: result.majorRank ?? "—",
          })
        }}</span
        ><span>{{
          t("assessmentTemplate.collegeRankRank", {
            rank: result.collegeRank ?? "—",
          })
        }}</span>
      </div>
      <div
        v-for="detail in result.details"
        :key="detail.id"
        class="dimension-row"
      >
        <div>
          <b>{{ detail.name }}</b
          ><small>{{ detail.explanation }}</small>
        </div>
        <span>{{ detail.rawScore ?? "—" }} × {{ detail.weight }}%</span
        ><strong>{{ detail.weightedScore }}</strong>
        <el-button
          v-if="batchStatus(result.status) === 4"
          link
          type="primary"
          @click="appealEditor?.openAppeal(result, detail)"
          >{{ t("assessmentTemplate.appealThisItem") }}</el-button
        >
      </div>
      <el-alert
        v-if="result.missingRequiredDimensionCount"
        type="warning"
        :closable="false"
        :title="
          t('assessmentTemplate.countRequiredDimensionsLackFinalData', {
            count: result.missingRequiredDimensionCount,
          })
        "
      />
    </article>
  </section>
  <el-empty
    v-if="!myResults.length && !myLiveResults.length"
    :description="
      t('assessmentTemplate.noOngoingOrPublishedAssessmentResults')
    "
  />
  <AppealDialog ref="appealEditor" @saved="$emit('saved')" />
</template>

<style scoped src="../cards.css"></style>
<style scoped>
.result-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(460px, 1fr));
  gap: 18px;
  margin-top: 20px;
}
.result-head h2 {
  margin: 4px 0;
}
.result-head strong {
  font-size: 40px;
  color: var(--teal);
}
.rank-row {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 8px;
  margin: 14px 0;
}
.dimension-row {
  display: grid;
  grid-template-columns: 1fr auto 54px auto;
  align-items: center;
  gap: 12px;
  padding: 12px 0;
  border-top: 1px solid #eef2f4;
}
.dimension-row div {
  display: flex;
  flex-direction: column;
}
.dimension-row small {
  color: var(--muted);
  margin-top: 3px;
}
@media (max-width: 760px) {
  .result-grid {
    grid-template-columns: 1fr;
  }
  .dimension-row {
    grid-template-columns: 1fr auto;
  }
}
.live-card {
  border-color: #8fd4ca;
  background: linear-gradient(180deg, #f4fffc, #fff 30%);
  box-shadow: 0 14px 35px #087f5b16;
}
.eyebrow {
  font-size: 12px;
  font-weight: 700;
  color: #087f5b;
  letter-spacing: 0.08em;
}
.pulse-dot {
  display: inline-block;
  width: 8px;
  height: 8px;
  margin-right: 7px;
  border-radius: 50%;
  background: #15a37d;
  box-shadow: 0 0 0 5px #15a37d1f;
}
.next-node {
  display: flex;
  align-items: center;
  gap: 7px;
  margin: 14px 0;
  padding: 10px 12px;
  border-radius: var(--radius-card);
  background: #eaf8f5;
  color: #17685f;
  font-size: 13px;
}
.next-node svg {
  width: 16px;
}
</style>
