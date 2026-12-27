import { computed, onBeforeUnmount, ref, shallowRef } from "vue";
import { ElMessage } from "element-plus";
import { apiErrorMessage } from "../../../api/http";
import { getGradeRecords, getReviewed, getStudentApplications } from "../api/approvalQueries";

// Each list owns its request so changing the reviewed page cannot cancel a student's course options.
function useApprovalQuery<T>(query: (signal: AbortSignal) => Promise<T>) {
  const data = shallowRef<T>();
  const loading = ref(false);
  let active: AbortController | undefined;

  async function refresh() {
    active?.abort();
    const request = new AbortController();
    active = request;
    loading.value = true;
    try {
      const result = await query(request.signal);
      if (!request.signal.aborted) data.value = result;
    } catch (error) {
      if (!request.signal.aborted) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (active === request) loading.value = false;
    }
  }

  onBeforeUnmount(() => active?.abort());
  return { data, loading, refresh };
}

export function useApprovalRecords() {
  const reviewedPage = ref(1);
  const history = useApprovalQuery(signal => getReviewed(reviewedPage.value, signal));
  const student = useApprovalQuery(getStudentApplications);
  const teacher = useApprovalQuery(getGradeRecords);

  return {
    reviewedPage,
    reviewed: computed(() => history.data.value?.items ?? []),
    reviewedTotal: computed(() => history.data.value?.total ?? 0),
    enrolledCourses: computed(() => student.data.value?.courses ?? []),
    myGrades: computed(() => student.data.value?.grades ?? []),
    myExemptions: computed(() => student.data.value?.exemptions ?? []),
    myDeferred: computed(() => student.data.value?.deferred ?? []),
    mySubstitutions: computed(() => student.data.value?.substitutions ?? []),
    gradeRecords: computed(() => teacher.data.value ?? []),
    studentLoading: student.loading,
    teacherLoading: teacher.loading,
    recordsLoading: computed(() => history.loading.value || student.loading.value),
    loadReviewed: history.refresh,
    loadStudent: student.refresh,
    loadTeacher: teacher.refresh,
  };
}
