import CourseAdjustmentDialog from "../components/CourseAdjustmentDialog.vue"
import { useCursorPaging } from "../../../composables/useCursorPaging"
import { useI18n } from "vue-i18n"
import { computed, onMounted, reactive, ref, watch } from "vue"
import { useRoute, useRouter } from "vue-router"
import http, { apiErrorMessage } from "../../../api/http"
import { useAuthStore } from "../../../stores/auth"
import { defaultAcademicTermId } from "../../../utils/academicTerms"

export function useCourseAdjustmentsPage() {
  const { t } = useI18n();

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

  return {
    t, isManager, isTeacher, adjustments, pendingReviews, loading, reviewLoading, adjustmentEditor,
    rejectDialog, currentAdj, rejectComment, terms, tasks, processingId, termId, tab, minePage,
    mineCursors, mineHasMore, nextMinePage, previousMinePage, reviewPage, reviewCursors,
    reviewHasMore, nextReviewPage, previousReviewPage, targetAdjustmentId, typeLabels, statusLabels,
    statusColors, weekdayLabel, load, loadTaskOptions, processAdjustment, openReject,
    clearReviewFilter,
  }
}
