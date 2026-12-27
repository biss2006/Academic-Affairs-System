<script setup lang="ts">
import { supportedLocales } from "../../../i18n";
import { useI18n } from "vue-i18n";
import { useGradeRegister } from "../composables/useGradeRegister";
import { useGradeReview } from "../composables/useGradeReview";
const { t } = useI18n();
import GradeTaskList from "../components/GradeTaskList.vue";
import GradeTaskFilters from "../components/GradeTaskFilters.vue";
import type { GradeTask, TaskFilters } from "../types/tasks";
import { queryGradeTasks } from "../api/tasks";
import GradeActions from "../components/GradeActions.vue";
import GradeSubmissionBatches from "../components/GradeSubmissionBatches.vue";
import GradeRecordToolbar from "../components/GradeRecordToolbar.vue";
import GradeAppealPanel from "../../../components/GradeAppealPanel.vue";
import { computed, onMounted, ref, watch } from "vue";
import { Plus, Refresh } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";

import { useAuthStore } from "../../../stores/auth";
import { useRoute } from "vue-router";
import { defaultAcademicTermId, type AcademicTermLike } from "../../../utils/academicTerms";
import GradeEntryTable from "../components/GradeEntryTable.vue";
import StudentTranscript from "../components/StudentTranscript.vue";
import CreateGradeSheetDialog from "../components/CreateGradeSheetDialog.vue";
import { loadTranscript } from "../api/sheets";
import type { Transcript } from "../types/grades";
import GradeStatistics from "../components/GradeStatistics.vue";

const auth = useAuthStore();
const route = useRoute();
const canExportGrades = computed(() =>
  auth.user?.roles.some((role) =>
    ["SuperAdmin", "AcademicAdmin", "CollegeAdmin", "Teacher"].includes(role),
  ),
);
const isStudent = computed(
  () => auth.user?.roles.includes("Student") && !canExportGrades.value,
);
const terms = ref<AcademicTermLike[]>([]);
const tasks = ref<GradeTask[]>([]);
const selectedTask = ref<GradeTask | null>(null);
const detail = ref<any | null>(null);
const transcript = ref<Transcript>({ student: null, records: [] });
const createSheetDialog = ref<InstanceType<typeof CreateGradeSheetDialog>>();
const loading = ref(false);
const detailLoading = ref(false);
const gradeActions = ref<InstanceType<typeof GradeActions>>();
function defaultFilters(): TaskFilters {
  return {
    termId: defaultAcademicTermId(terms.value),
    archiveFilter: false,
    taskKeyword: "",
    teacherKeyword: "",
    classKeyword: "",
  };
}
const filters = ref(defaultFilters());
if (typeof route.query.keyword === "string") filters.value.taskKeyword = route.query.keyword;
const canArchive = computed(() =>
  auth.user?.roles.some((r) =>
    ["SuperAdmin", "AcademicAdmin", "CollegeAdmin"].includes(r),
  ),
);
const taskPage = ref(1);
const taskTotal = ref(0);
const recordKeyword = ref("");
const recordPage = ref(1);
const recordPageSize = 50;
const missingRequiredOnly = ref(false);
const experimentGradeItemId = ref("");
const { autoSaveState, registerBusy, resetSnapshot, withGradeRegister, saveRecords } =
  useGradeRegister(detail, loadDetail);
const review = useGradeReview(() => detail.value.id, recordPage, missingRequiredOnly, loadDetail, refreshTasks);
const { selectedGradeRecords, handleGradeSelectionChange } = review;

const targetSheetId = computed(() => {
  const value = route.query.sheetId;
  return typeof value === "string" ? value : undefined;
});
const targetTaskId = computed(() => {
  const value = route.query.taskId;
  return typeof value === "string" ? value : undefined;
});

const statusLabels = computed<Record<string, string>>(() => ({
  Draft: t("gradesScript.enteringGrades"),
  Submitted: t("gradesScript.awaitingReview"),
  Approved: t("gradesScript.approved"),
  Published: t("gradesScript.published"),
  Returned: t("gradesScript.returned"),
}));
const examStatusLabels = computed<Record<string, string>>(() => ({
  Normal: t("gradesScript.normal"),
  Absent: t("gradesScript.absent"),
  Deferred: t("gradesScript.deferred"),
  Exempt: t("gradesScript.exempt"),
  Makeup: t("gradesScript.makeup"),
  Disqualified: t("gradesScript.disqualified"),
}));
const evaluationMethodLabels = computed<Record<string, string>>(() => ({
  Percentage: t("gradesScript.percentage"),
  PassFail: t("gradesScript.passFail"),
  LetterGrade: t("gradesScript.abcdeLetterGrades"),
}));
const gradeResultLabels = computed<Record<string, string>>(() => ({
  Pass: t("gradesScript.pass"),
  Fail: t("gradesScript.fail"),
  A: "A",
  B: "B",
  C: "C",
  D: "D",
  E: "E",
}));
function load(resetPage = false) {
  return withGradeRegister(() => refreshTasks(resetPage));
}

async function refreshTasks(resetPage = false) {
  loading.value = true;
  try {
    if (isStudent.value) {
      transcript.value = await loadTranscript(filters.value.termId);
      return;
    }
    if (resetPage) taskPage.value = 1;
    const response = await queryGradeTasks(
      filters.value, taskPage.value, targetSheetId.value, targetTaskId.value,
    );
    tasks.value = response.items;
    taskTotal.value = response.total;
    const preferred = tasks.value.find(
      (item) =>
        (targetSheetId.value && item.sheet?.id === targetSheetId.value) ||
        item.id === targetTaskId.value ||
        item.id === selectedTask.value?.id,
    );
    if (preferred) {
      if (preferred.id !== selectedTask.value?.id) {
        recordPage.value = 1;
        recordKeyword.value = "";
        missingRequiredOnly.value = false;
        detail.value = null;
      }
      selectedTask.value = preferred;
      if (preferred.sheet) await loadDetail();
    } else {
      selectedTask.value = null;
      detail.value = null;
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    loading.value = false;
  }
}

async function selectTask(task: GradeTask) {
  await withGradeRegister(async () => {
    selectedTask.value = task;
    recordPage.value = 1;
    recordKeyword.value = "";
    missingRequiredOnly.value = false;
    detail.value = null;
    if (task.sheet) await loadDetail();
  });
}

async function loadDetail(
  page = recordPage.value,
  missingOnly = missingRequiredOnly.value,
  keyword = recordKeyword.value,
) {
  if (!selectedTask.value?.sheet) return;
  detailLoading.value = true;
  try {
    const response = (
      await http.get(`/grades/sheets/${selectedTask.value.sheet.id}`, {
        params: {
          recordPage: page,
          recordPageSize,
          studentKeyword: keyword.trim() || undefined,
          missingRequiredOnly: missingOnly || undefined,
        },
      })
    ).data;
    detail.value = response.sheet;
    selectedGradeRecords.value = [];
    detail.value.canEdit = response.canEdit;
    detail.value.canReview = response.canReview;
    detail.value.canPublish = response.canPublish;
    detail.value.canReviewBatches = response.canReviewBatches;
    detail.value.canPublishBatches = response.canPublishBatches;
    recordPage.value = response.sheet.recordPage ?? page;
    missingRequiredOnly.value = missingOnly;
    recordKeyword.value = keyword;
    resetSnapshot();
    if (
      !detail.value.items?.some(
        (item: any) => item.id === experimentGradeItemId.value,
      )
    ) {
      experimentGradeItemId.value =
        detail.value.items?.find((item: any) => item.sourceType === 'ExperimentSummary')
          ?.id ??
        detail.value.items?.find((item: any) =>
          supportedLocales.some((locale) => item.name.toLocaleLowerCase(locale)
            .includes(t('gradesScript.presets.lab', {}, { locale }).toLocaleLowerCase(locale))),
        )
          ?.id ??
        detail.value.items?.[0]?.id ??
        "";
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    detailLoading.value = false;
  }
}

async function changeTaskPage(page: number) {
  await withGradeRegister(async () => {
    taskPage.value = page;
    await refreshTasks();
  });
}

function resetTaskFilters() {
  filters.value = defaultFilters();
  load(true);
}

async function searchRecords() {
  await changeRecordPage(1);
}

async function changeRecordPage(page: number) {
  await withGradeRegister(() => loadDetail(page));
}

function toggleMissingRequired() {
  return withGradeRegister(() => loadDetail(1, !missingRequiredOnly.value));
}

watch([targetSheetId, targetTaskId], async () => {
  if (!isStudent.value) await load(true);
});

onMounted(async () => {
  try {
    terms.value = (await http.get("/base-data/terms")).data;
    filters.value.termId = defaultAcademicTermId(terms.value);
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
});

</script>

<template>
  <div class="page-stack grade-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.academicRecord') }}</span>
        <h2>
          {{
            isStudent
              ? t("gradesTemplate.courseGradesThisTerm")
              : t("dashboard.admin.actions.grades.label")
          }}
        </h2>
        <p v-if="isStudent">
          {{
            t(
              "gradesTemplate.viewOfficiallyPublishedGradesCreditsAndGPAForThisTermForAllCoursesSeeTheAcademicOverview",
            )
          }}
        </p>
        <p v-else>
          {{
            t(
              "gradesTemplate.manageGradeEntryCollegeReviewAndUniversityPublicationWithCustomizableCourseworkLabAndInternshipComponents",
            )
          }}
        </p>
      </div>
      <el-button :icon="Refresh" :disabled="registerBusy" @click="load()">{{
        t("businessLabels.refresh")
      }}</el-button>
    </section>

    <StudentTranscript
      v-if="isStudent"
      :transcript="transcript"
      :loading="loading"
      :exam-status-labels="examStatusLabels"
      :grade-result-labels="gradeResultLabels"
    />

    <template v-else>
      <GradeAppealPanel :student="false" />
      <GradeTaskFilters
        v-model="filters"
        :terms="terms"
        :tasks="tasks"
        :selected-task="selectedTask"
        :task-total="taskTotal"
        :status-labels="statusLabels"
        :can-archive="!!canArchive"
        :register-busy="registerBusy"
        @search="load(true)"
        @reset="resetTaskFilters"
        @changed="load()"
      />
      <section class="grade-workspace" v-loading="loading" :inert="registerBusy">
        <GradeTaskList
          :tasks="tasks"
          :selected-task="selectedTask"
          :task-page="taskPage"
          :task-total="taskTotal"
          :status-labels="statusLabels"
          @select="selectTask"
          @page="changeTaskPage"
        />

        <main class="grade-register" v-loading="detailLoading">
          <el-empty
            v-if="!selectedTask"
            :description="
              t(
                'workflowBatch.selectATeachingClassFromTheLeftToOpenItsGradeSheet',
              )
            "
          />
          <section v-else-if="!selectedTask.sheet" class="grade-create-empty">
            <el-icon><DocumentChecked /></el-icon>
            <h3>{{ selectedTask.courseName }}</h3>
            <p>
              {{
                t(
                  "gradesTemplate.noGradeSheetExistsForTaskStudentRowsAreCreatedFromTheActiveEnrollmentRoster",
                  { task: selectedTask.taskNumber },
                )
              }}
            </p>
            <el-button type="primary" :icon="Plus" @click="createSheetDialog?.open()">{{
              t("workflowBatch.createGradeSheet2")
            }}</el-button>
          </section>
          <template v-else-if="detail">
            <header class="grade-register-head">
              <div>
                <span>{{ detail.courseCode }} · {{ detail.taskNumber }}</span>
                <h3>
                  {{
                    t("gradesTemplate.courseGradeSheet", {
                      course: detail.courseName,
                    })
                  }}
                </h3>
                <p>
                  {{ detail.termName }} ·
                  {{
                    detail.teacherNames.join(t("academicPlanning.separator"))
                  }}
                  ·
                  {{ detail.classNames.join(t("academicPlanning.separator")) }}
                </p>
                <p v-if="detail.courseCollegeName" class="college-meta">
                  {{
                    t("gradesTemplate.offeringCollegeCollege", {
                      college: detail.courseCollegeName,
                    })
                  }}
                </p>
              </div>
              <div class="status-badge-group">
                <i :class="detail.status.toLowerCase()">{{
                  statusLabels[detail.status]
                }}</i>
                <el-button
                  text
                  type="primary"
                  @click="
                    $router.push({
                      path: '/approvals',
                      query: {
                        progressType: 'GradeSheet',
                        progressId: detail.id,
                      },
                    })
                  "
                  >{{ t("approvalProgress.title") }}</el-button
                >
                <small
                  v-if="
                    detail.status === 'Submitted' && detail.needsCollegeReview
                  "
                >
                  {{
                    t("pageTemplate.reviewRequired", {
                      college: detail.needsCollegeReview,
                    })
                  }}
                </small>
              </div>
            </header>

            <GradeStatistics
              :detail="detail"
              :sheet="selectedTask?.sheet"
              :evaluation-method-labels="evaluationMethodLabels"
            />

            <el-alert
              v-if="detail.status === 'Returned'"
              :title="
                t('gradesTemplate.returnedForRevisionComment', {
                  comment: detail.reviewComment,
                })
              "
              type="warning"
              :closable="false"
              show-icon
            />

            <GradeSubmissionBatches
              :detail="detail"
              :review="review"
              :with-grade-register="withGradeRegister"
              :status-labels="statusLabels"
            />
            <GradeRecordToolbar
              v-model="recordKeyword"
              :detail="detail"
              :review="review"
              :with-grade-register="withGradeRegister"
              :can-export-grades="!!canExportGrades"
              :register-busy="registerBusy"
              :missing-required-only="missingRequiredOnly"
              :record-page="recordPage"
              @search="searchRecords"
              @export="gradeActions?.openGradeExport()"
              @toggle-missing="toggleMissingRequired"
            />

            <GradeEntryTable
              :detail="detail"
              :missing-required-only="missingRequiredOnly"
              :exam-status-labels="examStatusLabels"
              :grade-result-labels="gradeResultLabels"
              @selection-change="handleGradeSelectionChange"
            />
            <el-pagination
              v-if="detail.recordTotal > recordPageSize"
              class="grade-record-pagination"
              background
              layout="total, prev, pager, next"
              :current-page="recordPage"
              :page-size="recordPageSize"
              :total="detail.recordTotal"
              @current-change="changeRecordPage"
            />

            <GradeActions
              ref="gradeActions"
              v-model="experimentGradeItemId"
              :detail="detail"
              :review="review"
              :with-grade-register="withGradeRegister"
              :status-labels="statusLabels"
              :register-busy="registerBusy"
              :auto-save-state="autoSaveState"
              :save-records="saveRecords"
              :load-detail="loadDetail"
            />
          </template>
        </main>
      </section>
    </template>

    <CreateGradeSheetDialog
      ref="createSheetDialog"
      :task="selectedTask"
      :evaluation-method-labels="evaluationMethodLabels"
      :busy="registerBusy"
      :run="withGradeRegister"
      :refresh="refreshTasks"
    />

  </div>
</template>

<style scoped>
/* College review */
.college-meta {
  color: var(--muted);
  font-size: 12px;
  margin-top: 2px;
}
.status-badge-group {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: 4px;
}
.status-badge-group small {
  font-size: 11px;
  color: var(--muted);
}
.grade-record-pagination {
  justify-content: flex-end;
  padding: 14px 16px;
  border-top: 1px solid var(--line);
}
@media (max-width: 760px) {
  .grade-record-pagination {
    justify-content: center;
  }
}
</style>
