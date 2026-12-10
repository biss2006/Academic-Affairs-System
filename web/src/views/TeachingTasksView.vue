<script setup lang="ts">
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, reactive, ref } from "vue";
import { Plus, Refresh, Search } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../api/http";
import { downloadApiFile } from "../api/excel";
import { useAuthStore } from "../stores/auth";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from "../utils/academicTerms";

const auth = useAuthStore();
const isSuperAdmin = computed(
  () => auth.user?.roles.includes("SuperAdmin") ?? false,
);
const isAcademicAdmin = computed(
  () => auth.user?.roles.includes("AcademicAdmin") ?? false,
);
const isCollegeAdmin = computed(
  () => auth.user?.roles.includes("CollegeAdmin") ?? false,
);
const canGeneratePublic = computed(
  () => isSuperAdmin.value || isAcademicAdmin.value,
);
const loading = ref(false);
const rows = ref<any[]>([]);
const total = ref(0);
const cursors = ref<string[]>([]);
const nextCursor = ref<string>();
const hasMore = ref(false);
const dialogVisible = ref(false);
const moodleDialog = ref(false);
const moodleCategoryDialog = ref(false);
const moodleCategoryMappings = ref<any[]>([]);
const moodleCategoryForm = reactive<{ collegeId: string; academicTermId: string; moodleCategoryId: number | undefined }>({ collegeId: '', academicTermId: '', moodleCategoryId: undefined });
const moodleCategorySaving = ref(false);
const moodleLinkBatchDialog = ref(false);
const moodleLinkBatchForm = reactive({ academicTermId: '', courseId: '', url: '' });
const moodleLinkBatchSaving = ref(false);
const moodleCourseExportDialog = ref(false);
const moodleCourseExportLoading = ref(false);
const moodleCourseExportForm = reactive({ academicTermId: '', courseId: '', courseShortName: '', includeTeachers: false, teacherRole: 'teacher' });

function openMoodleCourseExport() {
  Object.assign(moodleCourseExportForm, { academicTermId: query.academicTermId ?? '', courseId: '', courseShortName: '', includeTeachers: false, teacherRole: 'teacher' });
  moodleCourseExportDialog.value = true;
}
async function exportMoodleCourseRoster() {
  const { academicTermId, courseId, courseShortName, includeTeachers, teacherRole } = moodleCourseExportForm;
  if (!academicTermId || !courseId || !courseShortName.trim() || (includeTeachers && !teacherRole.trim())) {
    ElMessage.warning(t('moodle.courseExportRequired')); return;
  }
  moodleCourseExportLoading.value = true;
  try {
    await downloadApiFile(`/course-selections/courses/${courseId}/roster/moodle.csv`, 'moodle-course-roster.csv', { params: { academicTermId, courseShortName: courseShortName.trim(), includeTeachers, teacherRole: teacherRole.trim() } });
    moodleCourseExportDialog.value = false;
  } catch (error) { ElMessage.error(apiErrorMessage(error)); }
  finally { moodleCourseExportLoading.value = false; }
}

function openMoodleLinkBatch() {
  Object.assign(moodleLinkBatchForm, { academicTermId: query.academicTermId ?? '', courseId: '', url: '' });
  moodleLinkBatchDialog.value = true;
}
async function bindMoodleCourseBatch() {
  const { academicTermId, courseId, url } = moodleLinkBatchForm;
  if (!academicTermId || !courseId || !url.trim()) { ElMessage.warning(t('moodle.batchLinkRequired')); return; }
  moodleLinkBatchSaving.value = true;
  try {
    const { data } = await http.get('/teaching-tasks/moodle-course/batch-preview', { params: { academicTermId, courseId } });
    if (!data.eligible) { ElMessage.info(t('moodle.batchLinkNone', { total: data.total, skipped: data.skipped })); return; }
    const course = manageableCourses.value.find(item => item.id === courseId);
    const term = terms.value.find(item => item.id === academicTermId);
    await ElMessageBox.confirm(t('moodle.batchLinkConfirm', { course: course?.name ?? '', term: term ? academicTermLabel(term) : '', url: url.trim(), total: data.total, count: data.eligible, skipped: data.skipped }), t('moodle.batchLink'), { type: 'warning' });
    const result = await http.put('/teaching-tasks/moodle-course/batch', { academicTermId, courseId, url });
    ElMessage.success(t('moodle.batchLinkDone', { count: result.data.updated }));
    moodleLinkBatchDialog.value = false;
    await load();
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)); }
  finally { moodleLinkBatchSaving.value = false; }
}

async function loadMoodleCategories() {
  try { moodleCategoryMappings.value = (await http.get('/moodle-courses/category-mappings')).data; }
  catch (error) { ElMessage.error(apiErrorMessage(error)); }
}
async function openMoodleCategories() {
  moodleCategoryDialog.value = true;
  moodleCategoryForm.academicTermId = query.academicTermId ?? '';
  await loadMoodleCategories();
}
async function saveMoodleCategory() {
  if (!moodleCategoryForm.collegeId || !moodleCategoryForm.academicTermId || !moodleCategoryForm.moodleCategoryId) {
    ElMessage.warning(t('moodle.categoryRequired')); return;
  }
  moodleCategorySaving.value = true;
  try {
    await http.put('/moodle-courses/category-mappings', moodleCategoryForm);
    ElMessage.success(t('moodle.saved'));
    await loadMoodleCategories();
  } catch (error) { ElMessage.error(apiErrorMessage(error)); }
  finally { moodleCategorySaving.value = false; }
}
async function deleteMoodleCategory(row: any) {
  try {
    await ElMessageBox.confirm(t('moodle.categoryDeleteConfirm'), t('moodle.categoryMapping'), { type: 'warning' });
    await http.delete(`/moodle-courses/category-mappings/${row.id}`);
    await loadMoodleCategories();
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)); }
}
const moodleSaving = ref(false);
const moodleAvailable = ref(false);
const moodleTeacherSync = ref(false);
const moodleStudentSync = ref(false);
const moodleTask = ref<any>(null);
const moodleUrl = ref("");
const generationDialog = ref(false);
const generating = ref(false);
const editingId = ref("");
const selectedRows = ref<any[]>([]);
const terms = ref<any[]>([]);
const courses = ref<any[]>([]);
const classes = ref<any[]>([]);
const majors = ref<any[]>([]);
const query = reactive({
  page: 1,
  pageSize: 20,
  keyword: "",
  academicTermId: undefined as string | undefined,
  collegeId: undefined as string | undefined,
  status: undefined as string | undefined,
  teacherKeyword: "",
  classKeyword: "",
});
const form = reactive<Record<string, any>>({});
const generationForm = reactive<Record<string, any>>({});
const manualCourseFilters = reactive({
  keyword: "",
  collegeId: undefined as string | undefined,
  nature: undefined as string | undefined,
});
const manualClassFilters = reactive({
  keyword: "",
  collegeId: undefined as string | undefined,
  majorId: undefined as string | undefined,
  grade: undefined as number | undefined,
});
const generationCourseFilters = reactive({
  keyword: "",
  collegeId: undefined as string | undefined,
});
const generationClassFilters = reactive({
  keyword: "",
  collegeId: undefined as string | undefined,
  majorId: undefined as string | undefined,
  grade: undefined as number | undefined,
});
const eligibleTeachers = ref<any[]>([]);
const manualEligibleTeachers = ref<any[]>([]);
const statusLabels = computed<Record<string, string>>(() => ({
  Draft: t("teachingTasksScript.draft"),
  Published: t("teachingTasksScript.published"),
  Closed: t("teachingTasksScript.archived"),
}));
const courseNatureLabels = computed<Record<string, string>>(() => ({
  GeneralRequired: t("teachingTasksScript.generalRequired"),
  GeneralElective: t("teachingTasksScript.generalElective"),
  MajorRequired: t("teachingTasksScript.majorRequired"),
  MajorElective: t("teachingTasksScript.majorElective"),
  Practice: t("teachingTasksScript.practicalCourse"),
}));
const availableClasses = computed(() => {
  const enabled = classes.value.filter((item) => item.isEnabled);
  if (!auth.user?.roles.includes("CollegeAdmin") || !auth.user.collegeId)
    return enabled;
  const ids = new Set(
    majors.value
      .filter((item) => item.collegeId === auth.user!.collegeId)
      .map((item) => item.id),
  );
  return enabled.filter((item) => ids.has(item.majorId));
});
const selectedCourse = computed(() =>
  courses.value.find((item) => item.id === form.courseId),
);
const regularScheduleHours = (course: any) =>
  Math.max(
    0,
    Number(course?.totalHours ?? 0) - Number(course?.practiceHours ?? 0),
  );
const targetCourseHours = (course: any) => Number(course?.totalHours ?? 0);
const selectedCourseTargetHours = computed(() =>
  targetCourseHours(selectedCourse.value),
);
const plannedHours = computed(() =>
  form.startWeek &&
  form.endWeek &&
  form.weeklyHours &&
  form.endWeek >= form.startWeek
    ? (form.endWeek - form.startWeek + 1) * form.weeklyHours
    : 0,
);
const hoursMatch = computed(
  () =>
    !selectedCourse.value ||
    plannedHours.value === selectedCourseTargetHours.value,
);
const assignableTeachers = computed(() =>
  manualEligibleTeachers.value.map((item) => ({
    id: item.teacherId,
    teacherNumber: item.teacherNumber,
    name: item.name,
    title: item.title,
    collegeName: item.collegeName,
  })),
);
const selectedTeachers = computed(() =>
  assignableTeachers.value.filter((item) => form.teacherIds?.includes(item.id)),
);
const publicCourses = computed(() =>
  courses.value.filter((item) =>
    ["GeneralRequired", "GeneralElective"].includes(item.nature),
  ),
);
const selectedGenerationCourse = computed(() =>
  publicCourses.value.find((item) => item.id === generationForm.courseId),
);
const generationPlannedHours = computed(() =>
  generationForm.startWeek &&
  generationForm.endWeek &&
  generationForm.weeklyHours &&
  generationForm.endWeek >= generationForm.startWeek
    ? (generationForm.endWeek - generationForm.startWeek + 1) *
      generationForm.weeklyHours
    : 0,
);
const generationHoursMatch = computed(
  () =>
    !selectedGenerationCourse.value ||
    generationPlannedHours.value ===
      Number(selectedGenerationCourse.value?.totalHours ?? 0),
);
const manageableCourses = computed(() => {
  if (isSuperAdmin.value) return courses.value;
  return courses.value.filter((item) => {
    const isPublic = ["GeneralRequired", "GeneralElective"].includes(
      item.nature,
    );
    return (
      (isAcademicAdmin.value && isPublic) ||
      (isCollegeAdmin.value &&
        item.collegeId === auth.user?.collegeId &&
        ["MajorRequired", "MajorElective", "Practice"].includes(item.nature))
    );
  });
});
const courseColleges = computed(() => {
  const result = new Map<string, string>();
  courses.value.forEach((item) => result.set(item.collegeId, item.collegeName));
  return [...result]
    .map(([id, name]) => ({ id, name }))
    .sort((a, b) => a.name.localeCompare(b.name, "zh-CN"));
});
const classColleges = computed(() => {
  const result = new Map<string, string>();
  majors.value.forEach((item) => result.set(item.collegeId, item.collegeName));
  return [...result]
    .map(([id, name]) => ({ id, name }))
    .sort((a, b) => a.name.localeCompare(b.name, "zh-CN"));
});
const majorById = computed(
  () => new Map(majors.value.map((item) => [item.id, item])),
);
const classGrades = computed(() =>
  [...new Set(availableClasses.value.map((item) => item.grade))].sort(
    (a, b) => b - a,
  ),
);
const manualClassMajors = computed(() =>
  filteredMajors(manualClassFilters.collegeId),
);
const generationClassMajors = computed(() =>
  filteredMajors(generationClassFilters.collegeId),
);
const filteredManageableCourses = computed(() =>
  manageableCourses.value.filter((item) =>
    courseMatches(item, manualCourseFilters),
  ),
);
const filteredPublicCourses = computed(() =>
  publicCourses.value.filter((item) =>
    courseMatches(item, generationCourseFilters),
  ),
);
const filteredManualClasses = computed(() =>
  availableClasses.value.filter((item) =>
    classMatches(item, manualClassFilters),
  ),
);
const filteredGenerationClasses = computed(() =>
  availableClasses.value.filter((item) =>
    classMatches(item, generationClassFilters),
  ),
);
const selectedDraftRows = computed(() =>
  selectedRows.value.filter((item) => item.status === "Draft"),
);
const selectedPublishedRows = computed(() =>
  selectedRows.value.filter((item) => item.status === "Published"),
);
const moodleBatchLoading = ref(false);
const moodleBatchTargets = computed(() => selectedPublishedRows.value.filter((item) => !item.moodleCourseUrl && canManageRow(item)));
const moodleStudentTargets = computed(() => selectedPublishedRows.value.filter((item) => item.moodleCourseUrl && canManageRow(item)));

async function syncMoodleStudentsBatch() {
  try {
    if (!(await http.get('/moodle-courses/availability')).data.studentSync) { ElMessage.error(t('moodle.unavailable')); return; }
    const targets = [...moodleStudentTargets.value];
    await ElMessageBox.confirm(t('moodle.studentsBatchConfirm', { count: targets.length }), t('moodle.studentsBatch'), { type: 'warning' });
    moodleBatchLoading.value = true;
    const failures: string[] = [];
    for (const task of targets) {
      try { await http.post(`/moodle-courses/teaching-tasks/${task.id}/students`); }
      catch (error) { failures.push(`${task.taskNumber}: ${apiErrorMessage(error)}`); }
    }
    await ElMessageBox.alert(failures.length ? failures.join('\n') : t('moodle.studentsBatchDone', { count: targets.length }), t('moodle.batchResult'));
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error));
  } finally { moodleBatchLoading.value = false; }
}

async function createMoodleBatch() {
  try {
    const availability = await http.get('/moodle-courses/availability');
    if (!availability.data.available) { ElMessage.error(t('moodle.unavailable')); return; }
    await ElMessageBox.confirm(t('moodle.batchConfirm', { count: moodleBatchTargets.value.length }), t('moodle.batchCreate'), { type: 'warning' });
    moodleBatchLoading.value = true;
    const failures: string[] = [];
    const targets = [...moodleBatchTargets.value];
    for (const task of targets) {
      try { await http.post(`/moodle-courses/teaching-tasks/${task.id}`); }
      catch (error) { failures.push(`${task.taskNumber}: ${apiErrorMessage(error)}`); }
    }
    await load();
    await ElMessageBox.alert(failures.length ? failures.join('\n') : t('moodle.batchSuccess', { count: targets.length }), t('moodle.batchResult'), { customClass: 'moodle-batch-result' });
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error));
  } finally { moodleBatchLoading.value = false; }
}
const selectedClosedRows = computed(() =>
  selectedRows.value.filter((item) => item.status === "Closed"),
);
const responsibilityText = computed(() => {
  if (isSuperAdmin.value)
    return t(
      "teachingTasksScript.superAdministratorsCanManageAllTeachingTasksAndCorrectIssuesAcrossLevels",
    );
  if (isAcademicAdmin.value && isCollegeAdmin.value) {
    return t(
      "teachingTasksScript.thisCombinedRoleManagesUniversityWideGeneralCoursesAndItsCollegeSMajorAndPracticalCourses",
    );
  }
  if (isCollegeAdmin.value)
    return t(
      "teachingTasksScript.theCollegeManagesTeachingTasksForItsMajorAndPracticalCourses",
    );
  return t(
    "teachingTasksScript.universityAcademicAdministrationManagesGeneralCoursesCollegesManageTheirMajorCourses",
  );
});
const generationGroupCount = computed(() =>
  Math.ceil(
    (generationForm.classIds?.length ?? 0) /
      (generationForm.classesPerTask || 1),
  ),
);

function canManageRow(row: any) {
  if (isSuperAdmin.value) return true;
  const isPublic = ["GeneralRequired", "GeneralElective"].includes(
    row.courseNature,
  );
  return (
    (isAcademicAdmin.value && isPublic) || (isCollegeAdmin.value && !isPublic)
  );
}

async function editMoodle(row: any) {
  moodleTask.value = row;
  moodleUrl.value = row.moodleCourseUrl ?? "";
  moodleDialog.value = true;
  moodleAvailable.value = false;
  moodleTeacherSync.value = false;
  moodleStudentSync.value = false;
  try {
    const settings = (await http.get('/moodle-courses/availability')).data;
    moodleAvailable.value = settings.available;
    moodleTeacherSync.value = settings.teacherSync;
    moodleStudentSync.value = settings.studentSync;
  } catch { /* Manual linking remains available. */ }
}

async function syncMoodleStudents() {
  try {
    await ElMessageBox.confirm(t('moodle.studentsConfirm'), t('moodle.students'), { type: 'warning' });
    moodleSaving.value = true;
    const result = await http.post(`/moodle-courses/teaching-tasks/${moodleTask.value.id}/students`);
    ElMessage.success(t('moodle.studentsDone', { count: result.data.count }));
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error));
  } finally { moodleSaving.value = false; }
}

async function syncMoodleTeachers() {
  try {
    await ElMessageBox.confirm(t('moodle.syncConfirm'), t('moodle.syncTeachers'), { type: 'warning' });
    moodleSaving.value = true;
    await http.post(`/moodle-courses/teaching-tasks/${moodleTask.value.id}/teachers`);
    ElMessage.success(t('moodle.syncSuccess'));
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error));
  } finally { moodleSaving.value = false; }
}

async function createMoodle() {
  try {
    await ElMessageBox.confirm(t('moodle.createConfirm'), t('moodle.create'), { type: 'warning' });
    moodleSaving.value = true;
    await http.post(`/moodle-courses/teaching-tasks/${moodleTask.value.id}`);
    moodleDialog.value = false;
    ElMessage.success(t('moodle.created'));
    await load();
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error));
  } finally {
    moodleSaving.value = false;
  }
}

async function copyMoodle() {
  try {
    const result = await ElMessageBox.prompt(t('moodle.copyHint'), t('moodle.copy'), {
      inputPattern: /^[1-9]\d*$/, inputErrorMessage: t('moodle.invalidTemplate'),
    });
    moodleSaving.value = true;
    await http.post(`/moodle-courses/teaching-tasks/${moodleTask.value.id}/copy`, { templateId: Number(result.value) });
    moodleDialog.value = false;
    ElMessage.success(t('moodle.copied'));
    await load();
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error));
  } finally { moodleSaving.value = false; }
}

async function saveMoodle() {
  moodleSaving.value = true;
  try {
    await http.put(`/teaching-tasks/${moodleTask.value.id}/moodle-course`, { url: moodleUrl.value.trim() || null });
    moodleDialog.value = false;
    ElMessage.success(t("moodle.saved"));
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    moodleSaving.value = false;
  }
}

function courseMatches(item: any, filters: Record<string, any>) {
  const keyword = filters.keyword.trim().toLocaleLowerCase();
  return (
    (!keyword ||
      item.code.toLocaleLowerCase().includes(keyword) ||
      item.name.toLocaleLowerCase().includes(keyword)) &&
    (!filters.collegeId || item.collegeId === filters.collegeId) &&
    (!filters.nature || item.nature === filters.nature)
  );
}

function filteredMajors(collegeId?: string) {
  return majors.value
    .filter(
      (item) =>
        item.isEnabled &&
        (!collegeId || item.collegeId === collegeId) &&
        availableClasses.value.some(
          (administrativeClass) => administrativeClass.majorId === item.id,
        ),
    )
    .sort((a, b) => a.code.localeCompare(b.code));
}

function classMatches(item: any, filters: Record<string, any>) {
  const keyword = filters.keyword.trim().toLocaleLowerCase();
  const major = majorById.value.get(item.majorId);
  return (
    (!keyword ||
      item.code.toLocaleLowerCase().includes(keyword) ||
      item.name.toLocaleLowerCase().includes(keyword) ||
      item.majorName.toLocaleLowerCase().includes(keyword)) &&
    (!filters.collegeId || major?.collegeId === filters.collegeId) &&
    (!filters.majorId || item.majorId === filters.majorId) &&
    (!filters.grade || item.grade === filters.grade)
  );
}

function resetOptionFilters(filters: Record<string, any>) {
  Object.keys(filters).forEach((key) => {
    filters[key] = key === "keyword" ? "" : undefined;
  });
}

function onClassCollegeChanged(filters: Record<string, any>) {
  if (
    filters.majorId &&
    majorById.value.get(filters.majorId)?.collegeId !== filters.collegeId
  ) {
    filters.majorId = undefined;
  }
}

function selectFilteredClasses(target: Record<string, any>, filtered: any[]) {
  const selected = new Set<string>(target.classIds ?? []);
  filtered.forEach((item) => selected.add(item.id));
  target.classIds = [...selected];
}

function clearFilteredClasses(target: Record<string, any>, filtered: any[]) {
  const filteredIds = new Set(filtered.map((item) => item.id));
  target.classIds = (target.classIds ?? []).filter(
    (id: string) => !filteredIds.has(id),
  );
}

function rowSelectable(row: any) {
  return (
    canManageRow(row) && ["Draft", "Published", "Closed"].includes(row.status)
  );
}

function onTaskSelectionChanged(selection: any[]) {
  selectedRows.value = selection;
}

async function load() {
  loading.value = true;
  try {
    const { data } = await http.get("/teaching-tasks", {
      params: {
        ...query,
        page: undefined,
        cursor: cursors.value.at(-1),
        keyword: query.keyword || undefined,
        teacherKeyword: query.teacherKeyword.trim() || undefined,
        classKeyword: query.classKeyword.trim() || undefined,
      },
    });
    rows.value = data.items;
    total.value = data.total;
    hasMore.value = data.hasMore;
    nextCursor.value = data.nextCursor;
    selectedRows.value = [];
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    loading.value = false;
  }
}

async function nextPage() {
  if (nextCursor.value && !loading.value) {
    cursors.value.push(nextCursor.value);
    query.page++;
    await load();
  }
}
async function previousPage() {
  if (cursors.value.length && !loading.value) {
    cursors.value.pop();
    query.page--;
    await load();
  }
}
function resetCursor() {
  query.page = 1;
  cursors.value = [];
  nextCursor.value = undefined;
}

function resetFilters() {
  Object.assign(query, {
    page: 1,
    keyword: "",
    academicTermId: undefined,
    collegeId: undefined,
    status: undefined,
    teacherKeyword: "",
    classKeyword: "",
  });
  resetCursor();
  load();
}

function resetForm(detail?: any) {
  Object.keys(form).forEach((key) => delete form[key]);
  Object.assign(
    form,
    {
      taskNumber: "",
      name: "",
      academicTermId: defaultAcademicTermId(terms.value),
      courseId: undefined,
      capacity: 60,
      startWeek: 1,
      endWeek: 16,
      weeklyHours: 2,
      schedulingMode: "Standard",
      teacherIds: [],
      primaryTeacherId: undefined,
      classIds: [],
      notes: "",
    },
    detail ?? {},
  );
}

function openCreate() {
  editingId.value = "";
  resetForm();
  resetOptionFilters(manualCourseFilters);
  resetOptionFilters(manualClassFilters);
  dialogVisible.value = true;
}

async function openEdit(row: any) {
  try {
    const detail = (await http.get(`/teaching-tasks/${row.id}`)).data;
    editingId.value = row.id;
    resetForm(detail);
    resetOptionFilters(manualCourseFilters);
    resetOptionFilters(manualClassFilters);
    await loadManualEligibleTeachers();
    dialogVisible.value = true;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function loadManualEligibleTeachers() {
  manualEligibleTeachers.value = [];
  if (!form.academicTermId || !form.courseId) return;
  try {
    manualEligibleTeachers.value = (
      await http.get("/teacher-course-applications/eligible", {
        params: {
          academicTermId: form.academicTermId,
          courseId: form.courseId,
        },
      })
    ).data;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function onTeachersChanged(values: string[]) {
  if (form.primaryTeacherId && !values.includes(form.primaryTeacherId)) {
    form.primaryTeacherId = undefined;
  }
}

async function save() {
  if (
    !form.taskNumber?.trim() ||
    !form.name?.trim() ||
    !form.academicTermId ||
    !form.courseId
  ) {
    ElMessage.warning(
      t("teachingTasksScript.enterTheTaskNumberNameTermAndCourse"),
    );
    return;
  }
  if (form.startWeek > form.endWeek) {
    ElMessage.warning(
      t("teachingTasksScript.theStartWeekCannotBeAfterTheEndWeek"),
    );
    return;
  }
  if (!hoursMatch.value) {
    ElMessage.warning(
      t("teachingTasksScript.hours", {
        target: selectedCourseTargetHours.value,
        planned: plannedHours.value,
      }),
    );
    return;
  }
  try {
    if (editingId.value)
      await http.put(`/teaching-tasks/${editingId.value}`, form);
    else await http.post("/teaching-tasks", form);
    ElMessage.success(
      editingId.value
        ? t("teachingTasksScript.teachingTaskUpdated")
        : t("teachingTasksScript.teachingTaskDraftCreated"),
    );
    dialogVisible.value = false;
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function remove(row: any) {
  const isArchived = row.status === "Closed";
  try {
    await ElMessageBox.confirm(
      isArchived
        ? t("teachingTasksScript.deleteArchived", { name: row.name })
        : t("teachingTasksScript.deleteDraft", { name: row.name }),
      isArchived
        ? t("teachingTasksScript.deleteArchivedTask")
        : t("teachingTasksScript.deleteDraft2"),
      {
        type: "error",
        confirmButtonText: t("teachingTasksScript.confirmDeletion"),
        cancelButtonText: t("teachingTasksScript.cancel"),
      },
    );
    await http.delete(`/teaching-tasks/${row.id}`);
    ElMessage.success(
      isArchived
        ? t("teachingTasksScript.archivedTeachingTaskDeleted")
        : t("teachingTasksScript.teachingTaskDraftDeleted"),
    );
    await load();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function publish(row: any) {
  try {
    await ElMessageBox.confirm(
      t(
        "teachingTasksScript.publishingLocksTheTaskAndMakesItAvailableForSchedulingAndEnrollmentPublish",
      ),
      t("teachingTasksScript.publishTeachingTask"),
      {
        type: "warning",
        confirmButtonText: t("teachingTasksScript.publish"),
        cancelButtonText: t("teachingTasksScript.cancel"),
      },
    );
    await http.post(`/teaching-tasks/${row.id}/publish`);
    ElMessage.success(t("teachingTasksScript.teachingTaskPublished"));
    await load();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function closeTask(row: any) {
  try {
    await ElMessageBox.confirm(
      t(
        "teachingTasksScript.archivingStopsFurtherEnrollmentAndSchedulingChangesContinue",
      ),
      t("teachingTasksScript.archiveTeachingTask"),
      {
        type: "warning",
        confirmButtonText: t("teachingTasksScript.confirmArchive"),
        cancelButtonText: t("teachingTasksScript.cancel"),
      },
    );
    await http.post(`/teaching-tasks/${row.id}/close`);
    ElMessage.success(t("teachingTasksScript.teachingTaskArchived"));
    await load();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function unarchive(row: any) {
  try {
    await ElMessageBox.confirm(
      t(
        "teachingTasksScript.restoringTheTaskReturnsItToPublishedStatusAndItsRelatedWorkflowsContinue",
      ),
      t("teachingTasksScript.restoreArchivedTeachingTask"),
      {
        type: "warning",
        confirmButtonText: t("teachingTasksScript.restore"),
        cancelButtonText: t("teachingTasksScript.cancel"),
      },
    );
    await http.post(`/teaching-tasks/${row.id}/unarchive`);
    ElMessage.success(t("teachingTasksScript.teachingTaskRestored"));
    await load();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function batchAction(
  operation: "Publish" | "Delete" | "Archive" | "Unarchive",
  targets: any[],
) {
  if (!targets.length) return;
  const deletingArchived =
    operation === "Delete" && targets.every((item) => item.status === "Closed");
  const descriptions = {
    Publish: {
      title: t("teachingTasksScript.publishTeachingTasksInBulk"),
      message: t("teachingTasksScript.publishBatch", { count: targets.length }),
      confirmButtonText: t("teachingTasksScript.publishInBulk"),
      success: t("teachingTasksScript.teachingTasksPublished"),
      type: "warning",
    },
    Delete: {
      title: deletingArchived
        ? t("teachingTasksScript.deleteArchivedTasksInBulk")
        : t("teachingTasksScript.deleteDraftTasksInBulk"),
      message: deletingArchived
        ? t("teachingTasksScript.deleteArchivedBatch", {
            count: targets.length,
          })
        : t("teachingTasksScript.deleteDraftBatch", { count: targets.length }),
      confirmButtonText: t("teachingTasksScript.deleteInBulk"),
      success: deletingArchived
        ? t("teachingTasksScript.archivedTeachingTasksDeleted")
        : t("teachingTasksScript.draftTeachingTasksDeleted"),
      type: "error",
    },
    Archive: {
      title: t("teachingTasksScript.archiveTeachingTasksInBulk"),
      message: t("teachingTasksScript.archiveBatch", { count: targets.length }),
      confirmButtonText: t("teachingTasksScript.archiveInBulk"),
      success: t("teachingTasksScript.teachingTasksArchived"),
      type: "warning",
    },
    Unarchive: {
      title: t("teachingTasksScript.restoreArchivedTeachingTasksInBulk"),
      message: t("teachingTasksScript.restoreBatch", { count: targets.length }),
      confirmButtonText: t("teachingTasksScript.restoreInBulk"),
      success: t("teachingTasksScript.archivedTeachingTasksRestored"),
      type: "warning",
    },
  } as const;
  const description = descriptions[operation];
  try {
    await ElMessageBox.confirm(description.message, description.title, {
      type: description.type,
      confirmButtonText: description.confirmButtonText,
      cancelButtonText: t("teachingTasksScript.cancel"),
    });
    const { data } = await http.post("/teaching-tasks/batch", {
      operation,
      ids: targets.map((item) => item.id),
    });
    ElMessage.success(
      t("teachingTasksScript.affected", {
        message: description.success,
        count: data.affectedCount,
      }),
    );
    await load();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

function openGeneration() {
  Object.assign(generationForm, {
    academicTermId: query.academicTermId ?? defaultAcademicTermId(terms.value),
    courseId: undefined,
    classesPerTask: 3,
    startWeek: 1,
    endWeek: 16,
    weeklyHours: 2,
    classIds: [],
  });
  eligibleTeachers.value = [];
  resetOptionFilters(generationCourseFilters);
  resetOptionFilters(generationClassFilters);
  generationDialog.value = true;
}

async function loadEligibleTeachers() {
  eligibleTeachers.value = [];
  if (!generationForm.academicTermId || !generationForm.courseId) return;
  try {
    eligibleTeachers.value = (
      await http.get("/teacher-course-applications/eligible", {
        params: {
          academicTermId: generationForm.academicTermId,
          courseId: generationForm.courseId,
        },
      })
    ).data;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function generatePublicTasks() {
  if (
    !generationForm.academicTermId ||
    !generationForm.courseId ||
    !generationForm.classIds?.length
  ) {
    ElMessage.warning(
      t("teachingTasksScript.selectTheTermGeneralCourseAndClassesToCombine"),
    );
    return;
  }
  if (!eligibleTeachers.value.length) {
    ElMessage.warning(
      t("teachingTasksScript.thisCourseHasNoApprovedEligibleInstructors"),
    );
    return;
  }
  if (!generationHoursMatch.value) {
    ElMessage.warning(
      t("teachingTasksScript.hours", {
        target: selectedGenerationCourse.value?.totalHours ?? 0,
        planned: generationPlannedHours.value,
      }),
    );
    return;
  }
  try {
    await ElMessageBox.confirm(
      t("teachingTasksScript.generate", {
        classes: generationForm.classIds.length,
        groups: generationGroupCount.value,
        teachers: eligibleTeachers.value.length,
      }),
      t("teachingTasksScript.generateGeneralCourseTeachingTasks"),
      {
        type: "warning",
        confirmButtonText: t("teachingTasksScript.generateDrafts"),
        cancelButtonText: t("teachingTasksScript.cancel"),
      },
    );
    generating.value = true;
    const { data } = await http.post(
      "/teaching-tasks/generate-public-course",
      generationForm,
    );
    generationDialog.value = false;
    ElMessage.success(
      t("teachingTasksScript.generated", { count: data.createdCount }),
    );
    await load();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  } finally {
    generating.value = false;
  }
}

onMounted(async () => {
  const [termRes, courseRes, classRes, majorRes] = await Promise.all([
    http.get("/base-data/terms"),
    http.get("/courses/options"),
    http.get("/base-data/classes"),
    http.get("/base-data/majors"),
  ]);
  terms.value = termRes.data;
  courses.value = courseRes.data;
  classes.value = classRes.data;
  majors.value = majorRes.data;
  query.academicTermId = defaultAcademicTermId(terms.value);
  await load();
});
</script>

<template>
  <div class="page-stack">
    <el-dialog v-model="moodleCategoryDialog" :title="t('moodle.categoryMapping')" width="min(760px, 95vw)">
      <p>{{ t('moodle.categoryMappingHint') }}</p>
      <el-form label-position="top">
        <el-form-item :label="t('moodle.categoryCollege')"><el-select v-model="moodleCategoryForm.collegeId" filterable><el-option v-for="item in courseColleges" :key="item.id" :value="item.id" :label="item.name" /></el-select></el-form-item>
        <el-form-item :label="t('moodle.categoryTerm')"><el-select v-model="moodleCategoryForm.academicTermId" filterable><el-option v-for="item in terms" :key="item.id" :value="item.id" :label="academicTermLabel(item)" /></el-select></el-form-item>
        <el-form-item :label="t('moodle.categoryId')"><el-input-number v-model="moodleCategoryForm.moodleCategoryId" :min="1" :precision="0" /></el-form-item>
        <el-button type="primary" :loading="moodleCategorySaving" @click="saveMoodleCategory">{{ t('moodle.save') }}</el-button>
      </el-form>
      <el-table :data="moodleCategoryMappings">
        <el-table-column :label="t('moodle.categoryCollege')"><template #default="{ row }">{{ courseColleges.find(item => item.id === row.collegeId)?.name ?? row.collegeId }}</template></el-table-column>
        <el-table-column :label="t('moodle.categoryTerm')"><template #default="{ row }">{{ terms.find(item => item.id === row.academicTermId)?.name ?? row.academicTermId }}</template></el-table-column>
        <el-table-column prop="moodleCategoryId" :label="t('moodle.categoryId')" />
        <el-table-column :label="t('businessLabels.actions')"><template #default="{ row }"><el-button link type="danger" @click="deleteMoodleCategory(row)">{{ t('businessLabels.delete') }}</el-button></template></el-table-column>
      </el-table>
    </el-dialog>
    <el-dialog v-model="moodleDialog" :title="t('moodle.manage')" width="min(560px, 95vw)">
      <p>{{ t('moodle.hint') }}</p>
      <el-input v-model="moodleUrl" maxlength="2048" :placeholder="t('moodle.placeholder')" clearable />
      <template #footer>
        <el-button v-if="moodleStudentSync && moodleTask?.status === 'Published' && moodleTask?.moodleCourseUrl" :loading="moodleSaving" @click="syncMoodleStudents">{{ t('moodle.students') }}</el-button>
        <el-button v-if="moodleAvailable && moodleTask?.status === 'Published' && !moodleTask?.moodleCourseUrl" :loading="moodleSaving" @click="copyMoodle">{{ t('moodle.copy') }}</el-button>
        <el-button v-if="moodleTeacherSync && moodleTask?.status === 'Published' && moodleTask?.moodleCourseUrl" :loading="moodleSaving" @click="syncMoodleTeachers">{{ t('moodle.syncTeachers') }}</el-button>
        <el-button v-if="moodleAvailable && moodleTask?.status === 'Published' && !moodleTask?.moodleCourseUrl" :loading="moodleSaving" @click="createMoodle">{{ t('moodle.create') }}</el-button>
        <el-button @click="moodleDialog = false">{{ t('moodle.cancel') }}</el-button>
        <el-button type="primary" :loading="moodleSaving" @click="saveMoodle">{{ t('moodle.save') }}</el-button>
      </template>
    </el-dialog>
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.teachingCommission') }}</span>
        <h2>{{ t("dashboard.teacher.teachingTasks") }}</h2>
        <p>
          {{
            t(
              "teachingTaskTemplate.combineATermCourseInstructorsAndAdministrativeClassesIntoATeachingClassAvailableForSchedulingAndSelection",
            )
          }}
        </p>
      </div>
      <div class="page-actions">
        <el-button @click="openMoodleCourseExport">{{ t('moodle.courseExport') }}</el-button>
        <el-button @click="openMoodleLinkBatch">{{ t('moodle.batchLink') }}</el-button>
        <el-button v-if="isSuperAdmin || isAcademicAdmin" @click="openMoodleCategories">{{ t('moodle.categoryMapping') }}</el-button>
        <el-button v-if="canGeneratePublic" @click="openGeneration">{{
          t("teachingTaskTemplate.generateMergedPublicClasses")
        }}</el-button>
        <el-button type="primary" :icon="Plus" @click="openCreate">{{
          t("teachingTaskTemplate.newTeachingTask")
        }}</el-button>
      </div>
    </section>

    <el-dialog v-model="moodleCourseExportDialog" :title="t('moodle.courseExport')" width="560px" append-to-body>
      <p>{{ t('moodle.courseExportHint') }}</p>
      <el-form label-position="top">
        <el-form-item :label="t('moodle.batchLinkTerm')" required><el-select v-model="moodleCourseExportForm.academicTermId" filterable><el-option v-for="item in terms" :key="item.id" :label="academicTermLabel(item)" :value="item.id" /></el-select></el-form-item>
        <el-form-item :label="t('moodle.batchLinkCourse')" required><el-select v-model="moodleCourseExportForm.courseId" filterable><el-option v-for="item in manageableCourses" :key="item.id" :label="`${item.code} · ${item.name}`" :value="item.id" /></el-select></el-form-item>
        <el-form-item :label="t('teacherRoster.moodleCourseShortName')" required><el-input v-model="moodleCourseExportForm.courseShortName" maxlength="255" /></el-form-item>
        <el-checkbox v-model="moodleCourseExportForm.includeTeachers">{{ t('teacherRoster.moodleIncludeTeachers') }}</el-checkbox>
        <el-form-item v-if="moodleCourseExportForm.includeTeachers" :label="t('teacherRoster.moodleTeacherRole')" required><el-input v-model="moodleCourseExportForm.teacherRole" maxlength="100" /></el-form-item>
      </el-form>
      <template #footer><el-button @click="moodleCourseExportDialog = false">{{ t('moodle.cancel') }}</el-button><el-button type="primary" :loading="moodleCourseExportLoading" @click="exportMoodleCourseRoster">{{ t('moodle.courseExport') }}</el-button></template>
    </el-dialog>
    <el-dialog v-model="moodleLinkBatchDialog" :title="t('moodle.batchLink')" width="560px" append-to-body>
      <p>{{ t('moodle.batchLinkHint') }}</p>
      <el-form label-position="top">
        <el-form-item :label="t('moodle.batchLinkTerm')" required><el-select v-model="moodleLinkBatchForm.academicTermId" filterable><el-option v-for="item in terms" :key="item.id" :label="academicTermLabel(item)" :value="item.id" /></el-select></el-form-item>
        <el-form-item :label="t('moodle.batchLinkCourse')" required><el-select v-model="moodleLinkBatchForm.courseId" filterable><el-option v-for="item in manageableCourses" :key="item.id" :label="`${item.code} · ${item.name}`" :value="item.id" /></el-select></el-form-item>
        <el-form-item :label="t('moodle.batchLinkUrl')" required><el-input v-model="moodleLinkBatchForm.url" :placeholder="t('moodle.placeholder')" maxlength="2048" /></el-form-item>
      </el-form>
      <template #footer><el-button @click="moodleLinkBatchDialog = false">{{ t('moodle.cancel') }}</el-button><el-button type="primary" :loading="moodleLinkBatchSaving" @click="bindMoodleCourseBatch">{{ t('moodle.batchLinkReview') }}</el-button></template>
    </el-dialog>

    <section class="task-summary">
      <div>
        <span>{{ t("personnel.currentResults") }}</span
        >{{ t("teachingTaskTemplate.countTeachingClasses", { count: total }) }}
      </div>
      <p>
        {{ responsibilityText }}
        {{
          t(
            "teachingTaskTemplate.publicationAlsoChecksInstructorQualificationsCapacityAndWeeksElectivesNeedNotBeLinkedToAdministrativeClasses",
          )
        }}
      </p>
    </section>

    <section class="data-card">
      <div class="filter-bar">
        <el-input
          v-model="query.keyword"
          :prefix-icon="Search"
          clearable
          :placeholder="
            t('teachingTaskTemplate.searchTaskNumberTeachingClassOrCourse')
          "
          @keyup.enter="
            resetCursor();
            load();
          "
        />
        <el-select
          v-model="query.academicTermId"
          clearable
          :placeholder="t('businessLabels.allTerms')"
        >
          <el-option
            v-for="item in terms"
            :key="item.id"
            :label="academicTermLabel(item)"
            :value="item.id"
            :class="academicTermOptionClass(item)"
          />
        </el-select>
        <el-select
          v-model="query.collegeId"
          clearable
          :placeholder="t('courses.allColleges')"
        >
          <el-option
            v-for="item in courseColleges"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="query.status"
          clearable
          :placeholder="t('businessLabels.allStatus')"
        >
          <el-option
            v-for="(label, value) in statusLabels"
            :key="value"
            :label="label"
            :value="value"
          />
        </el-select>
        <el-input
          v-model="query.teacherKeyword"
          :prefix-icon="Search"
          clearable
          :placeholder="t('batchBusiness.instructorNameOrEmployeeNumber')"
          @keyup.enter="
            resetCursor();
            load();
          "
        />
        <el-input
          v-model="query.classKeyword"
          :prefix-icon="Search"
          clearable
          :placeholder="t('batchBusiness.administrativeClassMajorOrClassCode')"
          @keyup.enter="
            resetCursor();
            load();
          "
        />
        <el-button
          type="primary"
          @click="
            resetCursor();
            load();
          "
          >{{ t("businessLabels.search") }}</el-button
        >
        <el-button :icon="Refresh" @click="resetFilters">{{
          t("businessLabels.reset")
        }}</el-button>
      </div>

      <div v-if="selectedRows.length" class="batch-action-bar">
        <div>
          <b>{{
            t("teachingTaskTemplate.countTeachingTasks", {
              count: selectedRows.length,
            })
          }}</b>
          <span>{{
            t(
              "teachingTaskTemplate.availableDraftDraftsPublishedPublishedArchivedArchived",
              {
                draft: selectedDraftRows.length,
                published: selectedPublishedRows.length,
                archived: selectedClosedRows.length,
              },
            )
          }}</span>
        </div>
        <div>
          <el-button :disabled="!moodleStudentTargets.length" :loading="moodleBatchLoading" @click="syncMoodleStudentsBatch">{{ t('moodle.studentsBatch') }}</el-button>
          <el-button :disabled="!moodleBatchTargets.length" :loading="moodleBatchLoading" @click="createMoodleBatch">{{ t('moodle.batchCreate') }}</el-button>
          <el-button
            type="success"
            plain
            :disabled="!selectedDraftRows.length"
            @click="batchAction('Publish', selectedDraftRows)"
          >
            {{
              t("teachingTaskTemplate.publishDraftsCount", {
                count: selectedDraftRows.length,
              })
            }}
          </el-button>
          <el-button
            type="danger"
            plain
            :disabled="!selectedDraftRows.length"
            @click="batchAction('Delete', selectedDraftRows)"
          >
            {{
              t("teachingTaskTemplate.deleteDraftsCount", {
                count: selectedDraftRows.length,
              })
            }}
          </el-button>
          <el-button
            type="warning"
            plain
            :disabled="!selectedPublishedRows.length"
            @click="batchAction('Archive', selectedPublishedRows)"
          >
            {{
              t("teachingTaskTemplate.archivePublishedCount", {
                count: selectedPublishedRows.length,
              })
            }}
          </el-button>
          <el-button
            type="primary"
            plain
            :disabled="!selectedClosedRows.length"
            @click="batchAction('Unarchive', selectedClosedRows)"
          >
            {{
              t("teachingTaskTemplate.restoreArchivedCount", {
                count: selectedClosedRows.length,
              })
            }}
          </el-button>
          <el-button
            type="danger"
            plain
            :disabled="!selectedClosedRows.length"
            @click="batchAction('Delete', selectedClosedRows)"
          >
            {{
              t("teachingTaskTemplate.deleteArchivedCount", {
                count: selectedClosedRows.length,
              })
            }}
          </el-button>
        </div>
      </div>

      <el-table
        v-loading="loading"
        :data="rows"
        class="data-table task-table"
        @selection-change="onTaskSelectionChanged"
      >
        <el-table-column
          type="selection"
          width="48"
          :selectable="rowSelectable"
        />
        <el-table-column
          :label="t('teachingTaskTemplate.taskNumber')"
          width="155"
          ><template #default="{ row }"
            ><span class="registry-number">{{ row.taskNumber }}</span></template
          ></el-table-column
        >
        <el-table-column
          :label="t('batchBusiness.teachingClassCourse')"
          min-width="230"
        >
          <template #default="{ row }">
            <div class="course-name">
              <b>{{ row.name }}</b>
              <span>{{ row.courseCode }} · {{ row.courseName }}</span>
              <small>{{
                ["GeneralRequired", "GeneralElective"].includes(
                  row.courseNature,
                )
                  ? t("teachingTaskTemplate.managedByUniversityAcademicAffairs")
                  : t("teachingTaskTemplate.managedByTheOfferingCollege")
              }}</small>
            </div>
          </template>
        </el-table-column>
        <el-table-column
          prop="termName"
          :label="t('batchBusiness.offeringTerm')"
          min-width="180"
        />
        <el-table-column
          :label="t('teachingTaskTemplate.instructors')"
          min-width="130"
          ><template #default="{ row }">{{
            row.teacherNames.join(t("academicPlanning.separator")) ||
            t("teachingTaskTemplate.notAssigned")
          }}</template></el-table-column
        >
        <el-table-column
          :label="t('businessLabels.administrativeClass')"
          min-width="150"
          ><template #default="{ row }">{{
            row.classNames.join(t("academicPlanning.separator")) ||
            t("teachingTaskTemplate.openEnrollment")
          }}</template></el-table-column
        >
        <el-table-column
          :label="t('teachingTaskTemplate.studentsCapacity')"
          width="105"
          ><template #default="{ row }"
            >{{ row.studentCount }} / {{ row.capacity }}</template
          ></el-table-column
        >
        <el-table-column :label="t('businessLabels.week')" width="105"
          ><template #default="{ row }">{{
            t("teachingTaskTemplate.weeksStartEnd", {
              start: row.startWeek,
              end: row.endWeek,
            })
          }}</template></el-table-column
        >
        <el-table-column
          :label="t('teachingTaskTemplate.regularPracticalHours')"
          width="135"
        >
          <template #default="{ row }"
            >{{ row.courseRegularScheduleHours }} /
            {{ row.coursePracticeHours }}</template
          >
        </el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="90"
          ><template #default="{ row }"
            ><span
              class="table-status"
              :class="{ off: row.status === 'Closed' }"
              >{{ statusLabels[row.status] }}</span
            ></template
          ></el-table-column
        >
        <el-table-column
          :label="t('businessLabels.actions')"
          width="280"
          fixed="right"
        >
          <template #default="{ row }">
            <el-button v-if="canManageRow(row)" link type="primary" @click="editMoodle(row)">{{ row.moodleCourseUrl ? t('moodle.linked') : t('moodle.manage') }}</el-button>
            <el-button
              v-if="canManageRow(row) && row.status === 'Draft'"
              link
              type="primary"
              @click="openEdit(row)"
              >{{ t("businessLabels.edit") }}</el-button
            >
            <el-button
              v-if="canManageRow(row) && row.status === 'Draft'"
              link
              type="success"
              @click="publish(row)"
              >{{ t("businessLabels.publish") }}</el-button
            >
            <el-button
              v-if="canManageRow(row) && row.status === 'Draft'"
              link
              type="danger"
              @click="remove(row)"
              >{{ t("businessLabels.delete") }}</el-button
            >
            <el-button
              v-if="canManageRow(row) && row.status === 'Published'"
              link
              type="warning"
              @click="closeTask(row)"
              >{{ t("archive.archive") }}</el-button
            >
            <el-button
              v-if="canManageRow(row) && row.status === 'Closed'"
              link
              type="primary"
              @click="unarchive(row)"
              >{{ t("baseData.unarchive") }}</el-button
            >
            <el-button
              v-if="canManageRow(row) && row.status === 'Closed'"
              link
              type="danger"
              @click="remove(row)"
              >{{ t("businessLabels.delete") }}</el-button
            >
            <span
              v-if="!canManageRow(row) && row.status !== 'Closed'"
              class="muted-action"
              >{{ t("teachingTaskTemplate.readOnly") }}</span
            >
            <span
              v-if="!canManageRow(row) && row.status === 'Closed'"
              class="muted-action"
              >{{ t("appUpdates.statuses.Archived") }}</span
            >
          </template>
        </el-table-column>
        <template #empty
          ><el-empty
            :description="
              t('teachingTaskTemplate.noTeachingTasksMatchTheFilters')
            "
        /></template>
      </el-table>
      <div class="pagination-bar">
        <span>{{
          t("teachingTaskTemplate.countTeachingClasses", { count: total })
        }}</span>
        <div v-if="cursors.length || hasMore" class="cursor-pager">
          <el-button
            :disabled="!cursors.length || loading"
            @click="previousPage"
            >{{ t("businessLabels.previous") }}</el-button
          ><span>{{
            t("teachingTaskTemplate.batchPage", { page: query.page })
          }}</span
          ><el-button
            type="primary"
            :disabled="!hasMore || loading"
            @click="nextPage"
            >{{ t("businessLabels.next") }}</el-button
          >
        </div>
      </div>
    </section>

    <el-dialog
      v-model="dialogVisible"
      :title="
        editingId
          ? t('teachingTaskTemplate.editTeachingTask')
          : t('teachingTaskTemplate.newTeachingTask')
      "
      width="720px"
    >
      <el-form label-position="top">
        <div class="form-grid">
          <el-form-item :label="t('teachingTaskTemplate.taskNumber')" required
            ><el-input
              v-model="form.taskNumber"
              :placeholder="t('teachingTaskTemplate.forExample20261CS10101')"
          /></el-form-item>
          <el-form-item :label="t('batchBusiness.teachingClassName')" required
            ><el-input v-model="form.name"
          /></el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item :label="t('batchBusiness.offeringTerm')" required
            ><el-select
              v-model="form.academicTermId"
              @change="loadManualEligibleTeachers"
              ><el-option
                v-for="item in terms"
                :key="item.id"
                :label="academicTermLabel(item)"
                :value="item.id"
                :class="academicTermOptionClass(item)" /></el-select
          ></el-form-item>
          <el-form-item :label="t('businessLabels.course')" required>
            <el-select
              v-model="form.courseId"
              filterable
              @change="
                form.teacherIds = [];
                form.primaryTeacherId = undefined;
                loadManualEligibleTeachers();
              "
            >
              <el-option
                v-for="item in filteredManageableCourses"
                :key="item.id"
                :label="
                  t(
                    'teachingTaskTemplate.codeNameRegularRegularPracticalPracticeHours',
                    {
                      code: item.code,
                      name: item.name,
                      regular: regularScheduleHours(item),
                      practice: item.practiceHours,
                    },
                  )
                "
                :value="item.id"
              />
            </el-select>
          </el-form-item>
        </div>
        <div class="option-filter-panel">
          <span class="option-filter-title">{{
            t("teachingTaskTemplate.filterCourses")
          }}</span>
          <div class="option-filter-grid course">
            <el-input
              v-model="manualCourseFilters.keyword"
              clearable
              :placeholder="t('teachingTaskTemplate.courseCodeOrName')"
            />
            <el-select
              v-model="manualCourseFilters.collegeId"
              clearable
              :placeholder="t('batchBusiness.allOfferingDepartments')"
            >
              <el-option
                v-for="item in courseColleges"
                :key="item.id"
                :label="item.name"
                :value="item.id"
              />
            </el-select>
            <el-select
              v-model="manualCourseFilters.nature"
              clearable
              :placeholder="t('courses.allNatures')"
            >
              <el-option
                v-for="(label, value) in courseNatureLabels"
                :key="value"
                :label="label"
                :value="value"
              />
            </el-select>
          </div>
          <small>{{
            t("teachingTaskTemplate.showingCountMaintainableCourses", {
              count: filteredManageableCourses.length,
            })
          }}</small>
        </div>
        <div class="form-grid three">
          <el-form-item :label="t('businessLabels.capacity')"
            ><el-input-number v-model="form.capacity" :min="1"
          /></el-form-item>
          <el-form-item :label="t('batchBusiness.startWeek')"
            ><el-input-number v-model="form.startWeek" :min="1" :max="30"
          /></el-form-item>
          <el-form-item :label="t('batchBusiness.endWeek')"
            ><el-input-number v-model="form.endWeek" :min="1" :max="30"
          /></el-form-item>
        </div>
        <el-form-item :label="t('teachingTaskTemplate.hoursPerWeek')"
          ><el-input-number v-model="form.weeklyHours" :min="1" :max="40"
        /></el-form-item>
        <div
          v-if="selectedCourse"
          :class="['hours-validation', { invalid: !hoursMatch }]"
        >
          <b>{{
            hoursMatch
              ? t("teachingTaskTemplate.hoursMatch")
              : t("teachingTaskTemplate.hoursDoNotMatch")
          }}</b>
          <span>
            {{
              t(
                "teachingTaskTemplate.weeksWeeksWeeklyHoursWeekTotalHoursTheSelectedTeachingModeRequiresExpectedHours",
                {
                  weeks: form.endWeek - form.startWeek + 1,
                  weekly: form.weeklyHours,
                  total: plannedHours,
                  expected: selectedCourseTargetHours,
                },
              )
            }}
            <template v-if="form.schedulingMode === 'Standard'">
              {{
                t(
                  "teachingTaskTemplate.theHoursPracticalHoursAreScheduledSeparatelyInLabManagement",
                  { hours: selectedCourse.practiceHours },
                )
              }}
            </template>
          </span>
        </div>
        <el-form-item :label="t('batchBusiness.teachingMode')">
          <el-radio-group v-model="form.schedulingMode">
            <el-radio-button value="Standard">{{
              t("workflowBatch.regularScheduling")
            }}</el-radio-button>
            <el-radio-button value="Flexible">{{
              t("workflowBatch.flexibleCourse")
            }}</el-radio-button>
          </el-radio-group>
          <small class="field-hint">
            {{
              t(
                "teachingTaskTemplate.regularSchedulingIncludesLecturesAndLabsChooseFlexibleCourseOnlyWhenNoFixedDayPeriodOrVenueIsRequired",
              )
            }}
          </small>
        </el-form-item>
        <el-form-item :label="t('teachingTaskTemplate.instructors')">
          <el-select
            v-model="form.teacherIds"
            multiple
            filterable
            @change="onTeachersChanged"
          >
            <el-option
              v-for="item in assignableTeachers"
              :key="item.id"
              :label="`${item.teacherNumber} · ${item.name}`"
              :value="item.id"
            />
          </el-select>
          <small v-if="selectedCourse" class="field-hint">{{
            t(
              "teachingTaskTemplate.onlyInstructorsApprovedOrDirectlyAssignedByTheCollegeForThisTermAreShown",
            )
          }}</small>
        </el-form-item>
        <el-form-item :label="t('teachingTaskTemplate.leadInstructor')">
          <el-select
            v-model="form.primaryTeacherId"
            clearable
            :disabled="!form.teacherIds?.length"
          >
            <el-option
              v-for="item in selectedTeachers"
              :key="item.id"
              :label="item.name"
              :value="item.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item
          :label="
            t(
              'teachingTaskTemplate.linkedAdministrativeClassesOptionalForElectives',
            )
          "
        >
          <div class="class-picker">
            <div class="option-filter-grid classes">
              <el-input
                v-model="manualClassFilters.keyword"
                clearable
                :placeholder="t('teachingTaskTemplate.classCodeNameOrMajor')"
              />
              <el-select
                v-model="manualClassFilters.collegeId"
                clearable
                :placeholder="t('businessLabels.allColleges')"
                @change="onClassCollegeChanged(manualClassFilters)"
              >
                <el-option
                  v-for="item in classColleges"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
              <el-select
                v-model="manualClassFilters.majorId"
                clearable
                :placeholder="t('businessLabels.allMajors')"
              >
                <el-option
                  v-for="item in manualClassMajors"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
              <el-select
                v-model="manualClassFilters.grade"
                clearable
                :placeholder="t('businessLabels.allGrades')"
              >
                <el-option
                  v-for="grade in classGrades"
                  :key="grade"
                  :label="t('timetableTemplate.enrolledYear', { year: grade })"
                  :value="grade"
                />
              </el-select>
            </div>
            <div class="class-picker-actions">
              <span>{{
                t("teachingTaskTemplate.filteredClassesMatchSelectedSelected", {
                  filtered: filteredManualClasses.length,
                  selected: form.classIds?.length ?? 0,
                })
              }}</span>
              <div>
                <el-button
                  link
                  type="primary"
                  @click="selectFilteredClasses(form, filteredManualClasses)"
                  >{{ t("workflowBatch.selectFilteredResults") }}</el-button
                >
                <el-button
                  link
                  @click="clearFilteredClasses(form, filteredManualClasses)"
                  >{{
                    t("teachingTaskTemplate.clearFilteredSelection")
                  }}</el-button
                >
              </div>
            </div>
          </div>
          <el-select
            v-model="form.classIds"
            multiple
            filterable
            collapse-tags
            collapse-tags-tooltip
          >
            <el-option
              v-for="item in filteredManualClasses"
              :key="item.id"
              :label="`${item.code} · ${item.name}`"
              :value="item.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('businessLabels.notes')"
          ><el-input v-model="form.notes" type="textarea" :rows="2"
        /></el-form-item>
      </el-form>
      <template #footer
        ><el-button @click="dialogVisible = false">{{
          t("businessLabels.cancel")
        }}</el-button
        ><el-button type="primary" @click="save">{{
          t("workflowBatch.saveDraft")
        }}</el-button></template
      >
    </el-dialog>

    <el-dialog
      v-model="generationDialog"
      :title="
        t('teachingTaskTemplate.generateTeachingTasksForMergedPublicClasses')
      "
      width="760px"
    >
      <div class="generation-notice">
        {{
          t(
            "teachingTaskTemplate.administrativeClassesAreGroupedByCodeInstructorsAreSelectedFromTheCollegeApprovedListPrioritizingThoseWithFewerTeachingTasksThisTerm",
          )
        }}
      </div>
      <el-form label-position="top">
        <div class="form-grid">
          <el-form-item :label="t('batchBusiness.offeringTerm')" required>
            <el-select
              v-model="generationForm.academicTermId"
              @change="loadEligibleTeachers"
            >
              <el-option
                v-for="item in terms"
                :key="item.id"
                :label="academicTermLabel(item)"
                :value="item.id"
                :class="academicTermOptionClass(item)"
              />
            </el-select>
          </el-form-item>
          <el-form-item
            :label="t('teachingTaskTemplate.publicCourse')"
            required
          >
            <el-select
              v-model="generationForm.courseId"
              filterable
              @change="loadEligibleTeachers"
            >
              <el-option
                v-for="item in filteredPublicCourses"
                :key="item.id"
                :label="`${item.code} · ${item.name}`"
                :value="item.id"
              />
            </el-select>
          </el-form-item>
        </div>
        <div class="option-filter-panel">
          <span class="option-filter-title">{{
            t("teachingTaskTemplate.filterPublicCourses")
          }}</span>
          <div class="option-filter-grid course compact">
            <el-input
              v-model="generationCourseFilters.keyword"
              clearable
              :placeholder="t('teachingTaskTemplate.courseCodeOrName')"
            />
            <el-select
              v-model="generationCourseFilters.collegeId"
              clearable
              :placeholder="t('batchBusiness.allOfferingDepartments')"
            >
              <el-option
                v-for="item in courseColleges"
                :key="item.id"
                :label="item.name"
                :value="item.id"
              />
            </el-select>
          </div>
          <small>{{
            t("teachingTaskTemplate.showingCountPublicCourses", {
              count: filteredPublicCourses.length,
            })
          }}</small>
        </div>
        <el-alert
          :title="
            eligibleTeachers.length
              ? t('teachingTaskTemplate.countInstructorsApproved', {
                  count: eligibleTeachers.length,
                })
              : t(
                  'teachingTaskTemplate.selectACourseToViewAvailableInstructors',
                )
          "
          :type="eligibleTeachers.length ? 'success' : 'warning'"
          :closable="false"
          show-icon
        >
          <template #default>
            <span v-if="eligibleTeachers.length">{{
              eligibleTeachers
                .map((item) => item.name)
                .join(t("academicPlanning.separator"))
            }}</span>
          </template>
        </el-alert>
        <el-form-item
          :label="t('teachingTaskTemplate.administrativeClassesToMerge')"
          required
          style="margin-top: 16px"
        >
          <div class="class-picker">
            <div class="option-filter-grid classes">
              <el-input
                v-model="generationClassFilters.keyword"
                clearable
                :placeholder="t('teachingTaskTemplate.classCodeNameOrMajor')"
              />
              <el-select
                v-model="generationClassFilters.collegeId"
                clearable
                :placeholder="t('businessLabels.allColleges')"
                @change="onClassCollegeChanged(generationClassFilters)"
              >
                <el-option
                  v-for="item in classColleges"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
              <el-select
                v-model="generationClassFilters.majorId"
                clearable
                :placeholder="t('businessLabels.allMajors')"
              >
                <el-option
                  v-for="item in generationClassMajors"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
              <el-select
                v-model="generationClassFilters.grade"
                clearable
                :placeholder="t('businessLabels.allGrades')"
              >
                <el-option
                  v-for="grade in classGrades"
                  :key="grade"
                  :label="t('timetableTemplate.enrolledYear', { year: grade })"
                  :value="grade"
                />
              </el-select>
            </div>
            <div class="class-picker-actions">
              <span>{{
                t("teachingTaskTemplate.filteredClassesMatchSelectedSelected", {
                  filtered: filteredGenerationClasses.length,
                  selected: generationForm.classIds?.length ?? 0,
                })
              }}</span>
              <div>
                <el-button
                  link
                  type="primary"
                  @click="
                    selectFilteredClasses(
                      generationForm,
                      filteredGenerationClasses,
                    )
                  "
                  >{{ t("workflowBatch.selectFilteredResults") }}</el-button
                >
                <el-button
                  link
                  @click="
                    clearFilteredClasses(
                      generationForm,
                      filteredGenerationClasses,
                    )
                  "
                  >{{
                    t("teachingTaskTemplate.clearFilteredSelection")
                  }}</el-button
                >
              </div>
            </div>
          </div>
          <el-select
            v-model="generationForm.classIds"
            multiple
            filterable
            collapse-tags
          >
            <el-option
              v-for="item in filteredGenerationClasses"
              :key="item.id"
              :label="`${item.code} · ${item.name}`"
              :value="item.id"
            />
          </el-select>
        </el-form-item>
        <div class="form-grid three">
          <el-form-item
            :label="
              t('teachingTaskTemplate.administrativeClassesPerTeachingClass')
            "
          >
            <el-input-number
              v-model="generationForm.classesPerTask"
              :min="1"
              :max="10"
            />
          </el-form-item>
          <el-form-item :label="t('batchBusiness.startWeek')">
            <el-input-number
              v-model="generationForm.startWeek"
              :min="1"
              :max="30"
            />
          </el-form-item>
          <el-form-item :label="t('batchBusiness.endWeek')">
            <el-input-number
              v-model="generationForm.endWeek"
              :min="1"
              :max="30"
            />
          </el-form-item>
        </div>
        <el-form-item :label="t('teachingTaskTemplate.hoursPerWeek')">
          <el-input-number
            v-model="generationForm.weeklyHours"
            :min="1"
            :max="40"
          />
        </el-form-item>
        <div
          v-if="selectedGenerationCourse"
          :class="['hours-validation', { invalid: !generationHoursMatch }]"
        >
          <b>{{
            generationHoursMatch
              ? t("teachingTaskTemplate.hoursMatch")
              : t("teachingTaskTemplate.hoursDoNotMatch")
          }}</b>
          <span>
            {{
              t(
                "teachingTaskTemplate.weeksWeeksWeeklyHoursWeekTotalHoursExpectedHoursBelongInTheRegularTimetableAndPracticePracticalHoursAreScheduledSeparately",
                {
                  weeks: generationForm.endWeek - generationForm.startWeek + 1,
                  weekly: generationForm.weeklyHours,
                  total: generationPlannedHours,
                  expected: regularScheduleHours(selectedGenerationCourse),
                  practice: selectedGenerationCourse.practiceHours,
                },
              )
            }}
          </span>
        </div>
        <div class="generation-preview">
          {{
            t("teachingTaskTemplate.estimatedCountTeachingTaskDrafts", {
              count: generationGroupCount,
            })
          }}
        </div>
      </el-form>
      <template #footer>
        <el-button @click="generationDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button
          type="primary"
          :loading="generating"
          @click="generatePublicTasks"
          >{{ t("teachingTaskTemplate.generateTeachingTaskDrafts") }}</el-button
        >
      </template>
    </el-dialog>
  </div>
</template>
