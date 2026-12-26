<script setup lang="ts">
import { onMounted, onUnmounted, ref } from "vue";
import { useI18n } from "vue-i18n";
import { Clock, DataAnalysis, Lock, Plus, Refresh, Stamp, Unlock } from "@element-plus/icons-vue";
import CreateBatchDialog from "./CreateBatchDialog.vue";
import ScheduleDialog from "./ScheduleDialog.vue";
import { useBatchActions } from "../composables/useBatchActions";
import { useBatchLabels, batchStatus } from "../composables/useBatchLabels";
import { enumCode, scheduleType, lockStatus, allDimensionsLocked } from "../schedule";
import type { AssessmentBatch } from "../types/batches";
import type { AssessmentScheme } from "../types/assessment";

const props = defineProps<{
  batches: AssessmentBatch[];
  schemes: AssessmentScheme[];
  terms: { id: string; name: string }[];
  canEdit: boolean;
  canPublish: boolean;
  formatDate: (value?: string) => string;
  reload: () => Promise<void>;
}>();
const emit = defineEmits<{ live: [batch: AssessmentBatch]; final: [batch: AssessmentBatch] }>();
const { t } = useI18n();
const batchEditor = ref<InstanceType<typeof CreateBatchDialog>>();
const scheduleEditor = ref<InstanceType<typeof ScheduleDialog>>();
const { batchStatusLabels, scheduleLabels } = useBatchLabels();
const { changeStatus, calculateLive, calculate, lockDimension, unlockDimension, publicize, publish } = useBatchActions(props.reload);
const calculationStatus = (v: unknown) =>
  enumCode(v, {
    NotStarted: 0,
    Queued: 1,
    Running: 2,
    Succeeded: 3,
    Failed: 4,
  });
const scheduleNow = ref(Date.now());
let scheduleClock: ReturnType<typeof setInterval> | undefined;
const scheduleNodeArrived = (node: { scheduledAt: string }) =>
  Number.isFinite(new Date(node.scheduledAt).getTime()) &&
  new Date(node.scheduledAt).getTime() <= scheduleNow.value;
onMounted(() => {
  scheduleClock = setInterval(() => { scheduleNow.value = Date.now(); }, 60_000);
});
onUnmounted(() => { if (scheduleClock) clearInterval(scheduleClock); });

function isLater(calculated?: string | null, previous?: string | null) {
  if (!calculated || previous === undefined) return false;
  return Date.parse(calculated) > (previous === null ? 0 : Date.parse(previous));
}
</script>

<template>
  <section class="panel">
    <div class="title">
      <div>
        <h2>{{ t("assessmentTemplate.termAssessmentPlans") }}</h2>
        <p>
          {{
            t(
              "assessmentTemplate.afterPublicationAtTheStartOfTermEstimatesUpdateUntilDimensionsAreLockedThenFinalResultsAreCalculatedAnnouncedAndPublished",
            )
          }}
        </p>
      </div>
      <el-button
        v-if="canEdit"
        type="primary"
        :icon="Plus"
        :disabled="
          !schemes.some((x) => x.status === 'Published' || x.status === 2)
        "
        @click="batchEditor?.open()"
        >{{ t("evaluationBatch.newPlan2") }}</el-button
      >
    </div>
    <div class="batch-grid">
      <article v-for="row in batches" :key="row.id">
        <div class="batch-top">
          <el-tag>{{ batchStatusLabels[row.status] }}</el-tag
          ><small>{{ row.academicYear }}</small>
        </div>
        <h3>{{ row.name }}</h3>
        <p>
          {{ row.schemeName }} v{{ row.schemeVersion }} ·
          {{ row.collegeName }}
        </p>
        <div class="stage-track" :data-stage="batchStatus(row.status)">
          <span>{{ t("assessmentTemplate.collection") }}</span
          ><span>{{ t("assessmentTemplate.initialReview") }}</span
          ><span>{{ t("assessmentTemplate.calculation") }}</span
          ><span>{{ t("assessmentTemplate.publicNotice") }}</span
          ><span>{{ t("businessLabels.publish") }}</span>
        </div>
        <div v-if="row.scheduleNodes?.length" class="schedule-strip">
          <div v-for="node in row.scheduleNodes" :key="node.id">
            <i
              :class="{
                done: node.status === 'Completed' || node.status === 2,
                arrived: row.planPublishedAt && scheduleNodeArrived(node) && node.status !== 'Completed' && node.status !== 2,
              }"
              :title="node.status === 'Completed' || node.status === 2 ? t('assessmentScript.milestoneCompleted') : row.planPublishedAt && scheduleNodeArrived(node) ? t('assessmentScript.milestoneTimeReached') : t('assessmentScript.milestoneUpcoming')"
            ></i
            ><span>{{
              scheduleLabels[scheduleType(node.nodeType)] ??
              t("assessmentTemplate.otherMilestone")
            }}</span
            ><b>{{ formatDate(node.scheduledAt) }}</b>
          </div>
        </div>
        <small v-if="row.scheduleNodes?.length" class="schedule-legend">{{ t('assessmentScript.milestoneLegend') }}</small>
        <div class="metrics">
          <span
            ><b>{{ row.resultCount }}</b
            >{{ t("businessLabels.result") }}</span
          ><span
            ><b>{{ row.declarationCount }}</b
            >{{ t("assessmentTemplate.submissions") }}</span
          ><span :class="{ urgent: row.pendingDeclarationCount }"
            ><b>{{ row.pendingDeclarationCount }}</b
            >{{ t("assessmentTemplate.pendingReview") }}</span
          ><span :class="{ urgent: row.pendingAppealCount }"
            ><b>{{ row.pendingAppealCount }}</b
            >{{ t("attendanceBatch.appeal") }}</span
          >
        </div>
        <div
          v-if="row.dimensionLocks?.length && row.planPublishedAt"
          class="lock-board"
        >
          <div class="lock-board-title">
            <span
              ><Lock />{{ t("assessmentTemplate.dimensionLocking") }}</span
            ><small
              >{{
                row.dimensionLocks.filter(
                  (x) => lockStatus(x.status) === 3,
                ).length
              }}/{{ row.dimensionLocks.length }}
              {{ t("workflowBatch.locked") }}</small
            >
          </div>
          <div
            v-for="dimension in row.dimensionLocks"
            :key="dimension.id"
            class="lock-row"
          >
            <div>
              <b>{{ dimension.dimensionName }}</b
              ><small>{{
                lockStatus(dimension.status) === 3
                  ? t("assessmentTemplate.vVersionDateCountStudents", {
                      version: dimension.version,
                      date: formatDate(dimension.lockedAt),
                      count: dimension.studentCount,
                    })
                  : dimension.plannedLockAt
                    ? t("assessmentTemplate.plannedDate", {
                        date: formatDate(dimension.plannedLockAt),
                      })
                    : t("assessmentTemplate.awaitingLock")
              }}</small>
            </div>
            <el-tag
              :type="
                lockStatus(dimension.status) === 3
                  ? 'success'
                  : lockStatus(dimension.status) === 4
                    ? 'danger'
                    : 'info'
              "
              >{{
                lockStatus(dimension.status) === 3
                  ? t("workflowBatch.locked")
                  : lockStatus(dimension.status) === 4
                    ? t("dataQuality.statuses.Failed")
                    : t("assessmentTemplate.live")
              }}</el-tag
            >
            <el-button
              v-if="canEdit && lockStatus(dimension.status) !== 3"
              link
              type="primary"
              :icon="Lock"
              :disabled="calculationStatus(row.liveCalculationStatus) !== 3"
              @click="lockDimension(row, dimension)"
              >{{ t("assessmentTemplate.lock") }}</el-button
            >
            <el-button
              v-else-if="canPublish"
              link
              type="warning"
              :icon="Unlock"
              @click="unlockDimension(row, dimension)"
              >{{ t("assessmentTemplate.unlock") }}</el-button
            >
          </div>
        </div>
        <el-alert
          v-if="
            row.acceptedAppealCount &&
            calculationStatus(row.calculationStatus) !== 3
          "
          class="workflow-alert"
          type="warning"
          :closable="false"
          :title="
            t(
              'assessmentTemplate.anAppealWasUpheldCorrectTheSourceDataRecalculateAndPublishAnotherNotice',
            )
          "
        />
        <div class="actions">
          <el-button
            v-if="canEdit && batchStatus(row.status) === 1"
            type="primary"
            @click="changeStatus(row, 2)"
            >{{ t("assessmentTemplate.publishTermPlan") }}</el-button
          >
          <el-button
            v-if="canEdit && batchStatus(row.status) === 2"
            type="warning"
            @click="changeStatus(row, 3)"
            >{{ t("assessmentTemplate.closeSubmissions") }}</el-button
          >
          <el-button
            v-if="
              canEdit &&
              row.planPublishedAt &&
              ![1, 2].includes(calculationStatus(row.liveCalculationStatus))
            "
            :icon="Refresh"
            @click="calculateLive(row)"
            >{{ t("assessmentTemplate.refreshEstimates") }}</el-button
          >
          <el-button
            v-if="canEdit"
            :icon="Clock"
            @click="scheduleEditor?.openSchedule(row)"
            >{{ t("assessmentTemplate.editMilestones") }}</el-button
          >
          <el-tooltip
            :disabled="!row.planPublishedAt || allDimensionsLocked(row)"
            :content="
              t('assessmentTemplate.lockAllAssessmentDimensionsFirst')
            "
            ><span
              ><el-button
                v-if="
                  canEdit &&
                  batchStatus(row.status) >= 3 &&
                  ![1, 2].includes(calculationStatus(row.calculationStatus))
                "
                :disabled="
                  Boolean(row.planPublishedAt) && !allDimensionsLocked(row)
                "
                @click="calculate(row)"
                >{{
                  batchStatus(row.status) === 5
                    ? t("assessmentTemplate.recalculateRevision")
                    : batchStatus(row.status) === 4
                      ? t("assessmentTemplate.recalculateAfterAppeal")
                      : t("assessmentTemplate.calculateFinalResults")
                }}</el-button
              ></span
            ></el-tooltip
          >
          <el-button
            v-if="
              canEdit &&
              calculationStatus(row.calculationStatus) === 3 &&
              (batchStatus(row.status) === 3 ||
                (batchStatus(row.status) === 4 &&
                  isLater(row.calculatedAt, row.publicityStartsAt)) ||
                (batchStatus(row.status) === 5 &&
                  isLater(row.calculatedAt, row.publishedAt)))
            "
            type="success"
            @click="publicize(row)"
            >{{
              batchStatus(row.status) === 4
                ? t("assessmentTemplate.publishNoticeAgain")
                : batchStatus(row.status) === 5
                  ? t("assessmentTemplate.publishRevisedResultsForNotice")
                  : t("assessmentTemplate.startPublicNotice")
            }}</el-button
          >
          <el-button
            v-if="
              canPublish &&
              batchStatus(row.status) === 4 &&
              calculationStatus(row.calculationStatus) === 3
            "
            type="success"
            :icon="Stamp"
            @click="publish(row)"
            >{{ t("batchBusiness.finalPublication") }}</el-button
          >
          <el-button
            v-if="row.liveCalculatedAt"
            :icon="DataAnalysis"
            @click="emit('live', row)"
            >{{ t("assessmentTemplate.viewLiveResults") }}</el-button
          >
          <el-button
            v-if="row.resultCount"
            :icon="DataAnalysis"
            @click="emit('final', row)"
            >{{ t("assessmentTemplate.viewFinalResults") }}</el-button
          >
        </div>
        <el-alert
          v-if="row.calculationError"
          type="error"
          :closable="false"
          :title="row.calculationError"
        />
        <el-alert
          v-if="row.liveCalculationError"
          type="error"
          :closable="false"
          :title="
            t('assessmentTemplate.liveCalculationFailedError', {
              error: row.liveCalculationError,
            })
          "
        />
      </article>
    </div>
  </section>
  <CreateBatchDialog ref="batchEditor" :schemes="schemes" :terms="terms" @saved="reload" />
  <ScheduleDialog ref="scheduleEditor" @saved="reload" />
</template>

<style scoped src="../panel.css"></style>
<style scoped src="../cards.css"></style>
<style scoped src="../batches.css"></style>
