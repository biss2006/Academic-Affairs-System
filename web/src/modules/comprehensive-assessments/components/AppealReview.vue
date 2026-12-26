<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import type { AssessmentAppeal } from "../types/assessment";

const props = defineProps<{
  appeals: AssessmentAppeal[];
  appealTotal: number;
  targetApprovalId?: string;
  load: () => Promise<void>;
}>();
const appealKeyword = defineModel<string>("keyword", { required: true });
const appealPage = defineModel<number>("page", { required: true });
const { t } = useI18n();
const route = useRoute();
const router = useRouter();
const reviewing = ref(false);

async function reviewAppeal(id: string, approved: boolean) {
  if (reviewing.value) return;
  reviewing.value = true;
  try {
    const { value } = await ElMessageBox.prompt(
      approved
        ? t(
            "assessmentScript.afterAcceptingTheAppealCorrectTheSourceDataRecalculateAndRepeatPublicReviewEnterTheDecisionRationale",
          )
        : t("assessmentScript.enterTheReasonForRejection"),
      approved
        ? t("assessmentScript.acceptAppeal")
        : t("assessmentScript.rejectAppeal"),
      {
        inputType: "textarea",
        inputValidator: (v) =>
          Boolean(v?.trim()) || t("assessmentScript.enterADecisionComment"),
      },
    );
    await http.post(`/comprehensive-assessments/appeals/${id}/review`, {
      approved,
      comment: value,
    });
    ElMessage.success(
      approved
        ? t("assessmentScript.appealAcceptedCorrectTheDataAndRecalculate")
        : t("assessmentScript.appealRejected"),
    );
    await props.load();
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
    <el-alert v-if="targetApprovalId && route.query.tab === 'appeals'" :closable="false" type="info" show-icon>
      {{ t('assessmentTemplate.selectedAppeal') }}
      <el-button link type="primary" @click="router.replace({ query: { tab: 'appeals' } }).then(() => load())">{{ t('approvalCenter.selection.showAll') }}</el-button>
    </el-alert>
    <div class="title">
      <div>
        <h2>{{ t("batchBusiness.publicNoticeAppeals") }}</h2>
        <p>
          {{
            t(
              "assessmentTemplate.pendingAppealsBlockPublicationUpheldAppealsRequireDataCorrectionRecalculationAndAnotherNotice",
            )
          }}
        </p>
      </div>
      <div class="search">
        <el-input
          v-model="appealKeyword"
          :placeholder="t('batchBusiness.nameStudentNumberClassOrReason')"
          clearable
          @keyup.enter="
            appealPage = 1;
            load();
          "
        /><el-button
          @click="
            appealPage = 1;
            load();
          "
          >{{ t("businessLabels.search") }}</el-button
        >
      </div>
    </div>
    <el-table :data="appeals"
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
        prop="dimensionName"
        :label="t('batchBusiness.affectedDimension')"
      /><el-table-column
        prop="reason"
        :label="t('batchBusiness.appealReason')"
        min-width="260"
      /><el-table-column :label="t('businessLabels.status')"
        ><template #default="{ row }">{{
          row.status === "Submitted" || row.status === 1
            ? t("assessmentTemplate.pending")
            : row.status === "Approved" || row.status === 2
              ? t("assessmentTemplate.uphold")
              : t("businessLabels.rejected")
        }}</template></el-table-column
      ><el-table-column
        prop="reviewComment"
        :label="t('gradeAppeal.response')"
        min-width="180"
      /><el-table-column :label="t('businessLabels.actions')" width="220"
        ><template #default="{ row }"
          ><el-button
            link
            type="primary"
            @click="
              $router.push({
                path: '/approvals',
                query: {
                  progressType: 'AssessmentAppeal',
                  progressId: row.id,
                },
              })
            "
            >{{ t("approvalProgress.title") }}</el-button
          ><template v-if="row.status === 'Submitted' || row.status === 1"
            ><el-button
              link
              type="success"
              :disabled="reviewing" @click="reviewAppeal(row.id, true)"
              >{{ t("assessmentTemplate.uphold") }}</el-button
            ><el-button
              link
              type="danger"
              :disabled="reviewing" @click="reviewAppeal(row.id, false)"
              >{{ t("businessLabels.reject") }}</el-button
            ></template
          ></template
        ></el-table-column
      ></el-table
    >
    <el-pagination
      v-model:current-page="appealPage"
      :page-size="30"
      :total="appealTotal"
      layout="prev, pager, next, total"
      @current-change="load"
    />
  </section>
</template>

<style scoped src="../panel.css"></style>
