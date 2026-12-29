<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { reactive, ref } from "vue";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();

interface ScoreSession {
  id: string;
  courseName: string;
  examDate: string;
  enrolledCount: number;
  enrollments: { studentId: string; makeupScore?: number | null }[];
}
defineProps<{ dateOnlyText: (date: string) => string }>();
const emit = defineEmits<{ saved: [] }>();
const scoreDialogVisible = ref(false);
const scoreSession = ref<ScoreSession | null>(null);
const scoreMap = reactive<Record<string, number | null>>({});
const scoreSaving = ref(false);
function openScoreDialog(session: ScoreSession) {
  if (scoreSaving.value) return;
  scoreSession.value = session;
  Object.keys(scoreMap).forEach((k) => delete scoreMap[k]);
  if (session.enrollments) {
    for (const e of session.enrollments) {
      scoreMap[e.studentId] = e.makeupScore ?? null;
    }
  }
  scoreDialogVisible.value = true;
}
function onScoreInput(studentId: string, val: number | undefined | null) {
  scoreMap[studentId] = val ?? null;
}
async function submitScores() {
  if (scoreSaving.value || !scoreSession.value) return;
  const entries = Object.entries(scoreMap)
    .filter(([, v]) => v !== null && v !== undefined)
    .map(([studentId, score]) => ({ studentId, score: Number(score) }));
  if (entries.length === 0) {
    ElMessage.warning(t("examsScript.noGradesToSave"));
    return;
  }
  scoreSaving.value = true;
  try {
    await http.put(
      `/makeup-exams/sessions/${scoreSession.value.id}/scores`,
      entries,
    );
    ElMessage.success(t("examsScript.saved", { count: entries.length }));
    scoreDialogVisible.value = false;
    emit("saved");
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    scoreSaving.value = false;
  }
}

defineExpose({ open: openScoreDialog });
</script>

<template>
  <el-dialog
    v-model="scoreDialogVisible"
    :title="t('examsTemplate.enterMakeupScores')"
    width="680px"
  >
    <template v-if="scoreSession">
      <p style="margin-bottom: 12px">
        <b>{{ scoreSession.courseName }}</b> ·
        {{ dateOnlyText(scoreSession.examDate) }} ·
        {{
          t("examsTemplate.countCandidates", {
            count: scoreSession.enrolledCount,
          })
        }}
      </p>
      <el-alert
        type="warning"
        :title="
          t(
            'examsTemplate.deferredExamsUseTheNormalWeightingAPassedOrdinaryMakeupExamIsRecordedAs60',
          )
        "
        :closable="false"
        style="margin-bottom: 12px"
      />
      <el-table :data="scoreSession.enrollments" size="small">
        <el-table-column
          prop="studentNumber"
          :label="t('businessLabels.studentNumber')"
          width="120"
        />
        <el-table-column
          prop="name"
          :label="t('businessLabels.name')"
          width="80"
        />
        <el-table-column
          :label="t('examsTemplate.makeupExamReason')"
          width="90"
        >
          <template #default="scope">
            <span>{{
              scope.row.reason === 1
                ? t("statisticsStatuses.fail")
                : scope.row.reason === 2
                  ? t("dashboard.student.examStatus.Absent")
                  : t("examsTemplate.approvedDeferral")
            }}</span>
          </template>
        </el-table-column>
        <el-table-column :label="t('examsTemplate.makeupScore')" width="150">
          <template #default="scope">
            <el-input-number
              :model-value="scoreMap[scope.row.studentId]"
              @update:model-value="onScoreInput(scope.row.studentId, $event)"
              :min="0"
              :max="100"
              :precision="1"
              size="small"
              controls-position="right"
              placeholder="0-100"
            />
          </template>
        </el-table-column>
      </el-table>
    </template>
    <template #footer>
      <el-button @click="scoreDialogVisible = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        @click="submitScores"
        :loading="scoreSaving"
        >{{ t("workflowBatch.saveGrades") }}</el-button
      >
    </template>
  </el-dialog>
</template>
