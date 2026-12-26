<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { computed, reactive, ref } from "vue";
import { Plus } from "@element-plus/icons-vue";
import { safe } from "../api/safe";
import { enumCode } from "../schedule";
import type { AssessmentScheme } from "../types/assessment";

const { t } = useI18n();
const props = defineProps<{ schemes: AssessmentScheme[] }>();
const emit = defineEmits<{ saved: [] }>();
const saving = ref(false);
const schemeDialog = ref(false);
const editingSchemeId = ref("");
const sourceOptions = computed(() => [
  { value: 1, label: t("assessmentScript.academicPerformance") },
  { value: 2, label: t("assessmentScript.physicalFitness") },
  { value: 3, label: t("assessmentScript.dormitoryHygiene") },
  { value: 4, label: t("assessmentScript.attendance") },
  { value: 5, label: t("assessmentScript.evidenceSubmission") },
]);

const defaultScheme = () => ({
  name: t('businessDefaults.assessment.plan'),
  version: 1,
  rankingScope: 1,
  publicityDays: 7,
  notes: "",
  dimensions: [
    {
      code: "academic",
      name: t('businessDefaults.assessment.academics'),
      sourceType: 1,
      weight: 60,
      maxScore: 100,
      sortOrder: 1,
      isRequired: true,
    },
    {
      code: "fitness",
      name: t('businessDefaults.assessment.fitness'),
      sourceType: 2,
      weight: 10,
      maxScore: 100,
      sortOrder: 2,
      isRequired: false,
    },
    {
      code: "dormitory",
      name: t('businessDefaults.assessment.dormitory'),
      sourceType: 3,
      weight: 10,
      maxScore: 100,
      sortOrder: 3,
      isRequired: false,
    },
    {
      code: "attendance",
      name: t('businessDefaults.assessment.attendance'),
      sourceType: 4,
      weight: 10,
      maxScore: 100,
      sortOrder: 4,
      isRequired: true,
    },
    {
      code: "honors",
      name: t('businessDefaults.assessment.honors'),
      sourceType: 5,
      weight: 10,
      maxScore: 100,
      sortOrder: 5,
      isRequired: false,
    },
  ],
  rules: [
    {
      dimensionCode: "honors",
      category: t('businessDefaults.assessment.competition'),
      level: t('businessDefaults.assessment.national'),
      score: 20,
      categoryCap: 40 as number | null,
      sortOrder: 1,
    },
    {
      dimensionCode: "honors",
      category: t('businessDefaults.assessment.competition'),
      level: t('businessDefaults.assessment.provincial'),
      score: 12,
      categoryCap: 40,
      sortOrder: 2,
    },
    {
      dimensionCode: "honors",
      category: t('businessDefaults.assessment.volunteering'),
      level: t('businessDefaults.assessment.institutional'),
      score: 5,
      categoryCap: 20,
      sortOrder: 3,
    },
  ],
});
const schemeForm = reactive(defaultScheme());
const weightTotal = computed(() =>
  schemeForm.dimensions.reduce(
    (sum: number, x) => sum + Number(x.weight || 0),
    0,
  ),
);

function withDraft(id: string, action: (scheme: AssessmentScheme) => void) {
  const scheme = props.schemes.find(item => item.id === id);
  if (scheme && (scheme.status === "Draft" || scheme.status === 1)) action(scheme);
}

async function createScheme() {
  if (saving.value) return;
  if (weightTotal.value !== 100)
    return ElMessage.warning(
      t("assessmentScript.dimensionWeightsMustTotal100"),
    );
  saving.value = true;
  await safe(async () => {
    editingSchemeId.value
      ? await http.put(
          `/comprehensive-assessments/schemes/${editingSchemeId.value}`,
          schemeForm,
        )
      : await http.post("/comprehensive-assessments/schemes", schemeForm);
    schemeDialog.value = false;
    ElMessage.success(
      editingSchemeId.value
        ? t("assessmentScript.assessmentSchemeUpdated")
        : t("assessmentScript.assessmentSchemeSavedAsDraft"),
    );
    emit("saved");
  });
  saving.value = false;
}
function newScheme() {
  if (saving.value) return;
  Object.assign(schemeForm, defaultScheme());
  editingSchemeId.value = "";
  schemeDialog.value = true;
}
function editScheme(row: AssessmentScheme) {
  if (saving.value) return;
  editingSchemeId.value = row.id;
  Object.assign(schemeForm, {
    name: row.name,
    version: row.version,
    rankingScope: enumCode(row.rankingScope, {
      AdministrativeClass: 1,
      Major: 2,
      College: 3,
    }),
    publicityDays: row.publicityDays,
    notes: row.notes ?? "",
    dimensions: row.dimensions.map((x, index: number) => ({
      code: x.code,
      name: x.name,
      sourceType: enumCode(x.sourceType, {
        Academic: 1,
        PhysicalFitness: 2,
        DormitoryHygiene: 3,
        Attendance: 4,
        Declaration: 5,
      }),
      weight: x.weight,
      maxScore: x.maxScore,
      sortOrder: index + 1,
      isRequired: x.isRequired,
    })),
    rules: row.rules.map((x, index: number) => ({
      dimensionCode:
        row.dimensions.find(
          (d) => d.id === x.comprehensiveAssessmentDimensionId,
        )?.code ?? "honors",
      category: x.category,
      level: x.level,
      score: x.score,
      categoryCap: x.categoryCap,
      sortOrder: index + 1,
    })),
  });
  schemeDialog.value = true;
}
function addDimension() {
  const index = schemeForm.dimensions.length + 1;
  schemeForm.dimensions.push({
    code: `custom-${index}`,
    name: t('businessDefaults.assessment.customDimension'),
    sourceType: 5,
    weight: 0,
    maxScore: 100,
    sortOrder: index,
    isRequired: false,
  });
}
function removeDimension(index: number) {
  const [removed] = schemeForm.dimensions.splice(index, 1);
  schemeForm.rules = schemeForm.rules.filter(
    (x) => x.dimensionCode !== removed.code,
  );
}
function addRule() {
  const dimension = schemeForm.dimensions.find(
    (x) => Number(x.sourceType) === 5,
  );
  if (!dimension)
    return ElMessage.warning(
      t("assessmentScript.addAnEvidenceSubmissionDimensionFirst"),
    );
  schemeForm.rules.push({
    dimensionCode: dimension.code,
    category: t('businessDefaults.assessment.newCategory'),
    level: t('businessDefaults.assessment.institutional'),
    score: 0,
    categoryCap: 20,
    sortOrder: schemeForm.rules.length + 1,
  });
}
async function publishScheme(row: AssessmentScheme) {
  await safe(async () => {
    await http.post(`/comprehensive-assessments/schemes/${row.id}/publish`);
    ElMessage.success(t("assessmentScript.schemePublishedAndVersionLocked"));
    emit("saved");
  });
}
async function deleteScheme(row: AssessmentScheme) {
  try {
    await ElMessageBox.confirm(
      t("assessmentScript.deleteScheme", {
        name: row.name,
        version: row.version,
      }),
      t("assessmentScript.deleteDraftScheme"),
      {
        type: "warning",
        confirmButtonText: t("assessmentScript.delete"),
        confirmButtonClass: "el-button--danger",
      },
    );
    await http.delete(`/comprehensive-assessments/schemes/${row.id}`);
    ElMessage.success(t("assessmentScript.draftSchemeDeleted"));
    emit("saved");
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}
</script>

<template>
  <section class="panel">
    <div class="title">
      <div>
        <h2>{{ t("batchBusiness.assessmentPlan") }}</h2>
        <p>
          {{
            t(
              "assessmentTemplate.publishedVersionsAreLockedCreateANewVersionForNewRulesHistoricalResultsCannotBeOverwritten",
            )
          }}
        </p>
      </div>
      <el-button type="primary" :icon="Plus" @click="newScheme">{{
        t("workflowBatch.newPlan")
      }}</el-button>
    </div>
    <el-table :data="schemes"
      ><el-table-column
        prop="name"
        :label="t('batchBusiness.plan')"
        min-width="200"
      /><el-table-column
        prop="version"
        :label="t('appUpdates.version')"
        width="80"
      /><el-table-column
        prop="collegeName"
        :label="t('equivalency.scope')"
      /><el-table-column
        :label="t('batchBusiness.dimensionsAndWeights')"
        min-width="300"
        ><template #default="{ row }"
          ><el-tag
            v-for="x in row.dimensions"
            :key="x.id"
            class="dimension-tag"
            >{{ x.name }} {{ x.weight }}%</el-tag
          ></template
        ></el-table-column
      ><el-table-column :label="t('businessLabels.status')" width="100"
        ><template #default="{ row }">{{
          row.status === "Published" || row.status === 2
            ? t("teachingMonitoring.published")
            : t("adjustmentBatch.draft")
        }}</template></el-table-column
      ><el-table-column :label="t('businessLabels.actions')" width="190"
        ><template #default="{ row }"
          ><template v-if="row.status === 'Draft' || row.status === 1"
            ><el-button link @click="withDraft(row.id, editScheme)">{{
              t("businessLabels.edit")
            }}</el-button
            ><el-button link type="primary" @click="withDraft(row.id, publishScheme)">{{
              t("businessLabels.publish")
            }}</el-button
            ><el-button link type="danger" @click="withDraft(row.id, deleteScheme)">{{
              t("businessLabels.delete")
            }}</el-button></template
          ></template
        ></el-table-column
      ></el-table
    >
  </section>

  <el-dialog
    v-model="schemeDialog"
    :title="
      editingSchemeId
        ? t('assessmentTemplate.editAssessmentScheme')
        : t('assessmentTemplate.newAssessmentScheme')
    "
    width="980px"
    ><el-form label-width="100px"
      ><div class="form-grid">
        <el-form-item :label="t('batchBusiness.planName2')"
          ><el-input v-model="schemeForm.name" /></el-form-item
        ><el-form-item :label="t('appUpdates.version')"
          ><el-input-number
            v-model="schemeForm.version"
            :min="1" /></el-form-item
        ><el-form-item :label="t('batchBusiness.publicNoticeDays')"
          ><el-input-number
            v-model="schemeForm.publicityDays"
            :min="1"
            :max="30" /></el-form-item
        ><el-form-item :label="t('batchBusiness.totalWeight')"
          ><el-tag :type="weightTotal === 100 ? 'success' : 'danger'"
            >{{ weightTotal }}%</el-tag
          ></el-form-item
        >
      </div>
      <div class="subhead">
        <h3>{{ t("assessmentTemplate.assessmentDimensions") }}</h3>
        <el-button link type="primary" @click="addDimension">{{
          t("evaluationBatch.addDimension")
        }}</el-button>
      </div>
      <el-table :data="schemeForm.dimensions"
        ><el-table-column :label="t('baseData.code')" width="130"
          ><template #default="{ row }"
            ><el-input v-model="row.code" /></template></el-table-column
        ><el-table-column :label="t('batchBusiness.dimension')"
          ><template #default="{ row }"
            ><el-input v-model="row.name" /></template></el-table-column
        ><el-table-column :label="t('batchBusiness.source')"
          ><template #default="{ row }"
            ><el-select v-model="row.sourceType"
              ><el-option
                v-for="x in sourceOptions"
                :key="x.value"
                :label="x.label"
                :value="x.value" /></el-select></template></el-table-column
        ><el-table-column :label="t('batchBusiness.weight')" width="130"
          ><template #default="{ row }"
            ><el-input-number
              v-model="row.weight"
              :min="0"
              :max="100" /></template></el-table-column
        ><el-table-column :label="t('businessLabels.maxScore')" width="130"
          ><template #default="{ row }"
            ><el-input-number
              v-model="row.maxScore"
              :min="1" /></template></el-table-column
        ><el-table-column :label="t('batchBusiness.required')" width="70"
          ><template #default="{ row }"
            ><el-switch
              v-model="row.isRequired" /></template></el-table-column
        ><el-table-column width="60"
          ><template #default="{ $index }"
            ><el-button link type="danger" @click="removeDimension($index)">{{
              t("assessmentTemplate.delete")
            }}</el-button></template
          ></el-table-column
        ></el-table
      >
      <div class="subhead">
        <h3>{{ t("assessmentTemplate.evidenceBonusRules") }}</h3>
        <el-button link type="primary" @click="addRule">{{
          t("assessmentTemplate.addRule")
        }}</el-button>
      </div>
      <el-table :data="schemeForm.rules"
        ><el-table-column :label="t('batchBusiness.associatedDimension')"
          ><template #default="{ row }"
            ><el-select v-model="row.dimensionCode"
              ><el-option
                v-for="x in schemeForm.dimensions.filter(
                  (d) => Number(d.sourceType) === 5,
                )"
                :key="x.code"
                :label="x.name"
                :value="x.code" /></el-select></template></el-table-column
        ><el-table-column :label="t('batchBusiness.category')"
          ><template #default="{ row }"
            ><el-input v-model="row.category" /></template></el-table-column
        ><el-table-column :label="t('batchBusiness.level')"
          ><template #default="{ row }"
            ><el-input v-model="row.level" /></template></el-table-column
        ><el-table-column :label="t('batchBusiness.points')"
          ><template #default="{ row }"
            ><el-input-number
              v-model="row.score" /></template></el-table-column
        ><el-table-column :label="t('batchBusiness.categoryLimit')"
          ><template #default="{ row }"
            ><el-input-number
              v-model="row.categoryCap"
              :min="0" /></template></el-table-column
        ><el-table-column width="60"
          ><template #default="{ $index }"
            ><el-button
              link
              type="danger"
              @click="schemeForm.rules.splice($index, 1)"
              >{{ t("assessmentTemplate.delete") }}</el-button
            ></template
          ></el-table-column
        ></el-table
      ></el-form
    ><template #footer
      ><el-button @click="schemeDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" :loading="saving" @click="createScheme">{{
        t("workflowBatch.saveDraft")
      }}</el-button></template
    ></el-dialog
  >
</template>

<style scoped>
.dimension-tag {
  margin: 2px;
}
</style>
<style scoped src="../panel.css"></style>
<style scoped src="../forms.css"></style>
