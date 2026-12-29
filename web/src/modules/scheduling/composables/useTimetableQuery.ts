import { computed, onMounted, ref, watch } from "vue";
import { useRoute } from "vue-router";
import http, { apiErrorMessage } from "../../../api/http";
import { useAuthStore } from "../../../stores/auth";
import { defaultAcademicTermId } from "../../../utils/academicTerms";

export function useTimetableQuery() {
  const route = useRoute();
  const auth = useAuthStore();
  const isMine = computed(() => route.meta.mine === true);
  const isPublic = computed(() => route.meta.public === true);
  const isTeacherView = computed(() => route.meta.teacherView === true);
  const isTeacher = computed(
    () =>
      auth.user?.roles.includes("Teacher") &&
      !auth.user?.roles.some((role) =>
        ["SuperAdmin", "AcademicAdmin", "CollegeAdmin"].includes(role),
      ),
  );
  const teacherIdParam = computed(
    () => route.params.teacherId as string | undefined,
  );
  const isManager = computed(
    () =>
      !isMine.value &&
      !isPublic.value &&
      !isTeacherView.value &&
      (auth.user?.roles.some((role) =>
        ["SuperAdmin", "AcademicAdmin", "CollegeAdmin", "Leader"].includes(role),
      ) ??
        false),
  );
  const loading = ref(false);
  const publicOptionsLoaded = ref(false);
  const terms = ref<any[]>([]);
  const colleges = ref<any[]>([]);
  const majors = ref<any[]>([]);
  const classes = ref<any[]>([]);
  const teachers = ref<any[]>([]);
  const campuses = ref<any[]>([]);
  const buildings = ref<any[]>([]);
  const classrooms = ref<any[]>([]);
  const plans = ref<any[]>([]);
  const termId = ref("");
  const planId = ref("");
  const resourceType = ref<"Class" | "Teacher" | "Classroom">("Class");
  const grade = ref<number | undefined>();
  const collegeId = ref("");
  const majorId = ref("");
  const classId = ref("");
  const teacherId = ref("");
  const campusId = ref("");
  const buildingId = ref("");
  const classroomId = ref("");
  const timetable = ref<any | null>(null);
  const moodleCourses = ref<Array<{ id: string; taskNumber: string; taskName: string; courseName: string; moodleCourseUrl: string }>>([]);
  const moodleCoursesLoading = ref(false);
  let moodleRequest = 0;
  const isStudentMine = computed(() => isMine.value && (auth.user?.roles.includes("Student") ?? false));

  watch([termId, isStudentMine], async ([term, enabled]) => {
    const request = ++moodleRequest;
    moodleCourses.value = [];
    if (!term || !enabled) { moodleCoursesLoading.value = false; return; }
    moodleCoursesLoading.value = true;
    try {
      const result = await http.get('/course-selections/my-moodle-courses', { params: { academicTermId: term } });
      if (request === moodleRequest) moodleCourses.value = result.data;
    } catch (error) {
      if (request === moodleRequest) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === moodleRequest) moodleCoursesLoading.value = false;
    }
  }, { immediate: true });
  const grades = computed(() =>
    [...new Set(classes.value.map((item) => item.grade))].sort((a, b) => b - a),
  );
  const filteredMajors = computed(() =>
    majors.value.filter(
      (item) => !collegeId.value || item.collegeId === collegeId.value,
    ),
  );
  const filteredClasses = computed(() =>
    classes.value.filter(
      (item) =>
        (!grade.value || item.grade === grade.value) &&
        (!collegeId.value || item.collegeId === collegeId.value) &&
        (!majorId.value || item.majorId === majorId.value),
    ),
  );
  const filteredTeachers = computed(() =>
    teachers.value.filter(
      (item) => !collegeId.value || item.collegeId === collegeId.value,
    ),
  );
  const filteredBuildings = computed(() =>
    buildings.value.filter(
      (item) => !campusId.value || item.campusId === campusId.value,
    ),
  );
  const filteredClassrooms = computed(() =>
    classrooms.value.filter(
      (item) =>
        (!campusId.value || item.campusId === campusId.value) &&
        (!buildingId.value || item.buildingId === buildingId.value),
    ),
  );
  const selectedResourceId = computed(() => {
    if (resourceType.value === "Teacher") return teacherId.value;
    if (resourceType.value === "Classroom") return classroomId.value;
    return classId.value;
  });
  const batchResources = computed(() => {
    if (resourceType.value === "Teacher") return filteredTeachers.value;
    if (resourceType.value === "Classroom") return filteredClassrooms.value;
    return filteredClasses.value;
  });
  function setClassFilters(item: any) {
    if (!item) return;
    grade.value = item.grade;
    collegeId.value = item.collegeId;
    majorId.value = item.majorId;
  }

  async function loadPublicOptions() {
    const { data } = await http.get("/timetables/options");
    terms.value = data.terms;
    colleges.value = data.colleges;
    majors.value = data.majors;
    classes.value = data.classes;
    termId.value =
      defaultAcademicTermId(data.terms) ??
      data.terms.find((item: any) => item.hasPublishedTimetable)?.id ??
      "";
    const studentClassId = auth.user?.roles.includes("Student")
      ? (await http.get("/timetables/my-class")).data.administrativeClassId
      : undefined;
    const initialClass =
      data.classes.find((item: any) => item.id === studentClassId) ??
      data.classes.find((item: any) => item.hasPublishedTimetable) ??
      data.classes[0];
    classId.value = initialClass?.id ?? "";
    setClassFilters(initialClass);
  }

  async function loadManagementOptions(term: string, signal: AbortSignal) {
    const { data } = await http.get("/timetables/management/options", {
      params: { academicTermId: term }, signal,
    });
    if (signal.aborted) return;
    plans.value = data.plans;
    colleges.value = data.colleges;
    majors.value = data.majors;
    classes.value = data.classes;
    teachers.value = data.teachers;
    campuses.value = data.campuses;
    buildings.value = data.buildings;
    classrooms.value = data.classrooms;
    if (!data.plans.some((item: any) => item.id === planId.value)) {
      planId.value =
        data.plans.find((item: any) => item.status === "Published")?.id ??
        data.plans[0]?.id ??
        "";
    }
    if (!data.classes.some((item: any) => item.id === classId.value)) {
      classId.value = data.classes[0]?.id ?? "";
      setClassFilters(data.classes[0]);
    }
    if (!data.teachers.some((item: any) => item.id === teacherId.value)) {
      teacherId.value = data.teachers[0]?.id ?? "";
    }
    if (!data.classrooms.some((item: any) => item.id === classroomId.value)) {
      classroomId.value = data.classrooms[0]?.id ?? "";
    }
  }

  function onGradeChanged() {
    classId.value = "";
  }

  function onCollegeChanged() {
    majorId.value = "";
    classId.value = "";
    teacherId.value = "";
  }

  function onMajorChanged() {
    classId.value = "";
  }

  function onCampusChanged() {
    buildingId.value = "";
    classroomId.value = "";
  }

  function onBuildingChanged() {
    classroomId.value = "";
  }

  function onResourceTypeChanged() {
    collegeId.value = "";
    majorId.value = "";
    grade.value = undefined;
    campusId.value = "";
    buildingId.value = "";
    if (resourceType.value === "Class") {
      classId.value = classes.value[0]?.id ?? "";
      setClassFilters(classes.value[0]);
    } else if (resourceType.value === "Teacher") {
      teacherId.value = teachers.value[0]?.id ?? "";
    } else {
      classroomId.value = classrooms.value[0]?.id ?? "";
    }
  }


  const initialized = ref(false);
  const readyTerm = ref("");
  const optionsLoading = ref(false);

  onMounted(async () => {
    try {
      if (isTeacherView.value) {
        const { data } = await http.get("/timetables/options");
        terms.value = data.terms;
        termId.value = defaultAcademicTermId(data.terms) ?? "";
      } else {
        await loadPublicOptions();
        publicOptionsLoaded.value = true;
      }
      initialized.value = true;
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  });

  // Publish one consistent set of resource and plan defaults before querying.
  watch([initialized, termId, isManager], async ([started, term, manager], _, onCleanup) => {
    readyTerm.value = "";
    optionsLoading.value = false;
    if (!started || !term) return;
    if (!manager) {
      readyTerm.value = term;
      return;
    }
    const controller = new AbortController();
    onCleanup(() => controller.abort());
    optionsLoading.value = true;
    plans.value = [];
    planId.value = "";
    try {
      await loadManagementOptions(term, controller.signal);
      if (!controller.signal.aborted) readyTerm.value = term;
    } catch (error) {
      if (!controller.signal.aborted) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (!controller.signal.aborted) optionsLoading.value = false;
    }
  });

  const resourcesReady = computed(() => Boolean(readyTerm.value) && readyTerm.value === termId.value);

  const query = computed(() => {
    const academicTermId = termId.value;
    if (!resourcesReady.value) return null;
    const params = { academicTermId };
    if (isMine.value) return { url: "/timetables/mine", params };
    if (isTeacherView.value) {
      return teacherIdParam.value
        ? { url: `/timetables/teachers/${teacherIdParam.value}`, params }
        : null;
    }
    const resourceId = selectedResourceId.value;
    if (!resourceId) return null;
    if (!isManager.value) return { url: `/timetables/classes/${resourceId}`, params };
    return {
      url: "/timetables/management/query",
      params: { academicTermId, resourceId, resourceType: resourceType.value, schedulePlanId: planId.value || undefined },
    };
  });

  watch(query, async (request, _, onCleanup) => {
    timetable.value = null;
    loading.value = Boolean(request);
    if (!request) return;
    const controller = new AbortController();
    const { signal } = controller;
    onCleanup(() => controller.abort());
    try {
      const { data } = await http.get(request.url, { params: request.params, signal });
      if (!signal.aborted) timetable.value = data;
    } catch (error) {
      if (!signal.aborted) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (!signal.aborted) loading.value = false;
    }
  });

  return {
    isMine, isPublic, isTeacherView, isTeacher,
    teacherIdParam, isManager, publicOptionsLoaded, terms, colleges,
    campuses, plans, termId,
    planId, resourceType, grade, collegeId, majorId,
    classId, teacherId, campusId, buildingId, classroomId,
    timetable, moodleCourses, moodleCoursesLoading, isStudentMine, grades,
    filteredMajors, filteredClasses, filteredTeachers, filteredBuildings, filteredClassrooms,
    selectedResourceId, batchResources, onGradeChanged, onCollegeChanged, onMajorChanged,
    onCampusChanged, onBuildingChanged, onResourceTypeChanged, resourcesReady,
    loading: computed(() => optionsLoading.value || loading.value),
  };
}
