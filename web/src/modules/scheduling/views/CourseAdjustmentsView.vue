<script setup lang="ts">
import CourseAdjustmentDialog from "../components/CourseAdjustmentDialog.vue";
import { getDisplayLocale } from "../../../i18n";
import { useCursorPaging } from "../../../composables/useCursorPaging";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, reactive, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { Check, Plus, Refresh } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";
import { useAuthStore } from "../../../stores/auth";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from "../../../utils/academicTerms";

const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
const isManager = computed(
  () =>
    auth.user?.roles.some((r) =>
      ["SuperAdmin", "AcademicAdmin", "CollegeAdmin"].includes(r),
    ) ?? false,
);
const isTeacher = computed(
  () => auth.user?.roles.includes("Teacher") && !isManager.value,
);

const adjustments = ref<any[]>([]);
const pendingReviews = ref<any[]>([]);
const loading = ref(false);
const reviewLoading = ref(false);
const adjustmentEditor = ref<InstanceType<typeof CourseAdjustmentDialog>>();
const rejectDialog = ref(false);
const currentAdj = ref<any>(null);
const rejectComment = ref("");
const terms = ref<any[]>([]);
const tasks = ref<any[]>([]);
const processingId = ref<string>();
let taskRequest = 0;
let listRequest = 0;
const termId = ref<string>();
const tab = ref(isManager.value ? "reviews" : "mine");
const {
  page: minePage, cursors: mineCursors, nextCursor: nextMineCursor, hasMore: mineHasMore,
  nextPage: nextMinePage, previousPage: previousMinePage, resetCursor: resetMineCursor,
} = useCursorPaging(reactive({ page: 1 }), loading, () => load());
const {
  page: reviewPage, cursors: reviewCursors, nextCursor: nextReviewCursor, hasMore: reviewHasMore,
  nextPage: nextReviewPage, previousPage: previousReviewPage, resetCursor: resetReviewCursor,
} = useCursorPaging(reactive({ page: 1 }), reviewLoading, () => load());
const pageSize = 20;
const targetAdjustmentId = computed(() => {
  const value = route.query.adjustmentId;
  return typeof value === "string" ? value : undefined;
});

const typeLabels = computed<Record<string, string>>(() => ({
  Reschedule: t("adjustmentBatch.reschedule"),
  Cancel: t("adjustmentBatch.cancelClass"),
  Makeup: t("adjustmentBatch.makeupClass"),
  Substitute: t("adjustmentBatch.substituteTeacher"),
}));
const statusLabels = computed<Record<string, string>>(() => ({
  Draft: t("adjustmentBatch.draft"),
  Submitted: t("adjustmentBatch.pendingReview"),
  Approved: t("adjustmentBatch.approved"),
  Rejected: t("adjustmentBatch.returned"),
}));
const statusColors: Record<string, "info" | "warning" | "success" | "danger"> =
  {
    Draft: "info",
    Submitted: "warning",
    Approved: "success",
    Rejected: "danger",
  };
function weekdayLabel(day: number) {
  return day >= 1 && day <= 7
    ? t(`freeClassrooms.weekdays.${day}`)
    : String(day);
}

async function load(resetPages = false) {
  const request = ++listRequest;
  if (resetPages) {
    resetMineCursor();
    resetReviewCursor();
  }
  loading.value = true;
  reviewLoading.value = isManager.value;
  try {
    if (isTeacher.value || !isManager.value) {
      const response = await http.get("/course-adjustments/mine", {
        params: {
          academicTermId: termId.value,
          cursor: mineCursors.value.at(-1),
          pageSize,
        },
      });
      if (request !== listRequest) return;
      adjustments.value = response.data.items;
      mineHasMore.value = response.data.hasMore;
      nextMineCursor.value = response.data.nextCursor;
    }
    if (isManager.value) {
      const response = await http.get("/course-adjustments/pending-reviews", {
        params: {
          academicTermId: targetAdjustmentId.value ? undefined : termId.value,
          adjustmentId: targetAdjustmentId.value,
          cursor: reviewCursors.value.at(-1),
          pageSize,
        },
      });
      if (request !== listRequest) return;
      pendingReviews.value = response.data.items;
      reviewHasMore.value = response.data.hasMore;
      nextReviewCursor.value = response.data.nextCursor;
    }
  } catch (e) {
    if (request === listRequest) ElMessage.error(apiErrorMessage(e));
  } finally {
    if (request === listRequest) {
      loading.value = false;
      reviewLoading.value = false;
    }
  }
}

async function loadTaskOptions() {
  if (!isTeacher.value && isManager.value) return;
  const request = ++taskRequest;
  tasks.value = [];
  try {
    const response = (
      await http.get("/course-adjustments/task-options", {
        params: { academicTermId: termId.value || undefined },
      })
    ).data;
    if (request === taskRequest) tasks.value = response;
  } catch (error) {
    if (request === taskRequest) ElMessage.error(apiErrorMessage(error));
  }
}

async function processAdjustment(id: string, action: "submit" | "approve" | "reject") {
  if (processingId.value) return;
  processingId.value = id;
  try {
    await http.post(`/course-adjustments/${id}/${action}`,
      action === "reject" ? { comment: rejectComment.value.trim() } : undefined);
    if (action === "reject") rejectDialog.value = false;
    ElMessage.success(t({
      submit: "adjustmentBatch.submittedForReview",
      approve: "adjustmentBatch.approved",
      reject: "dashboard.teacher.status.Returned",
    }[action]));
    if (targetAdjustmentId.value === id) await clearReviewFilter();
    else await load(true);
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    processingId.value = undefined;
  }
}

function openReject(adj: any) {
  currentAdj.value = adj;
  rejectComment.value = "";
  rejectDialog.value = true;
}

async function clearReviewFilter() {
  const query = { ...route.query };
  delete query.adjustmentId;
  await router.replace({ query });
}

onMounted(async () => {
  try {
    const termRes = await http.get("/base-data/terms");
    terms.value = termRes.data;
    termId.value = defaultAcademicTermId(terms.value);
    await loadTaskOptions();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
  await load();
  if (isManager.value && targetAdjustmentId.value) tab.value = "reviews";
  if (isTeacher.value && route.query.create === "1") {
    adjustmentEditor.value?.open();
    await router.replace({ path: "/course-adjustments" });
  }
});

watch(targetAdjustmentId, async () => {
  if (isManager.value) {
    tab.value = "reviews";
    await load(true);
  }
});

</script>

<template>
  <div class="page-stack adj-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.courseAdjustment') }}</span>
        <h2>{{ t("adjustmentBatch.classAdjustments") }}</h2>
        <p>
          {{
            t(
              "adjustmentBatch.teachersRequestReschedulingCancellationMakeupClassesOrSubstitutionChangesTakeEffectAfterCollegeReviewAndRelevantPeopleAreNotified",
            )
          }}
        </p>
      </div>
      <div style="display: flex; gap: 8px; align-items: center">
        <el-button
          v-if="isTeacher"
          type="primary"
          :icon="Plus"
          @click="adjustmentEditor?.open()"
          >{{ t("statusChanges.submit") }}</el-button
        >
        <el-button :icon="Refresh" @click="() => load(true)">{{
          t("businessLabels.refresh")
        }}</el-button>
      </div>
    </section>

    <section class="adj-toolbar">
      <el-select
        v-model="termId"
        clearable
        :placeholder="t('businessLabels.allTerms')"
        @change="() => {
          if (targetAdjustmentId) clearReviewFilter();
          else load(true);
          loadTaskOptions();
        }"
      >
        <el-option
          v-for="t in terms"
          :key="t.id"
          :label="academicTermLabel(t)"
          :value="t.id"
          :class="academicTermOptionClass(t)"
        />
      </el-select>
      <el-button v-if="isManager && targetAdjustmentId" @click="clearReviewFilter">
        {{ t("adjustmentBatch.clearReviewFilter") }}
      </el-button>
      <el-segmented
        v-model="tab"
        :options="[
          ...(isTeacher
            ? [{ label: t('adjustmentBatch.myRequests'), value: 'mine' }]
            : []),
          ...(isManager
            ? [{ label: t('adjustmentBatch.pendingReview'), value: 'reviews' }]
            : []),
        ]"
      />
    </section>

    <!-- My applications -->
    <section v-if="tab === 'mine'" v-loading="loading" class="adj-list">
      <article
        v-for="adj in adjustments"
        :key="adj.id"
        class="adj-card"
        :class="adj.status.toLowerCase()"
      >
        <header>
          <div>
            <span>{{ adj.courseCode }} · {{ adj.taskNumber }}</span>
            <h3>{{ adj.courseName }}</h3>
            <p>{{ adj.teacherNames.join("、") }} · {{ adj.collegeName }}</p>
          </div>
          <div class="adj-tags">
            <el-tag
              :type="
                adj.type === 'Reschedule'
                  ? 'primary'
                  : adj.type === 'Cancel'
                    ? 'danger'
                    : adj.type === 'Makeup'
                      ? 'success'
                      : 'warning'
              "
              size="small"
            >
              {{ typeLabels[adj.type] }}
            </el-tag>
            <el-tag :type="statusColors[adj.status]" size="small">{{
              statusLabels[adj.status]
            }}</el-tag>
          </div>
        </header>
        <div class="adj-body">
          <p v-if="adj.reason">
            <b>{{ t("adjustmentBatch.reason") }}</b
            >{{ adj.reason }}
          </p>
          <div v-if="adj.sourceDate" class="adjustment-route">
            <div>
              <small>{{ t("adjustmentBatch.originalSession") }}</small
              ><b>{{
                t("adjustmentBatch.weekWeekDatePeriodsStartEnd", {
                  week: adj.sourceWeek,
                  date: adj.sourceDate,
                  start: adj.sourceStartPeriod,
                  end: adj.sourceStartPeriod + adj.sourcePeriodCount - 1,
                })
              }}</b
              ><span>{{
                adj.sourceClassroomName || t("adjustmentBatch.noFixedClassroom")
              }}</span>
            </div>
            <i>{{ adj.type === "Cancel" ? "×" : "→" }}</i>
            <div v-if="adj.type !== 'Cancel'">
              <small>{{
                adj.type === "Makeup"
                  ? t("adjustmentBatch.addMakeupClass")
                  : t("adjustmentBatch.moveTo")
              }}</small
              ><b>{{
                t("adjustmentBatch.datePeriodsStartEnd", {
                  date: adj.targetDate,
                  start: adj.startPeriod,
                  end: adj.startPeriod + adj.periodCount - 1,
                })
              }}</b
              ><span>{{
                adj.classroomName
                  ? `${adj.buildingName} ${adj.classroomName}`
                  : adj.sourceClassroomName ||
                    t("adjustmentBatch.noFixedClassroom")
              }}</span>
            </div>
            <div v-else>
              <small>{{ t("adjustmentBatch.result") }}</small
              ><b>{{ t("adjustmentBatch.cancelThisSessionOnly") }}</b
              ><span>{{ t("adjustmentBatch.otherWeeksRemainUnchanged") }}</span>
            </div>
          </div>
          <div class="adj-details">
            <span v-if="!adj.sourceDate && adj.targetDate"
              ><b>{{ t("adjustmentBatch.date") }}</b
              >{{ adj.targetDate }}</span
            >
            <span v-if="!adj.sourceDate && adj.dayOfWeek"
              ><b>{{ t("adjustmentBatch.day") }}</b
              >{{ weekdayLabel(adj.dayOfWeek) }}</span
            >
            <span v-if="!adj.sourceDate && adj.startPeriod"
              ><b>{{ t("adjustmentBatch.periods") }}</b
              >{{
                t("adjustmentBatch.periodsStartEnd", {
                  start: adj.startPeriod,
                  end: adj.startPeriod + adj.periodCount - 1,
                })
              }}</span
            >
            <span v-if="!adj.sourceDate && adj.cancelWeek"
              ><b>{{ t("adjustmentBatch.cancelledWeek") }}</b
              >{{
                t("adjustmentBatch.weekWeek", { week: adj.cancelWeek })
              }}</span
            >
            <span v-if="adj.substituteTeacherName"
              ><b>{{ t("adjustmentBatch.substituteTeacher2") }}</b
              >{{ adj.substituteTeacherName }}</span
            >
          </div>
          <el-alert
            v-if="adj.reviewComment"
            :title="
              t('adjustmentBatch.reviewCommentComment', {
                comment: adj.reviewComment,
              })
            "
            type="warning"
            :closable="false"
            show-icon
          />
          <el-button
            text
            type="primary"
            @click="
              $router.push({
                path: '/approvals',
                query: { progressType: 'CourseAdjustment', progressId: adj.id },
              })
            "
            >{{ t("approvalProgress.title") }}</el-button
          >
        </div>
        <footer v-if="adj.status === 'Draft'">
          <el-button size="small" type="primary"
            :loading="processingId === adj.id"
            @click="processAdjustment(adj.id, 'submit')">{{
            t("adjustmentBatch.submitForReview")
          }}</el-button>
        </footer>
      </article>
      <el-empty
        v-if="!adjustments.length"
        :description="t('adjustmentBatch.noClassAdjustmentRequests')"
      />
      <div
        v-if="mineCursors.length || mineHasMore"
        class="table-pagination cursor-pager"
      >
        <el-button
          :disabled="!mineCursors.length || loading"
          @click="previousMinePage"
          >{{ t("businessLabels.previous") }}</el-button
        >
        <span>{{ t("adjustmentBatch.batchPage", { page: minePage }) }}</span>
        <el-button
          type="primary"
          :disabled="!mineHasMore || loading"
          @click="nextMinePage"
          >{{ t("businessLabels.next") }}</el-button
        >
      </div>
    </section>

    <!-- Pending reviews -->
    <section
      v-if="tab === 'reviews'"
      v-loading="reviewLoading"
      class="adj-list"
    >
      <article
        v-for="adj in pendingReviews"
        :key="adj.id"
        class="adj-card review"
      >
        <header>
          <div>
            <span>{{ adj.courseCode }} · {{ adj.taskNumber }}</span>
            <h3>{{ adj.courseName }}</h3>
            <p>{{ adj.teacherNames.join("、") }} · {{ adj.collegeName }}</p>
          </div>
          <el-tag
            :type="
              adj.type === 'Reschedule'
                ? 'primary'
                : adj.type === 'Cancel'
                  ? 'danger'
                  : adj.type === 'Makeup'
                    ? 'success'
                    : 'warning'
            "
            size="small"
          >
            {{ typeLabels[adj.type] }}
          </el-tag>
        </header>
        <div class="adj-body">
          <p>
            <b>{{ t("adjustmentBatch.reason") }}</b
            >{{ adj.reason }}
          </p>
          <div v-if="adj.sourceDate" class="adjustment-route">
            <div>
              <small>{{ t("adjustmentBatch.originalSession") }}</small
              ><b>{{
                t("adjustmentBatch.weekWeekDatePeriodsStartEnd", {
                  week: adj.sourceWeek,
                  date: adj.sourceDate,
                  start: adj.sourceStartPeriod,
                  end: adj.sourceStartPeriod + adj.sourcePeriodCount - 1,
                })
              }}</b
              ><span>{{
                adj.sourceClassroomName || t("adjustmentBatch.noFixedClassroom")
              }}</span>
            </div>
            <i>{{ adj.type === "Cancel" ? "×" : "→" }}</i>
            <div v-if="adj.type !== 'Cancel'">
              <small>{{
                adj.type === "Makeup"
                  ? t("adjustmentBatch.addMakeupClass")
                  : t("adjustmentBatch.moveTo")
              }}</small
              ><b>{{
                t("adjustmentBatch.datePeriodsStartEnd", {
                  date: adj.targetDate,
                  start: adj.startPeriod,
                  end: adj.startPeriod + adj.periodCount - 1,
                })
              }}</b
              ><span>{{
                adj.classroomName
                  ? `${adj.buildingName} ${adj.classroomName}`
                  : adj.sourceClassroomName ||
                    t("adjustmentBatch.noFixedClassroom")
              }}</span>
            </div>
            <div v-else>
              <small>{{ t("adjustmentBatch.result") }}</small
              ><b>{{ t("adjustmentBatch.cancelThisSessionOnly") }}</b
              ><span>{{ t("adjustmentBatch.otherWeeksRemainUnchanged") }}</span>
            </div>
          </div>
          <div class="adj-details">
            <span v-if="!adj.sourceDate && adj.targetDate"
              ><b>{{ t("adjustmentBatch.date") }}</b
              >{{ adj.targetDate }}</span
            >
            <span v-if="!adj.sourceDate && adj.dayOfWeek"
              ><b>{{ t("adjustmentBatch.day") }}</b
              >{{ weekdayLabel(adj.dayOfWeek) }}</span
            >
            <span v-if="!adj.sourceDate && adj.startPeriod"
              ><b>{{ t("adjustmentBatch.periods") }}</b
              >{{
                t("adjustmentBatch.periodsStartEnd", {
                  start: adj.startPeriod,
                  end: adj.startPeriod + adj.periodCount - 1,
                })
              }}</span
            >
            <span v-if="!adj.sourceDate && adj.cancelWeek"
              ><b>{{ t("adjustmentBatch.cancelledWeek") }}</b
              >{{
                t("adjustmentBatch.weekWeek", { week: adj.cancelWeek })
              }}</span
            >
            <span v-if="adj.substituteTeacherName"
              ><b>{{ t("adjustmentBatch.substituteTeacher2") }}</b
              >{{ adj.substituteTeacherName }}</span
            >
          </div>
          <p class="adj-meta">
            <b>{{ t("adjustmentBatch.submitted") }}</b
            >{{ new Date(adj.submittedAt).toLocaleString(getDisplayLocale()) }}
          </p>
        </div>
        <footer>
          <el-button
            size="small"
            type="danger"
            plain
            :disabled="!!processingId"
            @click="openReject(adj)"
            >{{ t("adjustmentBatch.return") }}</el-button
          >
          <el-button
            size="small"
            type="success"
            :icon="Check"
            :loading="processingId === adj.id"
            @click="processAdjustment(adj.id, 'approve')"
            >{{ t("businessLabels.approve") }}</el-button
          >
        </footer>
      </article>
      <el-empty
        v-if="!pendingReviews.length"
        :description="t('adjustmentBatch.noRequestsAwaitingReview')"
      />
      <div
        v-if="reviewCursors.length || reviewHasMore"
        class="table-pagination cursor-pager"
      >
        <el-button
          :disabled="!reviewCursors.length || reviewLoading"
          @click="previousReviewPage"
          >{{ t("businessLabels.previous") }}</el-button
        >
        <span>{{ t("adjustmentBatch.batchPage", { page: reviewPage }) }}</span>
        <el-button
          type="primary"
          :disabled="!reviewHasMore || reviewLoading"
          @click="nextReviewPage"
          >{{ t("businessLabels.next") }}</el-button
        >
      </div>
    </section>

    <CourseAdjustmentDialog
      ref="adjustmentEditor"
      :tasks="tasks"
      :weekday-label="weekdayLabel"
      @created="load(true)"
    />

    <!-- Reject dialog -->
    <el-dialog
      v-model="rejectDialog"
      :title="t('adjustmentBatch.returnRequest')"
      width="500px"
    >
      <el-form label-position="top">
        <el-form-item :label="t('adjustmentBatch.returnComment')">
          <el-input
            v-model="rejectComment"
            type="textarea"
            :rows="3"
            maxlength="500"
            show-word-limit
            :placeholder="
              t('adjustmentBatch.explainWhyThisRequestIsBeingReturned')
            "
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="rejectDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="danger" :loading="!!processingId"
          @click="currentAdj && processAdjustment(currentAdj.id, 'reject')">{{
          t("adjustmentBatch.confirmReturn")
        }}</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.adj-toolbar {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-bottom: 16px;
  flex-wrap: wrap;
}
.adj-list {
  display: grid;
  gap: 12px;
}
.adj-card {
  background: var(--surface);
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
  padding: 16px 20px;
}
.adj-card header {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  gap: 12px;
}
.adj-card header h3 {
  font-size: 15px;
  margin: 4px 0;
}
.adj-card header p {
  font-size: 12px;
  color: var(--muted);
  margin: 0;
}
.adj-card header span {
  font-size: 11px;
  color: var(--muted);
  text-transform: uppercase;
}
.adj-tags {
  display: flex;
  gap: 6px;
  flex-shrink: 0;
}
.adj-body {
  margin: 12px 0;
  font-size: 13px;
}
.adj-details {
  display: flex;
  flex-wrap: wrap;
  gap: 4px 16px;
  color: var(--muted);
  font-size: 12px;
  margin-top: 8px;
}
.adj-meta {
  font-size: 11px;
  color: var(--muted);
  margin-top: 8px;
}
.adj-card footer {
  display: flex;
  justify-content: flex-end;
  gap: 8px;
  border-top: 1px solid #ebeef5;
  padding-top: 12px;
}
.adj-card.review {
  border-left: 4px solid #e6a23c;
}
.adj-card.draft {
  border-left: 4px solid #909399;
}
.adj-card.submitted {
  border-left: 4px solid #e6a23c;
}
.adj-card.approved {
  border-left: 4px solid #67c23a;
}
.adj-card.rejected {
  border-left: 4px solid #f56c6c;
}
.adjustment-route {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 34px minmax(0, 1fr);
  align-items: stretch;
  gap: 8px;
  margin: 12px 0;
  padding: 10px;
  background: #f4f7f9;
  border: 1px solid #dfe7eb;
}
.adjustment-route > div {
  display: grid;
  gap: 4px;
  padding: 9px 11px;
  background: white;
  border-left: 3px solid var(--teal);
}
.adjustment-route small {
  color: var(--muted);
  font-size: 10px;
}
.adjustment-route b {
  font-size: 12px;
  color: var(--ink);
}
.adjustment-route span {
  color: var(--muted);
  font-size: 11px;
}
.adjustment-route > i {
  align-self: center;
  color: var(--indigo);
  font:
    700 20px/1 Consolas,
    monospace;
  text-align: center;
}
@media (max-width: 680px) {
  .adjustment-route {
    grid-template-columns: 1fr;
  }
  .adjustment-route > i {
    transform: rotate(90deg);
    padding: 2px;
  }
}
</style>
