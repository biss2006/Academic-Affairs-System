import CurriculumPlanDialogs from "../components/CurriculumPlanDialogs.vue"
import CurriculumModuleDialogs from "../components/CurriculumModuleDialogs.vue"
import { useI18n } from "vue-i18n"
import CourseGroupDialog from "../components/CourseGroupDialog.vue"
import type { CourseGroup } from "../types/courseGroups"
import { useCursorPaging } from "../../../composables/useCursorPaging"
import { computed, onMounted, reactive, ref } from "vue"
import http, { apiErrorMessage } from "../../../api/http"
import { useAuthStore } from "../../../stores/auth"

export function useCurriculumPage() {
  const { t } = useI18n();

  const auth = useAuthStore();
  const loading = ref(false);
  const detailLoading = ref(false);
  const plans = ref<any[]>([]);
  const total = ref(0);
  const selected = ref<any | null>(null);
  const colleges = ref<any[]>([]);
  const majors = ref<any[]>([]);
  const grades = ref<number[]>([]);
  const courses = ref<any[]>([]);
  const courseGroups = ref<CourseGroup[]>([]);
  const planEditor = ref<InstanceType<typeof CurriculumPlanDialogs>>();
  const moduleEditor = ref<InstanceType<typeof CurriculumModuleDialogs>>();
  const groupEditor = ref<InstanceType<typeof CourseGroupDialog>>();
  const detailView = ref<"structure" | "semester">("structure");
  const query = reactive({
    page: 1,
    pageSize: 20,
    keyword: "",
    collegeId: undefined as string | undefined,
    majorId: undefined as string | undefined,
    effectiveGrade: undefined as number | undefined,
    status: undefined as string | undefined,
  });
  const { cursors, nextCursor, hasMore, nextPage, previousPage, resetCursor } =
    useCursorPaging(query, loading, () => loadPlans(false));

  const statusLabels = computed<Record<string, string>>(() => ({
    Draft: t("curriculumScript.draft"),
    Published: t("curriculumScript.published"),
    Archived: t("curriculumScript.archived"),
  }));
  const courseTypeLabels = computed<Record<string, string>>(() => ({
    Required: t("curriculumScript.required"),
    Elective: t("curriculumScript.groupElective"),
  }));
  const isCollegeAdmin = computed(
    () => auth.user?.roles.includes("CollegeAdmin") ?? false,
  );
  const canManageCourseGroups = computed(
    () =>
      auth.user?.roles.some(
        (role) => role === "SuperAdmin" || role === "AcademicAdmin",
      ) ?? false,
  );
  const filteredMajors = computed(() =>
    query.collegeId
      ? majors.value.filter((item) => item.collegeId === query.collegeId)
      : majors.value,
  );
  const availableGrades = computed(() =>
    [
      ...new Set([
        ...grades.value,
        ...plans.value.map((item) => Number(item.effectiveGrade)),
      ]),
    ].sort((first, second) => second - first),
  );
  const maintenanceScope = computed(() =>
    isCollegeAdmin.value
      ? (colleges.value[0]?.name ?? t("curriculumScript.college"))
      : t("curriculumScript.allColleges"),
  );
  const isDraft = computed(() => selected.value?.status === "Draft");
  const isPublished = computed(() => selected.value?.status === "Published");
  const canEdit = computed(() => isDraft.value || isPublished.value);
  const configuredCredits = computed(
    () =>
      selected.value?.modules.reduce(
        (sum: number, module: any) => sum + Number(module.requiredCredits),
        0,
      ) ?? 0,
  );
  const semesterGroups = computed(() => {
    if (!selected.value) return [];

    const courses = selected.value.modules.flatMap((module: any) =>
      module.courses.map((course: any) => ({
        ...course,
        moduleCode: module.code,
        moduleName: module.name,
      })),
    );
    const semesterCount = Number(selected.value.schoolingYears) * 2;

    return Array.from({ length: semesterCount }, (_, index) => {
      const semester = index + 1;
      const items = courses
        .filter((course: any) => Number(course.recommendedSemester) === semester)
        .sort(
          (first: any, second: any) =>
            first.moduleCode.localeCompare(second.moduleCode) ||
            first.courseCode.localeCompare(second.courseCode),
        );
      return {
        semester,
        courses: items,
        credits: items.reduce(
          (sum: number, course: any) => sum + Number(course.credits),
          0,
        ),
        totalHours: items.reduce(
          (sum: number, course: any) => sum + Number(course.totalHours),
          0,
        ),
      };
    });
  });

  async function loadPlans(keepSelection = true) {
    loading.value = true;
    try {
      const { data } = await http.get("/curriculum-plans", {
        params: {
          ...query,
          page: undefined,
          cursor: cursors.value.at(-1),
          keyword: query.keyword || undefined,
        },
      });
      plans.value = data.items;
      total.value = data.total;
      hasMore.value = data.hasMore;
      nextCursor.value = data.nextCursor;
      const targetId =
        keepSelection && selected.value ? selected.value.id : plans.value[0]?.id;
      if (targetId && plans.value.some((item) => item.id === targetId)) {
        await loadDetail(targetId);
      } else {
        selected.value = null;
      }
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      loading.value = false;
    }
  }

  async function loadDetail(id: string) {
    detailLoading.value = true;
    try {
      selected.value = (await http.get(`/curriculum-plans/${id}`)).data;
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      detailLoading.value = false;
    }
  }

  async function loadCourseGroups() {
    try {
      courseGroups.value = (await http.get("/course-groups")).data;
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  function resetFilters() {
    Object.assign(query, {
      page: 1,
      keyword: "",
      collegeId: isCollegeAdmin.value ? auth.user?.collegeId : undefined,
      majorId: undefined,
      effectiveGrade: undefined,
      status: undefined,
    });
    resetCursor();
    loadPlans(false);
  }

  function changeCollege() {
    if (
      query.majorId &&
      !filteredMajors.value.some((item) => item.id === query.majorId)
    ) {
      query.majorId = undefined;
    }
  }

  async function confirmPublishedChange(action: string, published = isPublished.value) {
    if (!published) return true;
    try {
      await ElMessageBox.confirm(
        t("curriculumScript.publishedChange", { action }),
        t("curriculumScript.editPublishedCurriculum"),
        {
          type: "warning",
          confirmButtonText: t("curriculumScript.confirmChanges"),
          cancelButtonText: t("curriculumScript.cancel"),
        },
      );
      return true;
    } catch {
      return false;
    }
  }

  async function publishPlan() {
    try {
      await ElMessageBox.confirm(
        t(
          "curriculumScript.publishingMakesThisVersionVisibleToStudentsAndTheBasisForGraduationReviewAndArchivesEarlierVersionsForTheSameMajorAndYearCoursesCanStillBeChangedButTheMajorYearAndVersionCannotPublish",
        ),
        t("curriculumScript.publishCurriculum"),
        {
          type: "warning",
          confirmButtonText: t("curriculumScript.confirmPublication"),
          cancelButtonText: t("curriculumScript.cancel"),
        },
      );
      await http.post(`/curriculum-plans/${selected.value.id}/publish`);
      ElMessage.success(t("curriculumScript.publishedSuccess"));
      await loadPlans();
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function deletePlan() {
    try {
      await ElMessageBox.confirm(
        t("curriculumScript.deleteThisDraftAndAllItsCourseSettings"),
        t("curriculumScript.deleteDraft"),
        {
          type: "warning",
          confirmButtonText: t("curriculumScript.delete"),
          cancelButtonText: t("curriculumScript.cancel"),
        },
      );
      await http.delete(`/curriculum-plans/${selected.value.id}`);
      ElMessage.success(t("curriculumScript.draftDeleted"));
      await loadPlans(false);
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function deleteModule(module: any) {
    try {
      const impact = isPublished.value
        ? t(
            "curriculumScript.deletionImmediatelyAffectsStudentViewsAndGraduationReview",
          )
        : "";
      await ElMessageBox.confirm(
        t("curriculumScript.deleteModule", { name: module.name, impact }),
        t("curriculumScript.deleteCourseModule"),
        {
          type: "warning",
        },
      );
      await http.delete(
        `/curriculum-plans/${selected.value.id}/modules/${module.id}`,
      );
      await loadDetail(selected.value.id);
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function deleteCourse(moduleId: string, item: any) {
    try {
      const impact = isPublished.value
        ? t(
            "curriculumScript.removalImmediatelyAffectsStudentViewsAndGraduationReview",
          )
        : "";
      await ElMessageBox.confirm(
        t("curriculumScript.removeCourse", { name: item.courseName, impact }),
        t("curriculumScript.removeCourse2"),
        {
          type: "warning",
        },
      );
      await http.delete(
        `/curriculum-plans/${selected.value.id}/modules/${moduleId}/courses/${item.id}`,
      );
      await loadDetail(selected.value.id);
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  onMounted(async () => {
    const [optionRes, courseRes] = await Promise.all([
      http.get("/curriculum-plans/filter-options"),
      http.get("/curriculum-plans/course-options"),
      loadCourseGroups(),
    ]);
    colleges.value = optionRes.data.colleges;
    majors.value = optionRes.data.majors;
    grades.value = optionRes.data.grades;
    courses.value = courseRes.data;
    if (isCollegeAdmin.value && auth.user?.collegeId) {
      query.collegeId = auth.user.collegeId;
    }
    await loadPlans(false);
  });

  const curriculumFilters = {
    t, colleges, query, resetCursor, statusLabels, isCollegeAdmin, filteredMajors, availableGrades,
    loadPlans, resetFilters, changeCollege,
  }

  return {
    t, loading, detailLoading, plans, total, selected, majors, courses, courseGroups, planEditor,
    moduleEditor, groupEditor, detailView, query, cursors, hasMore, nextPage, previousPage,
    statusLabels, courseTypeLabels, isCollegeAdmin, canManageCourseGroups, maintenanceScope, isDraft,
    isPublished, canEdit, configuredCredits, semesterGroups, loadPlans, loadDetail, loadCourseGroups,
    confirmPublishedChange, publishPlan, deletePlan, deleteModule, deleteCourse, curriculumFilters,
  }
}
