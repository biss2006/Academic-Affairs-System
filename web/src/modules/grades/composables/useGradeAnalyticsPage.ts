import { useI18n } from "vue-i18n"
import GradeRefreshDialog from "../components/GradeRefreshDialog.vue"
import { computed, onMounted, reactive, ref } from "vue"
import http, { apiErrorMessage } from "../../../api/http"
import { downloadApiFile } from "../../../api/excel"
import { defaultAcademicTermId } from "../../../utils/academicTerms"
import { useAuthStore } from "../../../stores/auth"
import type { ClassReport, HistoryMetric, TeachingClassItem, CourseOverviewItem, CourseReport } from "../types/analytics"

export function useGradeAnalyticsPage() {
  const { t } = useI18n();

  const terms = ref<any[]>([]);
  const colleges = ref<any[]>([]);
  const auth = useAuthStore();
  const canManageSchedule = computed(
    () =>
      auth.user?.roles.some((role) =>
        ["SuperAdmin", "AcademicAdmin"].includes(role),
      ) ?? false,
  );
  const canViewCourseOverview = computed(
    () =>
      auth.user?.roles.some((role) =>
        ["SuperAdmin", "AcademicAdmin", "CollegeAdmin", "Leader"].includes(role),
      ) ?? false,
  );
  const analysisMode = ref<"classes" | "courses">("classes");
  const classes = ref<TeachingClassItem[]>([]);
  const selected = ref<TeachingClassItem>();
  const report = ref<ClassReport>();
  const termId = ref<string>();
  const keyword = ref("");
  const collegeId = ref<string>();
  const teacherKeyword = ref("");
  const riskOnly = ref(false);
  const page = ref(1);
  const total = ref(0);
  const courses = ref<CourseOverviewItem[]>([]);
  const selectedCourse = ref<CourseOverviewItem>();
  const courseReport = ref<CourseReport>();
  const courseTotal = ref(0);
  const coursePage = ref(1);
  const courseReportLoading = ref(false);
  const courseExporting = ref(false);
  const pageSize = 12;
  const loading = ref(false);
  const reportLoading = ref(false);
  const exporting = ref(false);
  const refreshDialog = ref<InstanceType<typeof GradeRefreshDialog>>();
  const historyMetric = ref<HistoryMetric>("average");
  const draftContent = reactive<Record<string, string>>({});
  const draftAnonymous = reactive<Record<string, boolean>>({});
  const discussionRevision = ref(0);
  const reportedCourseId = ref<string>();
  let classReportRequest = 0;
  let courseReportRequest = 0;

  const summary = computed(() => report.value?.summary);
  const commentCourseId = computed(() =>
    analysisMode.value === "courses"
      ? reportedCourseId.value
      : report.value?.courseId,
  );
  const commentCourseName = computed(() =>
    analysisMode.value === "courses"
      ? selectedCourse.value?.courseName
      : report.value?.courseName,
  );

  async function loadClasses(reset = false) {
    if (reset) page.value = 1;
    loading.value = true;
    try {
      const data = (
        await http.get("/grade-analytics/teaching-classes", {
          params: {
            academicTermId: termId.value,
            keyword: keyword.value.trim() || undefined,
            collegeId: collegeId.value,
            teacherKeyword: teacherKeyword.value.trim() || undefined,
            riskOnly: riskOnly.value || undefined,
            page: page.value,
            pageSize,
          },
        })
      ).data;
      classes.value = data.items;
      total.value = data.total;
      const retained = classes.value.find(
        (item) => item.gradeSheetId === selected.value?.gradeSheetId,
      );
      selected.value = retained ?? classes.value[0];
      if (selected.value) await loadReport(selected.value);
      else {
        report.value = undefined;
        classReportRequest++;
        reportLoading.value = false;
      }
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      loading.value = false;
    }
  }

  async function loadCourses(reset = false) {
    if (reset) coursePage.value = 1;
    loading.value = true;
    try {
      const data = (
        await http.get("/grade-analytics/courses", {
          params: {
            academicTermId: termId.value,
            keyword: keyword.value.trim() || undefined,
            collegeId: collegeId.value,
            riskOnly: riskOnly.value || undefined,
            page: coursePage.value,
            pageSize,
          },
        })
      ).data;
      courses.value = data.items;
      courseTotal.value = data.total;
      selectedCourse.value =
        courses.value.find(
          (item) => item.courseId === selectedCourse.value?.courseId,
        ) ?? courses.value[0];
      if (selectedCourse.value) await loadCourseReport(selectedCourse.value);
      else {
        courseReport.value = undefined;
        reportedCourseId.value = undefined;
        courseReportRequest++;
        courseReportLoading.value = false;
      }
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      loading.value = false;
    }
  }

  async function loadCourseReport(item = selectedCourse.value) {
    if (!item) return;
    if (reportedCourseId.value !== item.courseId) {
      reportedCourseId.value = undefined;
      courseReport.value = undefined;
    }
    selectedCourse.value = item;
    const request = ++courseReportRequest;
    courseReportLoading.value = true;
    try {
      const result = (
        await http.get<CourseReport>(`/grade-analytics/courses/${item.courseId}`, {
          params: { academicTermId: termId.value },
        })
      ).data;
      if (request !== courseReportRequest) return;
      courseReport.value = result;
      reportedCourseId.value = item.courseId;
      discussionRevision.value++;
    } catch (error) {
      if (request === courseReportRequest) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === courseReportRequest) courseReportLoading.value = false;
    }
  }

  async function exportCourseWordReport() {
    if (!selectedCourse.value) return;
    courseExporting.value = true;
    try {
      await downloadApiFile(
        `/grade-analytics/courses/${selectedCourse.value.courseId}/report.docx`,
        t("gradeAnalyticsScript.courseReport", {
          code: selectedCourse.value.courseCode,
        }),
        { params: { academicTermId: termId.value } },
      );
      ElMessage.success(
        t("gradeAnalyticsScript.courseWideGradeAnalysisWordReportExported"),
      );
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      courseExporting.value = false;
    }
  }

  async function switchAnalysisMode(mode: "classes" | "courses") {
    analysisMode.value = mode;
    if (mode === "courses") await loadCourses(true);
    else await loadClasses(true);
  }

  function reloadCurrent(reset = true) {
    if (analysisMode.value === "courses") return loadCourses(reset);
    return loadClasses(reset);
  }

  function resetFilters() {
    termId.value = defaultAcademicTermId(terms.value);
    collegeId.value = undefined;
    keyword.value = "";
    teacherKeyword.value = "";
    riskOnly.value = false;
    reloadCurrent(true);
  }

  async function loadReport(item = selected.value) {
    if (!item) return;
    if (selected.value?.gradeSheetId !== item.gradeSheetId) {
      report.value = undefined;
    }
    selected.value = item;
    const request = ++classReportRequest;
    reportLoading.value = true;
    try {
      const result = (
        await http.get<ClassReport>(`/grade-analytics/teaching-classes/${item.gradeSheetId}`)
      ).data;
      if (request !== classReportRequest) return;
      report.value = result;
      discussionRevision.value++;
    } catch (error) {
      if (request === classReportRequest) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === classReportRequest) reportLoading.value = false;
    }
  }

  async function refreshStatistics() {
    if (!selected.value) {
      await loadClasses();
      return;
    }
    reportLoading.value = true;
    try {
      await http.post(
        `/grade-analytics/teaching-classes/${selected.value.gradeSheetId}/refresh`,
      );
      ElMessage.success(t("gradeAnalyticsScript.statisticsRefreshSubmitted"));
      window.setTimeout(() => loadClasses(), 900);
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
      reportLoading.value = false;
    }
  }

  async function exportWordReport() {
    if (!selected.value) return;
    exporting.value = true;
    try {
      await downloadApiFile(
        `/grade-analytics/teaching-classes/${selected.value.gradeSheetId}/report.docx`,
        t("gradeAnalyticsScript.classReport", {
          code: selected.value.courseCode,
          task: selected.value.taskNumber,
        }),
      );
      ElMessage.success(t("gradeAnalyticsScript.gradeAnalysisReportExported"));
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      exporting.value = false;
    }
  }

  onMounted(async () => {
    try {
      const [termResponse, collegeResponse] = await Promise.all([
        http.get("/base-data/terms"),
        http.get("/base-data/colleges"),
      ]);
      terms.value = termResponse.data;
      colleges.value = collegeResponse.data;
      termId.value = defaultAcademicTermId(terms.value);
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
    await loadClasses(true);
  });

  return {
    t, terms, colleges, canManageSchedule, canViewCourseOverview, analysisMode, classes, selected,
    report, termId, keyword, collegeId, teacherKeyword, riskOnly, page, total, courses,
    selectedCourse, courseReport, courseTotal, coursePage, courseReportLoading, courseExporting,
    pageSize, loading, reportLoading, exporting, refreshDialog, historyMetric, draftContent,
    draftAnonymous, discussionRevision, summary, commentCourseId, commentCourseName, loadClasses,
    loadCourses, loadCourseReport, exportCourseWordReport, switchAnalysisMode, reloadCurrent,
    resetFilters, loadReport, refreshStatistics, exportWordReport,
  }
}
