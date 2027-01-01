import ExperimentGradeWorkbench from "../components/ExperimentGradeWorkbench.vue"
import CustomExportDialog from "../../../components/CustomExportDialog.vue"
import { useI18n } from "vue-i18n"
import { computed, onMounted, onBeforeUnmount, ref, watch, useTemplateRef } from "vue"
import { ElMessage } from "element-plus"
import http, { apiErrorMessage } from "../../../api/http"
import { downloadApiFile } from "../../../api/excel"
import { useAuthStore } from "../../../stores/auth"
import { useRoute } from "vue-router"
import { defaultAcademicTermId } from "../../../utils/academicTerms"

export function useExperimentGradesPage() {
  const { t } = useI18n();

  const auth = useAuthStore();
  const route = useRoute();
  const isStudent = computed(() => auth.user?.roles.includes("Student") ?? false);
  const canViewAllColleges = computed(
    () =>
      auth.user?.roles.some((role) =>
        ["SuperAdmin", "AcademicAdmin"].includes(role),
      ) ?? false,
  );
  const loading = ref(false);
  const workbench = ref<InstanceType<typeof ExperimentGradeWorkbench>>();
  const openedTargetSheetId = ref<string | undefined>();
  const terms = ref<any[]>([]);
  const colleges = ref<any[]>([]);
  const termId = ref("");
  const statusFilter = ref("");
  const collegeId = ref("");
  const projectKeyword = ref(
    typeof route.query.keyword === "string" ? route.query.keyword : "",
  );
  const projectPage = ref(1);
  const projectPageSize = ref(20);
  const courseTotal = ref(0);
  const courses = ref<any[]>([]);
  const studentResults = ref<any[]>([]);

  const targetSheetId = computed(() => {
    const value = route.query.sheetId;
    return typeof value === "string" ? value : undefined;
  });

  const statusLabels = computed<Record<string, string>>(() => ({
    Draft: t("experimentGradesScript.enteringGrades"),
    Submitted: t("experimentGradesScript.awaitingReview"),
    Approved: t("experimentGradesScript.approved"),
    Published: t("experimentGradesScript.published"),
    Returned: t("experimentGradesScript.returned"),
  }));
  const statusTypes: Record<string, string> = {
    Draft: "info",
    Submitted: "warning",
    Approved: "success",
    Published: "primary",
    Returned: "danger",
  };
  const participationLabels = computed<Record<string, string>>(() => ({
    Pending: t("experimentGradesScript.pending"),
    Completed: t("experimentGradesScript.completed"),
    Absent: t("experimentGradesScript.absent"),
    Excused: t("experimentGradesScript.onLeave"),
    Makeup: t("experimentGradesScript.makeup"),
    Exempt: t("experimentGradesScript.exempt"),
  }));
  const modeLabels = computed<Record<string, string>>(() => ({
    Centralized: t("experimentGradesScript.scheduled"),
    SelfScheduled: t("experimentGradesScript.selfBooked"),
  }));
  const weekdayLabels = computed(() => [
    "",
    t("experimentGradesScript.mon"),
    t("experimentGradesScript.tue"),
    t("experimentGradesScript.wed"),
    t("experimentGradesScript.thu"),
    t("experimentGradesScript.fri"),
    t("experimentGradesScript.sat"),
    t("experimentGradesScript.sun"),
  ]);

  function projectScheduleLabel(project: any) {
    const entry = project.scheduleEntry;
    if (!entry)
      return (
        modeLabels.value[project.arrangementMode] ??
        t("experimentGradesScript.notScheduled")
      );
    const week = project.scheduleWeek ?? "—";
    const endPeriod = entry.startPeriod + entry.periodCount - 1;
    const periods =
      entry.periodCount === 1
        ? t("experimentGradesScript.period", { start: entry.startPeriod })
        : t("experimentGradesScript.periods", {
            start: entry.startPeriod,
            end: endPeriod,
          });
    return t("experimentGradesScript.schedule", {
      week,
      day:
        weekdayLabels.value[entry.dayOfWeek] ??
        t("experimentGradesScript.weekday", { day: entry.dayOfWeek }),
      periods,
    });
  }

  let listRequest: AbortController | undefined;
  onBeforeUnmount(() => listRequest?.abort());

  async function load() {
    listRequest?.abort();
    const current = new AbortController();
    listRequest = current;
    loading.value = true;
    try {
      if (isStudent.value) {
        const { data } = await http.get("/experiment-grades/mine", { signal: current.signal });
        if (!current.signal.aborted) studentResults.value = data;
      } else {
        const locatingSheet = targetSheetId.value;
        const data = (
          await http.get("/experiment-grades/management", {
            signal: current.signal,
            params: {
              academicTermId: locatingSheet
                ? undefined
                : termId.value || undefined,
              status: locatingSheet ? undefined : statusFilter.value || undefined,
              collegeId: locatingSheet ? undefined : collegeId.value || undefined,
              keyword: locatingSheet
                ? undefined
                : projectKeyword.value.trim() || undefined,
              page: projectPage.value,
              pageSize: projectPageSize.value,
              sheetId: locatingSheet,
            },
          })
        ).data;
        if (current.signal.aborted) return;
        courses.value = data.items;
        courseTotal.value = data.total;
        projectPage.value = data.page;
        projectPageSize.value = data.pageSize;
        const targetProject =
          targetSheetId.value &&
          courses.value
            .flatMap((course: any) => course.projects)
            .find((project: any) => project.sheet?.id === targetSheetId.value);
        if (targetProject && openedTargetSheetId.value !== targetSheetId.value) {
          openedTargetSheetId.value = targetSheetId.value;
          await workbench.value?.openDetail(targetProject.sheet.id);
        }
      }
    } catch (error) {
      if (!current.signal.aborted) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (listRequest === current) loading.value = false;
    }
  }

  watch(targetSheetId, async () => {
    openedTargetSheetId.value = undefined;
    if (!isStudent.value) {
      projectPage.value = 1;
      await load();
    }
  });

  const exportDialog = useTemplateRef<InstanceType<typeof CustomExportDialog>>("exportDialog");
  const exportCourse = ref<any>();
  async function openCourseExport(course: any) {
    try {
      const path = `/experiment-grades/teaching-tasks/${course.teachingTaskId}/export.xlsx`;
      const { data } = await http.get<string[]>(path, { params: { columnsOnly: true } });
      exportCourse.value = course;
      exportDialog.value?.open(data, t("experimentGradesScript.courseFile", { course: course.courseCode, task: course.taskNumber }));
    } catch (error) { ElMessage.error(apiErrorMessage(error)); }
  }
  async function exportCourseScores(columns: number[], filename: string, format: string) {
    const course = exportCourse.value;
    if (!course) return;
    try {
      await downloadApiFile(`/experiment-grades/teaching-tasks/${course.teachingTaskId}/export.xlsx`, filename,
        { params: { columns: columns.join(','), format } }, filename);
      ElMessage.success(t("experimentGradesScript.courseLabGradesExported"));
    } catch (error) { ElMessage.error(apiErrorMessage(error)); }
  }


  onMounted(async () => {
    if (!isStudent.value) {
      try {
        const requests: Promise<any>[] = [http.get("/base-data/terms")];
        if (canViewAllColleges.value)
          requests.push(http.get("/base-data/colleges"));
        const [termResponse, collegeResponse] = await Promise.all(requests);
        terms.value = termResponse.data;
        colleges.value = collegeResponse?.data ?? [];
        termId.value = defaultAcademicTermId(terms.value) ?? "";
      } catch (error) {
        ElMessage.error(apiErrorMessage(error));
      }
    }
    await load();
  });

  return {
    t, isStudent, canViewAllColleges, loading, workbench, terms, colleges, termId, statusFilter,
    collegeId, projectKeyword, projectPage, projectPageSize, courseTotal, courses, studentResults,
    statusLabels, statusTypes, participationLabels, modeLabels, projectScheduleLabel, load,
    openCourseExport, exportCourseScores,
  }
}
