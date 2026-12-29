<script setup lang="ts">
import { computed, reactive, ref } from "vue";
import { useI18n } from "vue-i18n";
import { Plus } from "@element-plus/icons-vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";

interface Project { id: string; name: string }
interface Scheme {
  id: string;
  experimentProjectId: string;
  projectName: string;
  contributionWeight: number;
  passScore: number;
  items: { name: string; kind: string; weight: number }[];
}

const props = defineProps<{ load: () => Promise<void>; loadDetail: () => Promise<void> }>();
const { t } = useI18n();
const saving = ref(false);
const schemeProject = ref<Project>();
const sheetId = ref("");
const editingScheme = computed(() => !!sheetId.value);
const schemeDialog = ref(false);
const schemeForm = reactive({
  contributionWeight: 1,
  passScore: 60,
  items: [] as Array<{ name: string; kind: string; weight: number }>,
});
const kindLabels = computed<Record<string, string>>(() => ({
  Operation: t("experimentGradesScript.labWork"),
  Report: t("experimentGradesScript.labReport"),
  Result: t("experimentGradesScript.labResult"),
  Defense: t("experimentGradesScript.oralDefense"),
  Attendance: t("experimentGradesScript.attendance"),
  Safety: t("experimentGradesScript.safetyCompliance"),
  Other: t("experimentGradesScript.other"),
}));
const schemeWeightTotal = computed(() =>
  schemeForm.items.reduce((sum, item) => sum + Number(item.weight || 0), 0),
);

function resetScheme() {
  schemeForm.contributionWeight = 1;
  schemeForm.passScore = 60;
  schemeForm.items = [
    { name: t('businessDefaults.experimentGrades.operation'), kind: "Operation", weight: 35 },
    { name: t('businessDefaults.experimentGrades.results'), kind: "Result", weight: 20 },
    { name: t('businessDefaults.experimentGrades.report'), kind: "Report", weight: 35 },
    { name: t('businessDefaults.experimentGrades.attendance'), kind: "Attendance", weight: 10 },
  ];
}

function addSchemeItem() {
  schemeForm.items.push({ name: "", kind: "Other", weight: 0 });
}

function openCreate(project: Project) {
  if (saving.value) return;
  sheetId.value = "";
  schemeProject.value = project;
  resetScheme();
  schemeDialog.value = true;
}

function openSettings(detail: Scheme) {
  if (saving.value) return;
  sheetId.value = detail.id;
  schemeProject.value = { id: detail.experimentProjectId, name: detail.projectName };
  schemeForm.contributionWeight = Number(detail.contributionWeight);
  schemeForm.passScore = Number(detail.passScore);
  schemeForm.items = detail.items.map((item) => ({
    name: item.name,
    kind: item.kind,
    weight: Number(item.weight),
  }));
  schemeDialog.value = true;
}

async function saveScheme() {
  if (saving.value || !schemeProject.value) return;
  if (
    !schemeForm.items.length ||
    schemeForm.items.some(
      (item) => !item.name.trim() || Number(item.weight) <= 0,
    ) ||
    schemeWeightTotal.value !== 100
  ) {
    ElMessage.warning(
      t(
        "experimentGradesScript.completeAllGradingItemsAndEnsureTheirWeightsTotal100",
      ),
    );
    return;
  }
  saving.value = true;
  try {
    const payload = {
      contributionWeight: schemeForm.contributionWeight,
      passScore: schemeForm.passScore,
      items: schemeForm.items.map((item) => ({
        name: item.name.trim(),
        kind: item.kind,
        weight: item.weight,
      })),
    };
    if (editingScheme.value) {
      await http.put(
        `/experiment-grades/sheets/${sheetId.value}/settings`,
        payload,
      );
      ElMessage.success(
        t(
          "experimentGradesScript.labGradingSchemeUpdatedPreviousItemScoresCleared",
        ),
      );
      await props.loadDetail();
    } else {
      await http.post("/experiment-grades/sheets", {
        experimentProjectId: schemeProject.value.id,
        ...payload,
      });
      ElMessage.success(t("experimentGradesScript.labGradeSheetCreated"));
      await props.load();
    }
    schemeDialog.value = false;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ openCreate, openSettings });
</script>

<template>
  <el-dialog
    v-model="schemeDialog"
    :title="
      t('experimentGradeTemplate.actionName', {
        action: editingScheme
          ? t('experimentGradeTemplate.editRubric')
          : t('experimentGradeTemplate.createLabGradeSheet'),
        name: schemeProject?.name ?? '',
      })
    "
    width="720px"
    top="5vh"
  >
    <div class="scheme-form">
      <el-alert
        v-if="editingScheme"
        :title="
          t(
            'workflowBatch.changingTheRubricClearsExistingComponentScoresParticipationStatusAndInstructorCommentsAreRetained',
          )
        "
        type="warning"
        show-icon
        :closable="false"
      />
      <div class="scheme-basics">
        <label>
          <span>{{ t("workflowBatch.projectContributionWeight") }}</span>
          <el-input-number
            v-model="schemeForm.contributionWeight"
            :min="0.1"
            :max="100"
            :step="0.5"
          />
          <small>{{
            t(
              "workflowBatch.relativeWeightUsedWhenCombiningLabProjectsIntoACourseScore",
            )
          }}</small>
        </label>
        <label>
          <span>{{ t("workflowBatch.labPassingThreshold") }}</span>
          <el-input-number
            v-model="schemeForm.passScore"
            :min="0"
            :max="100"
            :step="0.5"
          />
          <small>{{
            t(
              "workflowBatch.determinesWhetherThisLabIsPassedItDoesNotDirectlyCalculateCourseGPA",
            )
          }}</small>
        </label>
      </div>
      <div class="rubric-editor">
        <header>
          <div>
            <span>{{ t('displayLabels.rubric') }}</span><b>{{ t("workflowBatch.labScoringItems") }}</b>
          </div>
          <strong :class="{ invalid: schemeWeightTotal !== 100 }"
            >{{ t("businessLabels.total") }} {{ schemeWeightTotal }}%</strong
          >
        </header>
        <div
          v-for="(item, index) in schemeForm.items"
          :key="index"
          class="rubric-row"
        >
          <el-input
            v-model="item.name"
            maxlength="60"
            :placeholder="t('workflowBatch.scoringItemName')"
          />
          <el-select v-model="item.kind">
            <el-option
              v-for="(label, value) in kindLabels"
              :key="value"
              :label="label"
              :value="value"
            />
          </el-select>
          <el-input-number
            v-model="item.weight"
            :min="0"
            :max="100"
            :controls="false"
          />
          <span>%</span>
          <el-button
            text
            type="danger"
            :disabled="schemeForm.items.length === 1"
            @click="schemeForm.items.splice(index, 1)"
          >
            {{ t("baseData.delete") }}
          </el-button>
        </div>
        <el-button text type="primary" :icon="Plus" @click="addSchemeItem">{{
          t("workflowBatch.addScoringItem")
        }}</el-button>
      </div>
    </div>
    <template #footer>
      <el-button @click="schemeDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" :loading="saving" @click="saveScheme">{{
        editingScheme
          ? t("experimentGradeTemplate.saveAndResetComponents")
          : t("experimentGradeTemplate.createGradeSheet")
      }}</el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.scheme-form {
  display: grid;
  gap: 18px;
}
.scheme-basics {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 14px;
}
.scheme-basics label {
  padding: 14px;
  display: grid;
  gap: 8px;
  border: 1px solid var(--line);
  background: var(--surface-muted);
}
.scheme-basics label > span {
  color: var(--grade-ink);
  font-weight: 700;
}
.scheme-basics label small {
  color: var(--muted);
  line-height: 1.5;
}
.rubric-editor {
  border: 1px solid var(--line);
}
.rubric-editor header {
  padding: 12px 14px;
  display: flex;
  justify-content: space-between;
  border-bottom: 1px solid var(--line);
  background: #f3f7f7;
}
.rubric-editor header div {
  display: flex;
  align-items: baseline;
  gap: 10px;
}
.rubric-editor header span {
  color: var(--grade-teal);
  font:
    700 10px/1 Consolas,
    monospace;
}
.rubric-editor header b {
  color: var(--grade-ink);
}
.rubric-editor header strong {
  color: var(--grade-teal);
}
.rubric-editor header strong.invalid {
  color: #b5543d;
}
.rubric-row {
  padding: 9px 12px;
  display: grid;
  grid-template-columns: 1.3fr 150px 100px 20px auto;
  align-items: center;
  gap: 8px;
  border-bottom: 1px solid #edf1f2;
}
.rubric-editor > .el-button {
  margin: 6px 10px;
}
@media (max-width: 700px) {
  .scheme-basics {
    grid-template-columns: 1fr;
  }
  .rubric-row {
    grid-template-columns: 1fr 120px 80px 20px;
  }
  .rubric-row .el-button {
    grid-column: 1 / -1;
    justify-self: end;
  }
}
</style>
