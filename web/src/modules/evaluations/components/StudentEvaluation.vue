<script setup lang="ts">
import { computed, onMounted, ref } from "vue";
import { useI18n } from "vue-i18n";
import { Edit } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";

interface TaskDetails {
  courseName: string;
  teacherNames: string[];
  taskNumber: string;
}

interface StudentTask extends TaskDetails {
  courseCode: string;
  teachingTaskId: string;
  isEvaluated: boolean;
}

interface EvaluationForm {
  task: TaskDetails & { id: string };
  setupId: string;
  dimensions: { id: string; name: string; maxScore: number }[];
}

const { t } = useI18n();
let formRequest = 0;
const studentTasks = ref<StudentTask[]>([]);
const studentLoading = ref(false);
const evalDialog = ref(false);
const evalFormData = ref<EvaluationForm | null>(null);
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

async function openEval(task: StudentTask) {
  const request = ++formRequest;
  try {
    const { data } = await http.get<EvaluationForm>(
      `/evaluations/tasks/${task.teachingTaskId}/form`,
    );
    if (request !== formRequest) return;
    evalFormData.value = data;
    evalScores.value = {};
    for (const d of data.dimensions)
      evalScores.value[d.id] = Math.floor(d.maxScore * 0.8);
    evalDialog.value = true;
  } catch (e) {
    if (request !== formRequest) return;
    ElMessage.error(apiErrorMessage(e));
  }
}

const evalTotal = computed(() => {
  if (!evalFormData.value) return 0;
  return evalFormData.value.dimensions.reduce(
    (s: number, d) => s + (evalScores.value[d.id] ?? 0),
    0,
  );
});

async function submitEval() {
  if (!evalFormData.value || evalSubmitting.value) return;
  evalSubmitting.value = true;
  try {
    await http.post(`/evaluations/tasks/${evalFormData.value.task.id}/submit`, {
      setupId: evalFormData.value.setupId,
      scores: evalFormData.value.dimensions.map((d) => ({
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

onMounted(loadStudentTasks);
</script>

<template>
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

<style scoped>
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
}
</style>
