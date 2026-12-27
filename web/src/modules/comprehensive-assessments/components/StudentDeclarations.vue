<script setup lang="ts">
import { ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox, ElTableColumn } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { declarationStatus } from "../declarationStatus";
import type { StudentDeclaration } from "../types/declarations";

const props = defineProps<{
  myDeclarations: StudentDeclaration[];
  declarationStatusLabels: Record<string | number, string>;
  load: () => Promise<void>;
}>();
const emit = defineEmits<{ edit: [row: StudentDeclaration] }>();
const DeclarationColumn = ElTableColumn<StudentDeclaration>;
const { t } = useI18n();
const busy = ref(false);

async function run(action: () => Promise<void>) {
  if (busy.value) return;
  busy.value = true;
  try {
    await action();
  } catch (error) {
    if (error !== "cancel" && error !== "close") ElMessage.error(apiErrorMessage(error));
  } finally {
    busy.value = false;
  }
}

async function submitDeclaration(row: StudentDeclaration) {
  await run(async () => {
    await http.post(`/comprehensive-assessments/declarations/${row.id}/submit`);
    ElMessage.success(t("assessmentScript.evidenceSubmittedForReview"));
    await props.load();
  });
}
async function withdrawDeclaration(row: StudentDeclaration) {
  await run(async () => {
    await ElMessageBox.confirm(
      t(
        "assessmentScript.withdrawnEvidenceWillNotBeReviewedItsRecordWillBeRetained",
      ),
      t("assessmentScript.withdrawEvidence"),
      { type: "warning" },
    );
    await http.post(
      `/comprehensive-assessments/declarations/${row.id}/withdraw`,
    );
    ElMessage.success(t("assessmentScript.evidenceWithdrawn"));
    await props.load();
  });
}

async function deleteDeclaration(row: StudentDeclaration) {
  await run(async () => {
    await ElMessageBox.confirm(
      t("assessmentScript.deleteThisDraftThisCannotBeUndone"),
      t("assessmentScript.deleteDraft"),
      { type: "warning" },
    );
    await http.delete(`/comprehensive-assessments/declarations/${row.id}`);
    ElMessage.success(t("assessmentScript.draftDeleted"));
    await props.load();
  });
}
</script>

<template>
  <section class="panel">
    <div class="title">
      <div>
        <h2>{{ t("assessmentTemplate.myEvidenceSubmissions") }}</h2>
        <p>
          {{
            t(
              "assessmentTemplate.submittedDraftsAreReviewedByTheCounselorAndCollegeRejectedEvidenceCanBeEditedAndResubmitted",
            )
          }}
        </p>
      </div>
    </div>
    <el-table :inert="busy" :data="myDeclarations"
      ><DeclarationColumn
        prop="title"
        :label="t('batchBusiness.item')"
        min-width="180"
      /><DeclarationColumn
        prop="category"
        :label="t('batchBusiness.category')"
      /><DeclarationColumn
        prop="level"
        :label="t('batchBusiness.level')"
      /><DeclarationColumn
        prop="claimedScore"
        :label="t('batchBusiness.claimedScore')"
        width="90"
      /><DeclarationColumn :label="t('businessLabels.status')" width="140"
        ><template #default="{ row }">{{
          declarationStatusLabels[row.status]
        }}</template></DeclarationColumn
      ><DeclarationColumn
        :label="t('businessLabels.reviewComment')"
        min-width="180"
        ><template #default="{ row }">{{
          row.collegeComment || row.counselorComment || "—"
        }}</template></DeclarationColumn
      ><DeclarationColumn :label="t('businessLabels.actions')" width="260"
        ><template #default="{ row }"
          ><el-button
            link
            type="primary"
            @click="
              $router.push({
                path: '/approvals',
                query: {
                  progressType: 'AssessmentDeclaration',
                  progressId: row.id,
                },
              })
            "
            >{{ t("approvalProgress.title") }}</el-button
          ><template v-if="declarationStatus(row.status) === 1"
            ><el-button link @click="emit('edit', row)">{{
              t("businessLabels.edit")
            }}</el-button
            ><el-button
              link
              type="primary"
              @click="submitDeclaration(row)"
              >{{ t("businessLabels.submit") }}</el-button
            ><el-button
              link
              type="danger"
              @click="deleteDeclaration(row)"
              >{{ t("businessLabels.delete") }}</el-button
            ></template
          ><el-button
            v-else-if="declarationStatus(row.status) === 2"
            link
            type="warning"
            @click="withdrawDeclaration(row)"
            >{{ t("teachingPreferences.withdraw") }}</el-button
          ><el-button
            v-else-if="declarationStatus(row.status) === 5"
            link
            type="primary"
            @click="emit('edit', row)"
            >{{ t("assessmentTemplate.editAndResubmit") }}</el-button
          ></template
        ></DeclarationColumn
      ></el-table
    >
  </section>
</template>

<style scoped src="../panel.css"></style>
