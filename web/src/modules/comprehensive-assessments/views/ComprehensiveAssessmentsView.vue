<script setup lang="ts">
import AssessmentResults from "../components/AssessmentResults.vue";
import AssessmentSchemes from "../components/AssessmentSchemes.vue";
import DeclarationReview from "../components/DeclarationReview.vue";
import type { AssessmentScheme, PendingDeclaration } from "../types/assessment";
import { declarationStatus } from "../declarationStatus";
import AssessmentBatches from "../components/AssessmentBatches.vue";
import AppealDialog from "../components/AppealDialog.vue";
import AppealReview from "../components/AppealReview.vue";
import type { AssessmentAppeal } from "../types/assessment";
import { useBatchLabels, batchStatus } from "../composables/useBatchLabels";
import { scheduleType } from "../schedule";
import { safe } from "../api/safe";
import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, reactive, ref, watch } from "vue";
import { useRoute } from "vue-router";
import { ElMessage, ElMessageBox } from "element-plus";
import { Clock, Plus, Refresh, Trophy } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";

import { useAuthStore } from "../../../stores/auth";
import AttachmentPicker from "../../../components/AttachmentPicker.vue";

const auth = useAuthStore();
const route = useRoute();
const targetApprovalId = computed(() => typeof route.query.id === 'string' ? route.query.id : undefined);
const roles = computed(() => auth.user?.roles ?? []);
const isStudent = computed(
  () =>
    roles.value.includes("Student") &&
    !roles.value.some((x) =>
      [
        "SuperAdmin",
        "AcademicAdmin",
        "StudentAffairsAdmin",
        "CollegeAdmin",
        "Counselor",
      ].includes(x),
    ),
);
const canEdit = computed(() =>
  roles.value.some((x) =>
    [
      "SuperAdmin",
      "AcademicAdmin",
      "StudentAffairsAdmin",
      "CollegeAdmin",
    ].includes(x),
  ),
);
const canPublish = computed(() =>
  roles.value.some((x) =>
    ["SuperAdmin", "AcademicAdmin", "StudentAffairsAdmin"].includes(x),
  ),
);
const activeTab = ref("batches");
watch(() => route.query.tab, (tab) => {
  if (tab === "reviews" || tab === "appeals") activeTab.value = tab;
}, { immediate: true });
const loading = ref(false);
const saving = ref(false);
const schemes = ref<AssessmentScheme[]>([]);
const batches = ref<any[]>([]);
const terms = ref<any[]>([]);
const pending = ref<PendingDeclaration[]>([]);
const pendingTotal = ref(0);
const pendingPage = ref(1);
const pendingKeyword = ref("");
const appeals = ref<AssessmentAppeal[]>([]);
const appealTotal = ref(0);
const appealPage = ref(1);
const appealKeyword = ref("");
const myResults = ref<any[]>([]);
const myLiveResults = ref<any[]>([]);
const myDeclarations = ref<any[]>([]);
const resultPanel = ref<InstanceType<typeof AssessmentResults>>();
const appealEditor = ref<InstanceType<typeof AppealDialog>>();
const declarationDialog = ref(false);
const declarationAttachments = ref<File[]>([]);
const editingDeclarationId = ref("");
const { batchStatusLabels, scheduleLabels } = useBatchLabels();
const declarationStatusLabels = computed<Record<string | number, string>>(
  () => ({
    1: t("assessmentScript.draft"),
    2: t("assessmentScript.awaitingCounselorReview"),
    3: t("assessmentScript.awaitingCollegeReview"),
    4: t("assessmentScript.approved"),
    5: t("assessmentScript.rejected"),
    6: t("assessmentScript.withdrawn"),
    Draft: t("assessmentScript.draft"),
    Submitted: t("assessmentScript.awaitingCounselorReview"),
    CounselorApproved: t("assessmentScript.awaitingCollegeReview"),
    Approved: t("assessmentScript.approved"),
    Rejected: t("assessmentScript.rejected"),
    Withdrawn: t("assessmentScript.withdrawn"),
  }),
);
const declarationForm = reactive({
  batchId: "",
  ruleId: "",
  title: "",
  occurredOn: "",
  evidenceDescription: "",
  evidenceUrl: "",
});
const formatDate = (value?: string) =>
  value
    ? new Date(value).toLocaleString(getDisplayLocale(), {
        month: "2-digit",
        day: "2-digit",
        hour: "2-digit",
        minute: "2-digit",
        hour12: false,
      })
    : t("assessmentScript.notSet");
function isDeclarationOpen(batch: any) {
  const nodes = batch.scheduleNodes ?? [];
  const open = nodes.find(
    (x: any) => scheduleType(x.nodeType) === 4,
  )?.scheduledAt;
  const close = nodes.find(
    (x: any) => scheduleType(x.nodeType) === 5,
  )?.scheduledAt;
  const now = Date.now();
  return open || close
    ? (!open || now >= new Date(open).getTime()) &&
        (!close || now <= new Date(close).getTime())
    : batchStatus(batch.status) === 2;
}
const collectingBatches = computed(() =>
  batches.value.filter(isDeclarationOpen),
);
const declarationRules = computed(
  () =>
    batches.value.find((x) => x.id === declarationForm.batchId)?.rules ?? [],
);
async function load() {
  loading.value = true;
  await safe(async () => {
    const requests: Promise<any>[] = [
      http.get("/comprehensive-assessments/batches"),
    ];
    if (isStudent.value)
      requests.push(
        http.get("/comprehensive-assessments/mine"),
        http.get("/comprehensive-assessments/mine/live"),
        http.get("/comprehensive-assessments/declarations/mine"),
        http.get("/comprehensive-assessments/appeals", {
          params: { pageSize: 100 },
        }),
      );
    else {
      if (canEdit.value)
        requests.push(http.get("/comprehensive-assessments/schemes"));
      requests.push(
        http.get("/comprehensive-assessments/declarations/pending", {
          params: {
            page: pendingPage.value,
            pageSize: 30,
            keyword: pendingKeyword.value || undefined,
            id: route.query.tab === 'reviews' ? targetApprovalId.value : undefined,
          },
        }),
        http.get("/comprehensive-assessments/appeals", {
          params: {
            page: appealPage.value,
            pageSize: 30,
            keyword: appealKeyword.value || undefined,
            id: route.query.tab === 'appeals' ? targetApprovalId.value : undefined,
          },
        }),
      );
    }
    const response = await Promise.all(requests);
    batches.value = response[0].data ?? [];
    if (isStudent.value) {
      myResults.value = response[1].data ?? [];
      myLiveResults.value = response[2].data ?? [];
      myDeclarations.value = response[3].data ?? [];
      appeals.value = response[4].data?.items ?? [];
    } else {
      let index = 1;
      if (canEdit.value) schemes.value = response[index++].data ?? [];
      const pendingPageData = response[index++].data ?? {};
      const appealPageData = response[index].data ?? {};
      pending.value = pendingPageData.items ?? [];
      pendingTotal.value = pendingPageData.total ?? 0;
      appeals.value = appealPageData.items ?? [];
      appealTotal.value = appealPageData.total ?? 0;
    }
  });
  loading.value = false;
}
async function loadTerms() {
  if (!canEdit.value) return;
  await safe(async () => {
    terms.value = (await http.get("/base-data/terms")).data ?? [];
  });
}
function openDeclaration(row?: any) {
  declarationAttachments.value = [];
  editingDeclarationId.value = row?.id ?? "";
  Object.assign(
    declarationForm,
    row
      ? {
          batchId: row.comprehensiveAssessmentBatchId,
          ruleId: row.comprehensiveAssessmentRuleId,
          title: row.title,
          occurredOn: row.occurredOn,
          evidenceDescription: row.evidenceDescription ?? "",
          evidenceUrl: row.evidenceUrl ?? "",
        }
      : {
          batchId: collectingBatches.value[0]?.id ?? "",
          ruleId: "",
          title: "",
          occurredOn: "",
          evidenceDescription: "",
          evidenceUrl: "",
        },
  );
  declarationDialog.value = true;
}
async function createDeclaration() {
  if (
    !declarationForm.evidenceDescription.trim() &&
    !declarationForm.evidenceUrl.trim() &&
    !declarationAttachments.value.length && !editingDeclarationId.value
  )
    return ElMessage.warning(
      t("assessmentScript.enterADescriptionOrALinkToEvidence"),
    );
  saving.value = true;
  await safe(async () => {
    const body = new FormData();
    body.append('batchId', declarationForm.batchId); body.append('ruleId', declarationForm.ruleId); body.append('title', declarationForm.title);
    body.append('occurredOn', declarationForm.occurredOn); body.append('evidenceDescription', declarationForm.evidenceDescription); body.append('evidenceUrl', declarationForm.evidenceUrl);
    declarationAttachments.value.forEach(file => body.append('files', file));
    if (editingDeclarationId.value)
      await http.put(`/comprehensive-assessments/declarations/${editingDeclarationId.value}/with-attachments`, body, { timeout: 120000 });
    else {
      await http.post('/comprehensive-assessments/declarations-with-attachments', body, { timeout: 120000 });
    }
    declarationDialog.value = false;
    ElMessage.success(
      editingDeclarationId.value
        ? t("assessmentScript.evidenceDraftUpdated")
        : t("assessmentScript.evidenceDraftSaved"),
    );
    await load();
  });
  saving.value = false;
}
async function submitDeclaration(row: any) {
  await safe(async () => {
    await http.post(`/comprehensive-assessments/declarations/${row.id}/submit`);
    ElMessage.success(t("assessmentScript.evidenceSubmittedForReview"));
    await load();
  });
}
async function withdrawDeclaration(row: any) {
  try {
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
    await load();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}
async function deleteDeclaration(row: any) {
  try {
    await ElMessageBox.confirm(
      t("assessmentScript.deleteThisDraftThisCannotBeUndone"),
      t("assessmentScript.deleteDraft"),
      { type: "warning" },
    );
    await http.delete(`/comprehensive-assessments/declarations/${row.id}`);
    ElMessage.success(t("assessmentScript.draftDeleted"));
    await load();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}
onMounted(async () => {
  await Promise.all([load(), loadTerms()]);
});
</script>

<template>
  <main class="assessment-page" v-loading="loading">
    <header class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.studentDevelopment') }}</span>
        <h1>
          {{
            isStudent
              ? t("assessmentTemplate.myComprehensiveAssessment")
              : t("assessmentTemplate.comprehensiveAssessmentWorkspace")
          }}
        </h1>
        <p>
          {{
            isStudent
              ? t(
                  "assessmentTemplate.viewScoreSourcesSubmitAchievementEvidenceAndAppealDuringThePublicNoticePeriod",
                )
              : t(
                  "assessmentTemplate.trackTheProcessFromRulesAndEvidenceThroughReviewCalculationNoticeAndPublication",
                )
          }}
        </p>
      </div>
      <div class="hero-score">
        <Trophy /><b>{{
          isStudent
            ? (myResults[0]?.totalScore ??
              myLiveResults[0]?.estimatedTotalScore ??
              "—")
            : batches.length
        }}</b
        ><small>{{
          isStudent
            ? myResults[0]
              ? t("assessmentTemplate.latestFinalScore")
              : t("assessmentTemplate.currentEstimatedScore")
            : t("batchBusiness.assessmentBatch")
        }}</small>
      </div>
    </header>

    <template v-if="isStudent">
      <section class="toolbar">
        <el-button
          type="primary"
          :icon="Plus"
          :disabled="!collectingBatches.length"
          @click="openDeclaration()"
          >{{ t("assessmentTemplate.submitBonusPointEvidence") }}</el-button
        ><el-button :icon="Refresh" @click="load">{{
          t("businessLabels.refresh")
        }}</el-button>
      </section>
      <section v-if="myLiveResults.length" class="result-grid live-grid">
        <article
          v-for="result in myLiveResults"
          :key="result.id"
          class="result-card live-card"
        >
          <div class="result-head">
            <div>
              <div class="eyebrow">
                <span class="pulse-dot"></span
                >{{ t("assessmentTemplate.liveEstimateNotFinal") }}
              </div>
              <h2>{{ result.batchName }}</h2>
              <small>{{
                t("assessmentTemplate.dataUpdatedDate", {
                  date: formatDate(result.calculatedAt),
                })
              }}</small>
            </div>
            <strong>{{ result.estimatedTotalScore }}</strong>
          </div>
          <div
            class="next-node"
            v-if="
              result.scheduleNodes?.find(
                (x: any) => new Date(x.scheduledAt) > new Date(),
              )
            "
          >
            <Clock />{{
              t("assessmentTemplate.nextMilestoneNameDate", {
                name: scheduleLabels[
                  scheduleType(
                    result.scheduleNodes.find(
                      (x: any) => new Date(x.scheduledAt) > new Date(),
                    ).nodeType,
                  )
                ],
                date: formatDate(
                  result.scheduleNodes.find(
                    (x: any) => new Date(x.scheduledAt) > new Date(),
                  ).scheduledAt,
                ),
              })
            }}
          </div>
          <div
            v-for="detail in result.details"
            :key="detail.id"
            class="dimension-row"
          >
            <div>
              <b
                >{{ detail.name }}
                <el-tag
                  size="small"
                  :type="detail.isLocked ? 'success' : 'info'"
                  >{{
                    detail.isLocked
                      ? t("assessmentTemplate.lockedVVersion", {
                          version: detail.lockVersion,
                        })
                      : t("assessmentTemplate.live")
                  }}</el-tag
                ></b
              ><small>{{ detail.explanation }}</small>
            </div>
            <span>{{ detail.rawScore ?? "—" }} × {{ detail.weight }}%</span
            ><strong>{{ detail.weightedScore }}</strong>
          </div>
          <el-alert
            type="info"
            :closable="false"
            :title="
              t(
                'assessmentTemplate.estimatesUpdateWithAcademicFitnessDormitoryAndReviewDataLockedDimensionsNoLongerChange',
              )
            "
          />
        </article>
      </section>
      <section v-if="myResults.length" class="result-grid">
        <article
          v-for="result in myResults"
          :key="result.id"
          class="result-card"
        >
          <div class="result-head">
            <div>
              <small
                >{{ result.academicYear }} ·
                {{ batchStatusLabels[result.status] }}</small
              >
              <h2>{{ result.batchName }}</h2>
            </div>
            <strong>{{ result.totalScore }}</strong>
          </div>
          <div class="rank-row">
            <span>{{
              t("assessmentTemplate.classRankRank", {
                rank: result.classRank ?? "—",
              })
            }}</span
            ><span>{{
              t("assessmentTemplate.majorRankRank", {
                rank: result.majorRank ?? "—",
              })
            }}</span
            ><span>{{
              t("assessmentTemplate.collegeRankRank", {
                rank: result.collegeRank ?? "—",
              })
            }}</span>
          </div>
          <div
            v-for="detail in result.details"
            :key="detail.id"
            class="dimension-row"
          >
            <div>
              <b>{{ detail.name }}</b
              ><small>{{ detail.explanation }}</small>
            </div>
            <span>{{ detail.rawScore ?? "—" }} × {{ detail.weight }}%</span
            ><strong>{{ detail.weightedScore }}</strong>
            <el-button
              v-if="batchStatus(result.status) === 4"
              link
              type="primary"
              @click="appealEditor?.openAppeal(result, detail)"
              >{{ t("assessmentTemplate.appealThisItem") }}</el-button
            >
          </div>
          <el-alert
            v-if="result.missingRequiredDimensionCount"
            type="warning"
            :closable="false"
            :title="
              t('assessmentTemplate.countRequiredDimensionsLackFinalData', {
                count: result.missingRequiredDimensionCount,
              })
            "
          />
        </article>
      </section>
      <el-empty
        v-if="!myResults.length && !myLiveResults.length"
        :description="
          t('assessmentTemplate.noOngoingOrPublishedAssessmentResults')
        "
      />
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
        <el-table :data="myDeclarations"
          ><el-table-column
            prop="title"
            :label="t('batchBusiness.item')"
            min-width="180"
          /><el-table-column
            prop="category"
            :label="t('batchBusiness.category')"
          /><el-table-column
            prop="level"
            :label="t('batchBusiness.level')"
          /><el-table-column
            prop="claimedScore"
            :label="t('batchBusiness.claimedScore')"
            width="90"
          /><el-table-column :label="t('businessLabels.status')" width="140"
            ><template #default="{ row }">{{
              declarationStatusLabels[row.status]
            }}</template></el-table-column
          ><el-table-column
            :label="t('businessLabels.reviewComment')"
            min-width="180"
            ><template #default="{ row }">{{
              row.collegeComment || row.counselorComment || "—"
            }}</template></el-table-column
          ><el-table-column :label="t('businessLabels.actions')" width="260"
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
                ><el-button link @click="openDeclaration(row)">{{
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
                @click="openDeclaration(row)"
                >{{ t("assessmentTemplate.editAndResubmit") }}</el-button
              ></template
            ></el-table-column
          ></el-table
        >
      </section>
    </template>

    <template v-else>
      <el-tabs v-model="activeTab" class="workbench-tabs">
        <el-tab-pane
          :label="t('batchBusiness.assessmentBatch')"
          name="batches"
        />
        <el-tab-pane
          v-if="canEdit"
          :label="t('batchBusiness.assessmentPlan')"
          name="schemes"
        />
        <el-tab-pane
          :label="t('batchBusiness.evidenceReview')"
          name="reviews"
        />
        <el-tab-pane :label="t('batchBusiness.resultReview')" name="results" />
        <el-tab-pane
          :label="t('batchBusiness.publicNoticeAppeals')"
          name="appeals"
        />
      </el-tabs>
      <AssessmentBatches
        v-if="activeTab === 'batches'"
        :batches="batches"
        :schemes="schemes"
        :terms="terms"
        :can-edit="canEdit"
        :can-publish="canPublish"
        :format-date="formatDate"
        :reload="load"
        @live="resultPanel?.openLiveResults($event)"
        @final="resultPanel?.openResults($event)"
      />
      <AssessmentSchemes
        v-if="canEdit && activeTab === 'schemes'"
        :schemes="schemes"
        @saved="load"
      />
      <DeclarationReview
        v-if="activeTab === 'reviews'"
        v-model:keyword="pendingKeyword"
        v-model:page="pendingPage"
        :pending="pending"
        :pending-total="pendingTotal"
        :target-approval-id="targetApprovalId"
        :declaration-status-labels="declarationStatusLabels"
        @reload="load"
      />
      <AssessmentResults
        ref="resultPanel"
        :active="activeTab === 'results'"
        :format-date="formatDate"
        @loaded="activeTab = 'results'"
      />
      <AppealReview
        v-if="activeTab === 'appeals'"
        v-model:keyword="appealKeyword"
        v-model:page="appealPage"
        :appeals="appeals"
        :appeal-total="appealTotal"
        :target-approval-id="targetApprovalId"
        :load="load"
      />
    </template>

    <el-dialog
      v-model="declarationDialog"
      :title="
        editingDeclarationId
          ? t('assessmentTemplate.editEvidenceSubmission')
          : t('assessmentTemplate.submitBonusPointEvidence')
      "
      width="620px"
      ><el-form label-width="100px"
        ><el-form-item :label="t('batchBusiness.assessmentBatch')"
          ><el-select
            v-model="declarationForm.batchId"
            :disabled="Boolean(editingDeclarationId)"
            style="width: 100%"
            ><el-option
              v-for="x in collectingBatches"
              :key="x.id"
              :label="x.name"
              :value="x.id" /></el-select></el-form-item
        ><el-form-item :label="t('batchBusiness.itemRule')"
          ><el-select v-model="declarationForm.ruleId" style="width: 100%"
            ><el-option
              v-for="x in declarationRules"
              :key="x.id"
              :label="
                t('assessmentTemplate.categoryLevelScorePoints', {
                  category: x.category,
                  level: x.level,
                  score: x.score,
                })
              "
              :value="x.id" /></el-select></el-form-item
        ><el-form-item :label="t('batchBusiness.itemName')"
          ><el-input v-model="declarationForm.title" /></el-form-item
        ><el-form-item :label="t('batchBusiness.dateOfOccurrence')"
          ><el-date-picker
            v-model="declarationForm.occurredOn"
            type="date"
            value-format="YYYY-MM-DD" /></el-form-item
        ><el-form-item :label="t('batchBusiness.evidenceDescription')"
          ><el-input
            v-model="declarationForm.evidenceDescription"
            type="textarea"
            :rows="3"
            :placeholder="
              t(
                'assessmentTemplate.evidenceDetailsCertificateNumberOrInformationForReview',
              )
            " /></el-form-item
        ><el-form-item :label="t('batchBusiness.evidenceLink')"
          ><el-input
            v-model="declarationForm.evidenceUrl"
            :placeholder="
              t(
                'assessmentTemplate.httpHTTPSLinkToInstitutionalMaterialsOrTrustedEvidence',
              )
            " /></el-form-item
        ><el-form-item v-if="declarationDialog" :label="t('assessmentTemplate.editEvidenceAttachments')">
          <AttachmentPicker policy-endpoint="/approval-attachments/policy/AssessmentDeclaration" @change="declarationAttachments = $event" />
        </el-form-item><el-alert
          type="info"
          :closable="false"
          :title="
            t('assessmentTemplate.evidenceRequired')
          " /></el-form
      ><template #footer
        ><el-button @click="declarationDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button
        ><el-button
          type="primary"
          :loading="saving"
          @click="createDeclaration"
          >{{ t("workflowBatch.saveDraft") }}</el-button
        ></template
      ></el-dialog
    >
    <AppealDialog v-if="isStudent" ref="appealEditor" @saved="load" />
  </main>
</template>

<style scoped src="../panel.css"></style>
<style scoped src="../cards.css"></style>
<style scoped src="./assessments.css"></style>
