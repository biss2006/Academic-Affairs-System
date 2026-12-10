<script setup lang="ts">
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, reactive, ref } from "vue";
import { Delete, Edit, Lock, Plus, Unlock } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../api/http";
import { useAuthStore } from "../stores/auth";
import {
  academicTermLabel,
  academicTermOptionClass,
  academicTermRowClass,
  defaultAcademicTermId,
} from "../utils/academicTerms";

const auth = useAuthStore();
const roles = computed(() => auth.user?.roles ?? []);
const isStudent = computed(() => roles.value.includes("Student"));
const isTeacher = computed(
  () =>
    roles.value.includes("Teacher") &&
    !roles.value.some((r: string) =>
      ["SuperAdmin", "AcademicAdmin", "CollegeAdmin"].includes(r),
    ),
);
const isAdmin = computed(() =>
  roles.value.some((r: string) => ["SuperAdmin", "AcademicAdmin"].includes(r)),
);
const isStaff = computed(() =>
  roles.value.some((r: string) =>
    ["SuperAdmin", "AcademicAdmin", "CollegeAdmin", "Leader"].includes(r),
  ),
);

// ── Admin: Setups ──
const setups = ref<any[]>([]);
const terms = ref<any[]>([]);
const setupLoading = ref(false);
const setupDialog = ref(false);
const editingSetup = ref<any>(null);
const setupForm = reactive({
  academicTermId: undefined as string | undefined,
  name: "",
  startsAt: "",
  endsAt: "",
  dimensions: [] as { name: string; maxScore: number }[],
});

const dimSum = computed(() =>
  setupForm.dimensions.reduce((s, d) => s + d.maxScore, 0),
);

function addDim() {
  setupForm.dimensions.push({ name: "", maxScore: 10 });
}
function removeDim(i: number) {
  setupForm.dimensions.splice(i, 1);
}

function resetSetupForm() {
  setupForm.academicTermId = defaultAcademicTermId(terms.value);
  setupForm.name = "";
  setupForm.startsAt = "";
  setupForm.endsAt = "";
  setupForm.dimensions = [
    { name: t('businessDefaults.evaluation.attitude'), maxScore: 20 },
    { name: t('businessDefaults.evaluation.content'), maxScore: 30 },
    { name: t('businessDefaults.evaluation.methods'), maxScore: 30 },
    { name: t('businessDefaults.evaluation.outcomes'), maxScore: 20 },
  ];
}

function setupRowClass({ row }: { row: any }) {
  return academicTermRowClass({
    isCurrent: row.termIsCurrent,
    isArchived: row.termIsArchived,
  });
}

async function loadSetups() {
  setupLoading.value = true;
  try {
    setups.value = (await http.get("/evaluations/setups")).data;
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    setupLoading.value = false;
  }
}

function openCreate() {
  editingSetup.value = null;
  resetSetupForm();
  setupDialog.value = true;
}
function openEdit(setup: any) {
  editingSetup.value = setup;
  setupForm.academicTermId = setup.academicTermId;
  setupForm.name = setup.name;
  setupForm.startsAt = setup.startsAt?.split("T")[0] ?? "";
  setupForm.endsAt = setup.endsAt?.split("T")[0] ?? "";
  setupForm.dimensions = (setup.dimensions ?? []).map((d: any) => ({
    name: d.name,
    maxScore: d.maxScore,
  }));
  setupDialog.value = true;
}

async function saveSetup() {
  if (!setupForm.name.trim()) {
    ElMessage.warning(t("evaluationBatch.enterAPlanName"));
    return;
  }
  if (!setupForm.academicTermId) {
    ElMessage.warning(t("businessLabels.selectTerm"));
    return;
  }
  if (dimSum.value !== 100) {
    ElMessage.warning(t("evaluationBatch.dimensionMaximumScoresMustTotal100"));
    return;
  }
  try {
    const payload = {
      academicTermId: setupForm.academicTermId,
      name: setupForm.name,
      startsAt: setupForm.startsAt || null,
      endsAt: setupForm.endsAt || null,
      dimensions: setupForm.dimensions,
    };
    if (editingSetup.value) {
      await http.put(`/evaluations/setups/${editingSetup.value.id}`, payload);
      ElMessage.success(t("evaluationBatch.planUpdated"));
    } else {
      await http.post("/evaluations/setups", payload);
      ElMessage.success(t("evaluationBatch.planCreated"));
    }
    setupDialog.value = false;
    await loadSetups();
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}

async function openSetup(id: string) {
  try {
    await http.post(`/evaluations/setups/${id}/open`);
    ElMessage.success(t("evaluationBatch.evaluationOpened"));
    await loadSetups();
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}
async function closeSetup(id: string) {
  try {
    await http.post(`/evaluations/setups/${id}/close`);
    ElMessage.success(t("evaluationBatch.evaluationClosed"));
    await loadSetups();
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}
async function deleteSetup(id: string) {
  try {
    await ElMessageBox.confirm(
      t("evaluationBatch.thisCannotBeUndoneDeleteThePlan"),
      t("evaluationBatch.deleteEvaluationPlan"),
      { type: "warning", confirmButtonText: t("businessLabels.delete") },
    );
    await http.delete(`/evaluations/setups/${id}`);
    ElMessage.success(t("baseData.deleted"));
    await loadSetups();
  } catch (e: any) {
    if (e !== "cancel" && e !== "close") ElMessage.error(apiErrorMessage(e));
  }
}

// ── Admin: Results ──
const resultSetupId = ref<string>();
const results = ref<any>(null);
const resultLoading = ref(false);

async function loadResults() {
  if (!resultSetupId.value) return;
  resultLoading.value = true;
  try {
    results.value = (
      await http.get(`/evaluations/setups/${resultSetupId.value}/results`)
    ).data;
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    resultLoading.value = false;
  }
}

// ── Student: Evaluation ──
const studentTasks = ref<any[]>([]);
const studentLoading = ref(false);
const evalDialog = ref(false);
const evalFormData = ref<any>(null);
const evalScores = ref<Record<string, number>>({});
const evalSubmitting = ref(false);

async function loadStudentTasks() {
  studentLoading.value = true;
  try {
    studentTasks.value =
      (await http.get("/evaluations/my-tasks")).data.tasks ?? [];
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    studentLoading.value = false;
  }
}

async function openEval(task: any) {
  try {
    const { data } = await http.get(
      `/evaluations/tasks/${task.teachingTaskId}/form`,
    );
    evalFormData.value = data;
    evalScores.value = {};
    for (const d of data.dimensions)
      evalScores.value[d.id] = Math.floor(d.maxScore * 0.8);
    evalDialog.value = true;
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}

const evalTotal = computed(() => {
  if (!evalFormData.value) return 0;
  return evalFormData.value.dimensions.reduce(
    (s: number, d: any) => s + (evalScores.value[d.id] ?? 0),
    0,
  );
});

async function submitEval() {
  evalSubmitting.value = true;
  try {
    await http.post(`/evaluations/tasks/${evalFormData.value.task.id}/submit`, {
      setupId: evalFormData.value.setupId,
      scores: evalFormData.value.dimensions.map((d: any) => ({
        dimensionId: d.id,
        score: evalScores.value[d.id] ?? 0,
      })),
    });
    ElMessage.success(
      t("evaluationBatch.evaluationSubmittedThankYouForYourFeedback"),
    );
    evalDialog.value = false;
    await loadStudentTasks();
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    evalSubmitting.value = false;
  }
}

// ── Teacher: Results ──
const teacherResults = ref<any[]>([]);
const teacherLoading = ref(false);

async function loadTeacherResults() {
  teacherLoading.value = true;
  try {
    teacherResults.value =
      (await http.get("/evaluations/my-results")).data.tasks ?? [];
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    teacherLoading.value = false;
  }
}

// ── Teaching quality closed loop ──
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
const canReview = computed(() =>
  roles.value.some((r: string) =>
    ["SuperAdmin", "AcademicAdmin", "CollegeAdmin", "Leader"].includes(r),
  ),
);

async function loadClosure() {
  try {
    const calls: Promise<any>[] = [];
    if (isStaff.value || isTeacher.value)
      calls.push(http.get("/evaluations/closure/tasks"));
    if (roles.value.includes("Teacher"))
      calls.push(http.get("/evaluations/closure/my-plans"));
    if (canReview.value) calls.push(http.get("/evaluations/closure/tracking"));
    const responses = await Promise.all(calls);
    let i = 0;
    if (isStaff.value || isTeacher.value)
      closureTasks.value = responses[i++].data;
    if (roles.value.includes("Teacher"))
      closurePlans.value = responses[i++].data;
    if (canReview.value) closureTracking.value = responses[i].data;
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}
function openObservation(task: any) {
  Object.assign(observationForm, {
    teachingTaskId: task.id,
    source: roles.value.includes("Teacher") ? 1 : 2,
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

// ── Init ──
onMounted(async () => {
  if (isAdmin.value || isStaff.value) {
    const [tRes] = await Promise.all([http.get("/base-data/terms")]);
    terms.value = tRes.data;
    await loadSetups();
  }
  if (isStudent.value) await loadStudentTasks();
  if (isTeacher.value) await loadTeacherResults();
  if (!isStudent.value) await loadClosure();
});
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.evaluation') }}</span>
        <h2>
          {{
            isStudent
              ? t("evaluationBatch.studentEvaluation")
              : isTeacher
                ? t("evaluationBatch.evaluationResults")
                : t("evaluationBatch.teachingEvaluation")
          }}
        </h2>
        <p v-if="isStudent">
          {{
            t(
              "evaluationBatch.evaluateEachCourseTakenThisTermObjectivelyEachIsScoredOutOf100",
            )
          }}
        </p>
        <p v-else-if="isTeacher">
          {{
            t(
              "evaluationBatch.viewAverageStudentEvaluationScoresForYourCourses",
            )
          }}
        </p>
        <p v-else>
          {{ t("evaluationBatch.manageEvaluationPlansAndViewResults") }}
        </p>
      </div>
    </section>

    <!-- ═══ Admin / Staff: Manage Setups ═══ -->
    <template v-if="isAdmin || isStaff">
      <el-tabs v-model="resultSetupId" @tab-change="loadResults">
        <el-tab-pane :label="t('evaluationBatch.evaluationPlans')" name="">
          <section class="data-card" v-loading="setupLoading">
            <div
              style="
                display: flex;
                justify-content: flex-end;
                margin-bottom: 12px;
              "
            >
              <el-button
                v-if="isAdmin"
                type="primary"
                :icon="Plus"
                @click="openCreate"
                >{{ t("evaluationBatch.newPlan") }}</el-button
              >
            </div>
            <el-table
              :data="setups"
              :row-class-name="setupRowClass"
              size="small"
              :empty-text="t('evaluationBatch.noEvaluationPlans')"
            >
              <el-table-column
                prop="name"
                :label="t('evaluationBatch.planName')"
                min-width="200"
              />
              <el-table-column
                prop="termName"
                :label="t('businessLabels.term')"
                width="140"
              />
              <el-table-column :label="t('businessLabels.status')" width="90">
                <template #default="{ row }">
                  <el-tag
                    :type="
                      row.status === 'Draft'
                        ? 'info'
                        : row.status === 'Open'
                          ? 'success'
                          : 'warning'
                    "
                    size="small"
                  >
                    {{
                      row.status === "Draft"
                        ? t("businessLabels.draft")
                        : row.status === "Open"
                          ? t("evaluationBatch.inProgress")
                          : t("evaluationBatch.closed")
                    }}
                  </el-tag>
                </template>
              </el-table-column>
              <el-table-column
                :label="t('evaluationBatch.dimensions')"
                min-width="200"
              >
                <template #default="{ row }">
                  <span v-for="d in row.dimensions" :key="d.id">
                    <el-tag size="small" style="margin: 1px"
                      >{{ d.name }} ({{ d.maxScore }})</el-tag
                    >
                  </span>
                </template>
              </el-table-column>
              <el-table-column
                prop="recordCount"
                :label="t('evaluationBatch.evaluations')"
                width="80"
              />
              <el-table-column
                :label="t('businessLabels.actions')"
                width="200"
                fixed="right"
                v-if="isAdmin"
              >
                <template #default="{ row }">
                  <el-button
                    v-if="row.status === 'Draft'"
                    size="small"
                    :icon="Edit"
                    @click="openEdit(row)"
                    text
                    >{{ t("businessLabels.edit") }}</el-button
                  >
                  <el-button
                    v-if="row.status === 'Draft'"
                    size="small"
                    type="success"
                    :icon="Unlock"
                    @click="openSetup(row.id)"
                    text
                    >{{ t("evaluationBatch.open") }}</el-button
                  >
                  <el-button
                    v-if="row.status === 'Open'"
                    size="small"
                    type="danger"
                    :icon="Lock"
                    @click="closeSetup(row.id)"
                    text
                    >{{ t("businessLabels.close") }}</el-button
                  >
                  <el-button
                    v-if="row.status !== 'Open' && row.recordCount === 0"
                    size="small"
                    type="danger"
                    :icon="Delete"
                    @click="deleteSetup(row.id)"
                    text
                    >{{ t("businessLabels.delete") }}</el-button
                  >
                </template>
              </el-table-column>
            </el-table>
          </section>
        </el-tab-pane>

        <el-tab-pane
          v-for="s in setups.filter((x: any) => x.status !== 'Draft')"
          :key="s.id"
          :label="s.name"
          :name="s.id"
        >
          <section class="data-card" v-loading="resultLoading">
            <div class="metrics-strip" v-if="results">
              <span class="metric-chip">{{
                t("evaluationBatch.countEvaluations", {
                  count: results.totalRecords,
                })
              }}</span>
              <span class="metric-chip">{{
                t("evaluationBatch.countTeachingClasses", {
                  count: results.distinctTasks,
                })
              }}</span>
              <span class="metric-chip">{{
                t("evaluationBatch.countStudents", {
                  count: results.distinctStudents,
                })
              }}</span>
            </div>
            <el-table
              :data="results?.byTask ?? []"
              size="small"
              :empty-text="t('evaluationBatch.noEvaluationData')"
            >
              <el-table-column
                prop="taskNumber"
                :label="t('evaluationBatch.teachingClassNumber')"
                width="120"
              />
              <el-table-column
                prop="courseName"
                :label="t('businessLabels.course')"
                min-width="150"
              />
              <el-table-column
                prop="teacherNames"
                :label="t('businessLabels.teacher')"
                width="100"
              />
              <el-table-column
                prop="collegeName"
                :label="t('courses.college')"
                width="120"
              />
              <el-table-column
                :label="t('evaluationBatch.averageTotalScore')"
                width="100"
                sortable="custom"
              >
                <template #default="{ row }">
                  <b
                    :style="{
                      color:
                        row.averageTotal >= 80
                          ? '#67C23A'
                          : row.averageTotal >= 60
                            ? '#E6A23C'
                            : '#F56C6C',
                    }"
                  >
                    {{ row.averageTotal }}
                  </b>
                </template>
              </el-table-column>
              <el-table-column
                v-for="dim in results?.setup?.dimensions ?? []"
                :key="dim.id"
                :label="dim.name + '(' + dim.maxScore + ')'"
                width="110"
              >
                <template #default="{ row }">
                  {{
                    row.dimensions?.find(
                      (x: any) => x.dimensionName === dim.name,
                    )?.averageScore ?? "-"
                  }}
                </template>
              </el-table-column>
              <el-table-column
                prop="studentCount"
                :label="t('evaluationBatch.studentsResponding')"
                width="80"
              />
            </el-table>
          </section>
        </el-tab-pane>
      </el-tabs>

      <!-- Setup Dialog -->
      <el-dialog
        v-model="setupDialog"
        :title="
          editingSetup
            ? t('evaluationBatch.editEvaluationPlan')
            : t('evaluationBatch.newEvaluationPlan')
        "
        width="640px"
      >
        <el-form label-position="top">
          <div class="form-grid">
            <el-form-item :label="t('businessLabels.term')">
              <el-select
                v-model="setupForm.academicTermId"
                :placeholder="t('businessLabels.selectTerm')"
                :disabled="!!editingSetup"
              >
                <el-option
                  v-for="t in terms"
                  :key="t.id"
                  :label="academicTermLabel(t)"
                  :value="t.id"
                  :class="academicTermOptionClass(t)"
                />
              </el-select>
            </el-form-item>
            <el-form-item :label="t('evaluationBatch.planName')">
              <el-input
                v-model="setupForm.name"
                :placeholder="
                  t('evaluationBatch.forExampleFall2026StudentEvaluations')
                "
                maxlength="120"
              />
            </el-form-item>
            <el-form-item :label="t('businessLabels.startTime')">
              <el-date-picker
                v-model="setupForm.startsAt"
                type="datetime"
                :placeholder="t('businessLabels.optional')"
                style="width: 100%"
              />
            </el-form-item>
            <el-form-item :label="t('businessLabels.endTime')">
              <el-date-picker
                v-model="setupForm.endsAt"
                type="datetime"
                :placeholder="t('businessLabels.optional')"
                style="width: 100%"
              />
            </el-form-item>
          </div>
          <el-divider
            >{{ t("evaluationBatch.scoringDimensions") }}
            <el-tag
              :type="dimSum === 100 ? 'success' : 'danger'"
              size="small"
              >{{
                dimSum === 100
                  ? t("evaluationBatch.balanced")
                  : t("evaluationBatch.totalCountMustBe100", { count: dimSum })
              }}</el-tag
            ></el-divider
          >
          <div
            v-for="(dim, idx) in setupForm.dimensions"
            :key="idx"
            style="
              display: flex;
              gap: 8px;
              margin-bottom: 8px;
              align-items: center;
            "
          >
            <el-input
              v-model="dim.name"
              :placeholder="t('evaluationBatch.dimensionName')"
              style="flex: 2"
              maxlength="60"
            />
            <el-input-number
              v-model="dim.maxScore"
              :min="1"
              :max="100"
              :placeholder="t('businessLabels.maxScore')"
              style="flex: 1"
            />
            <el-button
              :icon="Delete"
              circle
              size="small"
              type="danger"
              @click="removeDim(idx)"
              :disabled="setupForm.dimensions.length <= 1"
            />
          </div>
          <el-button
            :icon="Plus"
            size="small"
            @click="addDim"
            style="margin-top: 4px"
            >{{ t("evaluationBatch.addDimension") }}</el-button
          >
        </el-form>
        <template #footer>
          <el-button @click="setupDialog = false">{{
            t("businessLabels.cancel")
          }}</el-button>
          <el-button
            type="primary"
            @click="saveSetup"
            :disabled="dimSum !== 100"
            >{{ t("evaluationBatch.savePlan") }}</el-button
          >
        </template>
      </el-dialog>
    </template>

    <!-- ═══ Student: Evaluate ═══ -->
    <template v-if="isStudent">
      <section class="data-card" v-loading="studentLoading">
        <el-empty
          v-if="studentTasks.length === 0"
          :description="t('evaluationBatch.noCoursesAvailableForEvaluation')"
        />
        <div v-else class="eval-task-list">
          <article
            v-for="task in studentTasks"
            :key="task.teachingTaskId"
            class="eval-task-card"
          >
            <div class="eval-task-info">
              <b>{{ task.courseName }}</b>
              <span
                >{{ task.courseCode }} ·
                {{ task.teacherNames?.join("、") }}</span
              >
              <small>{{ task.taskNumber }}</small>
            </div>
            <div class="eval-task-action">
              <el-tag v-if="task.isEvaluated" type="success" size="small">{{
                t("evaluationBatch.evaluated")
              }}</el-tag>
              <el-button
                v-else
                type="primary"
                :icon="Edit"
                @click="openEval(task)"
                size="small"
                >{{ t("evaluationBatch.evaluate") }}</el-button
              >
            </div>
          </article>
        </div>
      </section>

      <!-- Eval Dialog -->
      <el-dialog
        v-model="evalDialog"
        :title="t('evaluationBatch.studentEvaluation')"
        width="580px"
        :close-on-click-modal="false"
      >
        <template v-if="evalFormData">
          <div class="eval-header">
            <b>{{ evalFormData.task.courseName }}</b>
            <span>{{ evalFormData.task.teacherNames?.join("、") }}</span>
            <small>{{ evalFormData.task.taskNumber }}</small>
          </div>
          <el-divider />
          <div
            v-for="dim in evalFormData.dimensions"
            :key="dim.id"
            style="margin-bottom: 20px"
          >
            <div
              style="
                display: flex;
                justify-content: space-between;
                margin-bottom: 6px;
              "
            >
              <b>{{ dim.name }}</b>
              <el-tag size="small">{{
                t("evaluationBatch.scoreMaxPoints", {
                  score: evalScores[dim.id] ?? 0,
                  max: dim.maxScore,
                })
              }}</el-tag>
            </div>
            <div style="display: flex; align-items: center; gap: 8px">
              <span style="font-size: 12px; color: #5f6b7a">0</span>
              <el-slider
                v-model="evalScores[dim.id]"
                :max="dim.maxScore"
                :step="1"
                show-stops
                style="flex: 1"
              />
              <span style="font-size: 12px; color: #5f6b7a">{{
                dim.maxScore
              }}</span>
            </div>
          </div>
          <el-divider />
          <div style="text-align: center">
            <span style="font-size: 24px; font-weight: 700; color: #409eff">{{
              evalTotal
            }}</span>
            <span style="color: #5f6b7a">{{
              t("evaluationBatch.message100Points")
            }}</span>
          </div>
        </template>
        <template #footer>
          <el-button @click="evalDialog = false">{{
            t("businessLabels.cancel")
          }}</el-button>
          <el-button
            type="primary"
            :loading="evalSubmitting"
            @click="submitEval"
            >{{ t("evaluationBatch.submitEvaluation") }}</el-button
          >
        </template>
      </el-dialog>
    </template>

    <!-- ═══ Teacher: Results ═══ -->
    <template v-if="isTeacher">
      <section class="data-card" v-loading="teacherLoading">
        <el-empty
          v-if="teacherResults.length === 0"
          :description="t('evaluationBatch.noEvaluationResults')"
        />
        <div v-else>
          <article
            v-for="item in teacherResults"
            :key="item.task.id"
            class="teacher-result-card"
          >
            <div class="result-header">
              <div>
                <b>{{ item.task.courseName }}</b>
                <span
                  >{{ item.task.courseCode }} · {{ item.task.taskNumber }}</span
                >
                <small>{{ item.setupName }}</small>
              </div>
              <div class="result-total">
                <span
                  :style="{
                    color:
                      item.averageTotal >= 80
                        ? '#67C23A'
                        : item.averageTotal >= 60
                          ? '#E6A23C'
                          : '#F56C6C',
                  }"
                >
                  {{ item.averageTotal }}
                </span>
                <small>{{
                  t("evaluationBatch.message100CountResponses", {
                    count: item.studentCount,
                  })
                }}</small>
              </div>
            </div>
            <div class="result-dims">
              <div
                v-for="dim in item.dimensions"
                :key="dim.dimensionId"
                class="result-dim-item"
              >
                <span>{{ dim.dimensionName }}</span>
                <el-progress
                  :percentage="
                    Math.round((dim.averageScore / dim.maxScore) * 100)
                  "
                  :color="
                    dim.averageScore / dim.maxScore >= 0.8
                      ? '#67C23A'
                      : '#E6A23C'
                  "
                  style="flex: 1; margin: 0 12px"
                />
                <b
                  >{{ dim.averageScore }}<small>/{{ dim.maxScore }}</small></b
                >
              </div>
            </div>
          </article>
        </div>
      </section>

      <section class="data-card closure-card">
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
    </template>

    <template v-if="!isStudent && (isStaff || isTeacher || canReview)">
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
    </template>

    <el-dialog
      v-model="observationDialog"
      :title="t('evaluationBatch.submitPeerSupervisorEvaluation')"
      width="620px"
      ><el-form label-position="top"
        ><el-form-item :label="t('evaluationBatch.evaluationType')"
          ><el-radio-group v-model="observationForm.source"
            ><el-radio :value="1" :disabled="!roles.includes('Teacher')">{{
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
  </div>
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

.eval-task-list {
  display: flex;
  flex-direction: column;
  gap: 10px;
}
.eval-task-card {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 12px 16px;
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
}
.eval-task-info {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.eval-task-info b {
  font-size: 15px;
}
.eval-task-info span {
  font-size: 13px;
  color:var(--muted);
}
.eval-task-info small {
  font-size: 12px;
  color:var(--muted);
}

.eval-header {
  text-align: center;
}
.eval-header b {
  display: block;
  font-size: 16px;
}
.eval-header span {
  color:var(--muted);
  font-size: 14px;
}
.eval-header small {
  display: block;
  color:var(--muted);
  font-size: 12px;
}

.teacher-result-card {
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
  padding: 16px;
  margin-bottom: 12px;
}
.result-header {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  margin-bottom: 12px;
}
.result-header b {
  display: block;
  font-size: 16px;
}
.result-header span {
  font-size: 13px;
  color:var(--muted);
}
.result-header small {
  display: block;
  font-size: 12px;
  color:var(--muted);
}
.result-total {
  text-align: right;
}
.result-total span {
  font-size: 28px;
  font-weight: 700;
}
.result-total small {
  display: block;
  font-size: 12px;
  color:var(--muted);
}

.result-dims {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.result-dim-item {
  display: flex;
  align-items: center;
}
.result-dim-item > span {
  width: 80px;
  font-size: 13px;
  flex-shrink: 0;
}
.result-dim-item b {
  font-size: 14px;
  min-width: 60px;
  text-align: right;
}
.result-dim-item b small {
  font-size: 11px;
  color:var(--muted);
  font-weight: 400;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, 1fr);
  gap: 12px;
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
  .eval-task-card {
    align-items: flex-start;
    flex-direction: column;
    gap: 10px;
    padding: 14px;
  }

  .eval-task-info {
    min-width: 0;
    overflow-wrap: anywhere;
  }

  .eval-task-action { width: 100%; }
  .eval-task-action .el-button { width: 100%; margin-left: 0; }
  .result-header,
  .closure-heading { flex-direction: column; gap: 8px; }
  .result-total { text-align: left; }
  .form-grid { grid-template-columns: minmax(0, 1fr); }
}
</style>
