<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import type { PendingDeclaration } from "../types/assessment";
import { declarationStatus } from "../declarationStatus";

const props = defineProps<{
  pending: PendingDeclaration[];
  pendingTotal: number;
  targetApprovalId?: string;
  declarationStatusLabels: Record<string | number, string>;
}>();
const pendingKeyword = defineModel<string>("keyword", { required: true });
const pendingPage = defineModel<number>("page", { required: true });
const emit = defineEmits<{ reload: [] }>();
const { t } = useI18n();
const route = useRoute();
const router = useRouter();
const reviewing = ref(false);

async function review(id: string, approved: boolean) {
  const row = props.pending.find(item => item.id === id);
  if (!row || reviewing.value) return;
  reviewing.value = true;
  try {
    let approvedScore = row.claimedScore;
    if (approved && declarationStatus(row.status) === 3) {
      const scoreResult = await ElMessageBox.prompt(
        t("assessmentScript.scorePrompt", {
          score: row.claimedScore,
          maximum: row.dimensionMaxScore,
        }),
        t("assessmentScript.approveScore"),
        {
          inputType: "number",
          inputValue: String(row.claimedScore),
          inputValidator: (value) =>
            (Number.isFinite(Number(value)) &&
              Math.abs(Number(value)) <= Number(row.dimensionMaxScore)) ||
            t("assessmentScript.scoreValidation", {
              maximum: row.dimensionMaxScore,
            }),
        },
      );
      approvedScore = Number(scoreResult.value);
    }
    const { value } = await ElMessageBox.prompt(
      approved
        ? t(
            "assessmentScript.optionallyProvideReviewCommentsIncludingTheReasonForScoreAdjustments",
          )
        : t("assessmentScript.enterARejectionReason"),
      approved
        ? t("assessmentScript.approve")
        : t("assessmentScript.rejectEvidence"),
      {
        inputType: "textarea",
        inputValidator: (v) =>
          approved ||
          Boolean(v?.trim()) ||
          t("assessmentScript.aReasonIsRequiredForRejection"),
      },
    );
    await http.post(
      `/comprehensive-assessments/declarations/${row.id}/review`,
      {
        approved,
        approvedScore: approved ? approvedScore : null,
        comment: value,
      },
    );
    ElMessage.success(t("assessmentScript.reviewSaved"));
    emit("reload");
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  } finally {
    reviewing.value = false;
  }
}
</script>

<template>
  <section class="panel">
    <el-alert v-if="targetApprovalId && route.query.tab === 'reviews'" :closable="false" type="info" show-icon>
      {{ t('assessmentTemplate.selectedDeclaration') }}
      <el-button link type="primary" @click="router.replace({ query: { tab: 'reviews' } }).then(() => emit('reload'))">{{ t('approvalCenter.selection.showAll') }}</el-button>
    </el-alert>
    <div class="title">
      <div>
        <h2>{{ t("assessmentTemplate.evidenceAwaitingReview") }}</h2>
        <p>
          {{
            t(
              "assessmentTemplate.onlyTheReviewStageAssignedToThisAccountIsShownCollegeReviewFollowsCounselorApproval",
            )
          }}
        </p>
      </div>
      <div class="search">
        <el-input
          v-model="pendingKeyword"
          :placeholder="t('batchBusiness.nameStudentNumberClassOrItem')"
          clearable
          @keyup.enter="
            pendingPage = 1;
            emit('reload');
          "
        /><el-button
          @click="
            pendingPage = 1;
            emit('reload');
          "
          >{{ t("businessLabels.search") }}</el-button
        >
      </div>
    </div>
    <el-table :data="pending"
      ><el-table-column
        prop="studentNumber"
        :label="t('businessLabels.studentNumber')"
      /><el-table-column
        prop="name"
        :label="t('businessLabels.name')"
      /><el-table-column
        prop="className"
        :label="t('businessLabels.class')"
      /><el-table-column
        prop="title"
        :label="t('batchBusiness.declaredItem')"
        min-width="180"
      /><el-table-column :label="t('batchBusiness.categoryLevel')"
        ><template #default="{ row }"
          >{{ row.category }} · {{ row.level }}</template
        ></el-table-column
      ><el-table-column
        prop="claimedScore"
        :label="t('batchBusiness.claimedScore')"
        width="80"
      /><el-table-column :label="t('businessLabels.status')" width="140"
        ><template #default="{ row }">{{
          declarationStatusLabels[row.status]
        }}</template></el-table-column
      ><el-table-column :label="t('batchBusiness.evidence')" width="80"
        ><template #default="{ row }"
          ><el-popover trigger="click" width="340"
            ><template #reference
              ><el-button link type="primary">{{
                t("dashboard.admin.view")
              }}</el-button></template
            >
            <p class="evidence-copy">
              {{
                row.evidenceDescription ||
                t("assessmentTemplate.noWrittenExplanation")
              }}
            </p>
            <el-link
              v-if="row.evidenceUrl"
              :href="row.evidenceUrl"
              target="_blank"
              type="primary"
              >{{ t("assessmentTemplate.openEvidenceLink") }}</el-link
            ></el-popover
          ></template
        ></el-table-column
      ><el-table-column :label="t('businessLabels.actions')" width="200"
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
          ><el-button link type="success" :disabled="reviewing" @click="review(row.id, true)">{{
            t("businessLabels.approve")
          }}</el-button
          ><el-button link type="danger" :disabled="reviewing" @click="review(row.id, false)">{{
            t("businessLabels.reject")
          }}</el-button></template
        ></el-table-column
      ></el-table
    >
    <el-pagination
      v-model:current-page="pendingPage"
      :page-size="30"
      :total="pendingTotal"
      layout="prev, pager, next, total"
      @current-change="emit('reload')"
    />
  </section>
</template>

<style scoped src="../panel.css"></style>
