<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { reactive, ref, watch } from "vue";
import { Plus } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();

const props = defineProps<{
  isTeacher: boolean;
  teacherRole: boolean;
  canReview: boolean;
}>();
const closureTasks = ref<any[]>([]);
const closurePlans = ref<any[]>([]);
const closureTracking = ref<any>(null);
const observationDialog = ref(false);
const planDialog = ref(false);
const reviewDialog = ref(false);
const reviewingPlan = ref<any>(null);
const observationForm = reactive({
  teachingTaskId: "",
  source: 1,
  score: 80,
  strengths: "",
  issues: "",
  recommendation: "",
});
const planForm = reactive({
  teachingTaskId: "",
  problemSummary: "",
  actions: "",
  dueDate: "",
});
const reviewForm = reactive({ isApproved: true, comment: "" });

let request = 0;
async function loadClosure() {
  const current = ++request;
  try {
    const [tasks, plans, tracking] = await Promise.all([
      http.get("/evaluations/closure/tasks"),
      props.teacherRole ? http.get("/evaluations/closure/my-plans") : undefined,
      props.canReview ? http.get("/evaluations/closure/tracking") : undefined,
    ]);
    if (current !== request) return;
    closureTasks.value = tasks.data;
    closurePlans.value = plans?.data ?? [];
    closureTracking.value = tracking?.data ?? null;
  } catch (error) {
    if (current === request) ElMessage.error(apiErrorMessage(error));
  }
}

watch(() => [props.teacherRole, props.canReview], loadClosure, { immediate: true });

function openObservation(task: any) {
  Object.assign(observationForm, {
    teachingTaskId: task.id,
    source: props.teacherRole ? 1 : 2,
    score: 80,
    strengths: "",
    issues: "",
    recommendation: "",
  });
  observationDialog.value = true;
}
async function submitObservation() {
  try {
    await http.post("/evaluations/closure/observations", observationForm);
    ElMessage.success(
      t("evaluationBatch.evaluationAddedToTheTeachingImprovementProcess"),
    );
    observationDialog.value = false;
    await loadClosure();
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}
function openPlan(task?: any) {
  Object.assign(planForm, {
    teachingTaskId: task?.id ?? "",
    problemSummary: "",
    actions: "",
    dueDate: "",
  });
  planDialog.value = true;
}
async function submitPlan() {
  try {
    await http.post("/evaluations/closure/plans", {
      ...planForm,
      dueDate: planForm.dueDate || null,
    });
    ElMessage.success(t("evaluationBatch.improvementPlanSubmitted"));
    planDialog.value = false;
    await loadClosure();
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}
async function completePlan(id: string) {
  try {
    await http.post(`/evaluations/closure/plans/${id}/complete`);
    ElMessage.success(t("evaluationBatch.submittedForReview"));
    await loadClosure();
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}
function openReview(plan: any) {
  reviewingPlan.value = plan;
  Object.assign(reviewForm, { isApproved: true, comment: "" });
  reviewDialog.value = true;
}
async function submitReview() {
  try {
    await http.post(
      `/evaluations/closure/plans/${reviewingPlan.value.id}/review`,
      reviewForm,
    );
    ElMessage.success(t("evaluationBatch.reviewCompleted"));
    reviewDialog.value = false;
    await loadClosure();
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}
function planStatus(status: string) {
  return (
    (
      {
        Draft: t("businessLabels.draft"),
        Submitted: t("evaluationBatch.awaitingImplementation"),
        InProgress: t("evaluationBatch.inProgress"),
        Completed: t("evaluationBatch.awaitingReview"),
        Rework: t("evaluationBatch.reworkRequired"),
        Reviewed: t("evaluationBatch.reviewPassed"),
      } as Record<string, string>
    )[status] ?? status
  );
}
</script>

<template>
  <section v-if="isTeacher" class="data-card closure-card">
    <div class="closure-heading">
      <div>
        <span class="section-kicker">{{ t('displayLabels.improvementLoop') }}</span>
        <h3>{{ t("evaluationBatch.teachingImprovementPlans") }}</h3>
        <p>
          {{
            t(
              "evaluationBatch.turnEvaluationFindingsIntoActionsThatCanBeReviewed",
            )
          }}
        </p>
      </div>
      <el-button type="primary" :icon="Plus" @click="openPlan()">{{
        t("evaluationBatch.newPlan2")
      }}</el-button>
    </div>
    <el-empty
      v-if="closurePlans.length === 0"
      :description="
        t(
          'evaluationBatch.noImprovementPlansCreateOneForATeachingClassYouTeach',
        )
      "
    />
    <el-table v-else :data="closurePlans" size="small"
      ><el-table-column
        prop="termName"
        :label="t('businessLabels.term')"
        width="120"
      /><el-table-column
        prop="courseName"
        :label="t('businessLabels.course')"
        min-width="120"
      /><el-table-column
        prop="problemSummary"
        :label="t('evaluationBatch.issueSummary')"
        min-width="180"
        show-overflow-tooltip
      /><el-table-column
        prop="dueDate"
        :label="t('evaluationBatch.dueDate')"
        width="110"
      /><el-table-column :label="t('businessLabels.status')" width="100"
        ><template #default="{ row }"
          ><el-tag>{{ planStatus(row.status) }}</el-tag></template
        ></el-table-column
      ><el-table-column :label="t('businessLabels.actions')" width="90"
        ><template #default="{ row }"
          ><el-button
            v-if="
              ['Submitted', 'InProgress', 'Rework'].includes(row.status)
            "
            text
            type="primary"
            @click="completePlan(row.id)"
            >{{ t("evaluationBatch.submitForReview") }}</el-button
          ></template
        ></el-table-column
      ></el-table
    >
  </section>

  <section class="data-card closure-card">
    <div class="closure-heading">
      <div>
        <span class="section-kicker">{{ t('displayLabels.observation') }}</span>
        <h3>{{ t("evaluationBatch.peerSupervisorEvaluation") }}</h3>
        <p>
          {{
            t(
              "evaluationBatch.useObservationsAlongsideStudentEvaluationsToAvoidRelyingOnASingleScore",
            )
          }}
        </p>
      </div>
    </div>
    <el-table
      :data="closureTasks"
      size="small"
      :empty-text="
        t('evaluationBatch.noTeachingClassesAvailableForEvaluationThisTerm')
      "
      ><el-table-column
        prop="termName"
        :label="t('businessLabels.term')"
        width="110"
      /><el-table-column
        prop="courseName"
        :label="t('businessLabels.course')"
        min-width="140"
      /><el-table-column
        prop="taskNumber"
        :label="t('evaluationBatch.teachingClass')"
        width="110"
      /><el-table-column
        :label="t('businessLabels.teacher')"
        min-width="120"
        ><template #default="{ row }">{{
          row.teacherNames?.join("、")
        }}</template></el-table-column
      ><el-table-column :label="t('businessLabels.actions')" width="100"
        ><template #default="{ row }"
          ><el-button
            :disabled="row.isMyTeaching"
            text
            type="primary"
            @click="openObservation(row)"
            >{{
              row.isMyTeaching
                ? t("evaluationBatch.yourTeachingClass")
                : t("evaluationBatch.evaluate2")
            }}</el-button
          ></template
        ></el-table-column
      ></el-table
    >
  </section>
  <section v-if="canReview" class="data-card closure-card">
    <div class="closure-heading">
      <div>
        <span class="section-kicker">{{ t('displayLabels.semesterTracking') }}</span>
        <h3>{{ t("evaluationBatch.improvementTrackingByTerm") }}</h3>
        <p>
          {{
            t(
              "evaluationBatch.trackEvaluationsPlansAndReviewsByTermToIdentifyOutstandingActions",
            )
          }}
        </p>
      </div>
      <div class="metrics-strip">
        <span class="metric-chip">{{
          t("evaluationBatch.countPlans", {
            count: closureTracking?.totalPlans ?? 0,
          })
        }}</span
        ><span class="metric-chip">{{
          t("evaluationBatch.countReviewed", {
            count: closureTracking?.reviewedPlans ?? 0,
          })
        }}</span>
      </div>
    </div>
    <el-table
      :data="closureTracking?.plans ?? []"
      size="small"
      :empty-text="t('evaluationBatch.noImprovementPlans')"
      ><el-table-column
        prop="termName"
        :label="t('businessLabels.term')"
        width="120"
      /><el-table-column
        prop="teacherName"
        :label="t('businessLabels.teacher')"
        width="100"
      /><el-table-column
        prop="courseName"
        :label="t('businessLabels.course')"
        min-width="120"
      /><el-table-column
        prop="problemSummary"
        :label="t('evaluationBatch.improvementIssue')"
        min-width="170"
        show-overflow-tooltip
      /><el-table-column :label="t('businessLabels.status')" width="100"
        ><template #default="{ row }"
          ><el-tag>{{ planStatus(row.status) }}</el-tag></template
        ></el-table-column
      ><el-table-column
        prop="latestReviewComment"
        :label="t('evaluationBatch.latestReviewComment')"
        min-width="160"
        show-overflow-tooltip
      /><el-table-column :label="t('businessLabels.actions')" width="90"
        ><template #default="{ row }"
          ><el-button
            v-if="row.status === 'Completed'"
            text
            type="primary"
            @click="openReview(row)"
            >{{ t("evaluationBatch.review") }}</el-button
          ></template
        ></el-table-column
      ></el-table
    >
  </section>

  <el-dialog
    v-model="observationDialog"
    :title="t('evaluationBatch.submitPeerSupervisorEvaluation')"
    width="620px"
    ><el-form label-position="top"
      ><el-form-item :label="t('evaluationBatch.evaluationType')"
        ><el-radio-group v-model="observationForm.source"
          ><el-radio :value="1" :disabled="!teacherRole">{{
            t("evaluationBatch.peerEvaluation")
          }}</el-radio
          ><el-radio :value="2" :disabled="!canReview">{{
            t("evaluationBatch.supervisorEvaluation")
          }}</el-radio></el-radio-group
        ></el-form-item
      ><el-form-item :label="t('evaluationBatch.overallScore')"
        ><el-slider
          v-model="observationForm.score"
          :max="100"
          show-input /></el-form-item
      ><el-form-item :label="t('evaluationBatch.teachingStrengths')"
        ><el-input
          v-model="observationForm.strengths"
          type="textarea"
          :rows="2" /></el-form-item
      ><el-form-item :label="t('evaluationBatch.areasForImprovement')"
        ><el-input
          v-model="observationForm.issues"
          type="textarea"
          :rows="2" /></el-form-item
      ><el-form-item :label="t('evaluationBatch.recommendations')" required
        ><el-input
          v-model="observationForm.recommendation"
          type="textarea"
          :rows="3" /></el-form-item></el-form
    ><template #footer
      ><el-button @click="observationDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="submitObservation">{{
        t("evaluationBatch.submitEvaluation2")
      }}</el-button></template
    ></el-dialog
  >
  <el-dialog
    v-model="planDialog"
    :title="t('evaluationBatch.newTeachingImprovementPlan')"
    width="620px"
    ><el-form label-position="top"
      ><el-form-item :label="t('evaluationBatch.teachingClass')" required
        ><el-select
          v-model="planForm.teachingTaskId"
          filterable
          style="width: 100%"
          ><el-option
            v-for="task in closureTasks.filter((x: any) => x.isMyTeaching)"
            :key="task.id"
            :value="task.id"
            :label="`${task.courseName} · ${task.taskNumber}`" /></el-select></el-form-item
      ><el-form-item :label="t('evaluationBatch.issueSummary')" required
        ><el-input
          v-model="planForm.problemSummary"
          type="textarea"
          :rows="2" /></el-form-item
      ><el-form-item :label="t('evaluationBatch.actionsAndEvidence')" required
        ><el-input
          v-model="planForm.actions"
          type="textarea"
          :rows="4"
          :placeholder="
            t(
              'evaluationBatch.describeActionsCompletionCriteriaAndEvidenceForReview',
            )
          " /></el-form-item
      ><el-form-item :label="t('evaluationBatch.dueDate')"
        ><el-date-picker
          v-model="planForm.dueDate"
          type="date"
          value-format="YYYY-MM-DD" /></el-form-item></el-form
    ><template #footer
      ><el-button @click="planDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="submitPlan">{{
        t("evaluationBatch.submitPlan")
      }}</el-button></template
    ></el-dialog
  >
  <el-dialog
    v-model="reviewDialog"
    :title="t('evaluationBatch.reviewImprovementPlan')"
    width="560px"
    ><p v-if="reviewingPlan">
      {{ reviewingPlan.courseName }} · {{ reviewingPlan.teacherName }}
    </p>
    <el-radio-group v-model="reviewForm.isApproved"
      ><el-radio :value="true">{{
        t("evaluationBatch.approveAndClose")
      }}</el-radio
      ><el-radio :value="false">{{
        t("evaluationBatch.returnForFurtherImprovement")
      }}</el-radio></el-radio-group
    ><el-input
      v-model="reviewForm.comment"
      type="textarea"
      :rows="4"
      style="margin-top: 16px"
      :placeholder="t('evaluationBatch.reviewCommentRequired')"
    /><template #footer
      ><el-button @click="reviewDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="submitReview">{{
        t("evaluationBatch.submitForReview")
      }}</el-button></template
    ></el-dialog
  >
</template>

<style scoped>
.metrics-strip {
  display: flex;
  gap: 16px;
  margin-bottom: 16px;
  flex-wrap: wrap;
}
.metric-chip {
  background: var(--el-color-primary-light-9, #ecf5ff);
  color: var(--el-color-primary, #409eff);
  padding: 4px 14px;
  border-radius: var(--radius-2xl);
  font-size: 13px;
}

.closure-card {
  margin-top: 18px;
}
.closure-heading {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  gap: 16px;
  margin-bottom: 16px;
}
.closure-heading h3 {
  margin: 2px 0 4px;
  font-size: 18px;
}
.closure-heading p {
  margin: 0;
  color:var(--muted);
  font-size: 13px;
}

@media (max-width: 600px) {
  .closure-heading { flex-direction: column; gap: 8px; }
}
</style>
