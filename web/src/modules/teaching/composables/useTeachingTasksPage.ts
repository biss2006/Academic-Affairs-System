import { useI18n } from "vue-i18n"
import { computed, onMounted, reactive, ref } from "vue"
import http, { apiErrorMessage } from "../../../api/http"
import MoodleBatchDialogs from "../components/MoodleBatchDialogs.vue"
import { useCursorPaging } from "../../../composables/useCursorPaging"
import TeachingTaskEditor from "../components/TeachingTaskEditor.vue"
import PublicTaskGenerator from "../components/PublicTaskGenerator.vue"
import { useAuthStore } from "../../../stores/auth"
import { defaultAcademicTermId } from "../../../utils/academicTerms"

import { useRoute } from "vue-router"

export function useTeachingTasksPage() {
  const route = useRoute();
  const { t } = useI18n();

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
  const editor = ref<InstanceType<typeof TeachingTaskEditor>>();
  const generator = ref<InstanceType<typeof PublicTaskGenerator>>();
  const moodleDialog = ref(false);
  const moodleBatch = ref<InstanceType<typeof MoodleBatchDialogs>>();
  const moodleSaving = ref(false);
  const moodleAvailable = ref(false);
  const moodleTeacherSync = ref(false);
  const moodleStudentSync = ref(false);
  const moodleTask = ref<any>(null);
  const moodleUrl = ref("");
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
  const { cursors, nextCursor, hasMore, nextPage, previousPage, resetCursor } =
    useCursorPaging(query, loading, load);
  const statusLabels = computed<Record<string, string>>(() => ({
    Draft: t("teachingTasksScript.draft"),
    Published: t("teachingTasksScript.published"),
    Closed: t("teachingTasksScript.archived"),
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
    const requestedTerm = route.query.academicTermId;
    query.academicTermId = typeof requestedTerm === "string" && terms.value.some(term => term.id === requestedTerm)
      ? requestedTerm : defaultAcademicTermId(terms.value);
    if (typeof route.query.keyword === "string") query.keyword = route.query.keyword.slice(0, 100);
    await load();
    if (route.query.setup === "generate" && requestedTerm && query.academicTermId === requestedTerm && canGeneratePublic.value)
      generator.value?.openGeneration();
  });

  return {
    t, isSuperAdmin, isAcademicAdmin, canGeneratePublic, loading, rows, total, editor, generator,
    moodleDialog, moodleBatch, moodleSaving, moodleAvailable, moodleTeacherSync, moodleStudentSync,
    moodleTask, moodleUrl, selectedRows, terms, courses, majors, query, cursors, hasMore, nextPage,
    previousPage, resetCursor, statusLabels, availableClasses, manageableCourses, courseColleges,
    selectedDraftRows, selectedPublishedRows, moodleBatchLoading, moodleBatchTargets,
    moodleStudentTargets, syncMoodleStudentsBatch, createMoodleBatch, selectedClosedRows,
    responsibilityText, canManageRow, editMoodle, syncMoodleStudents, syncMoodleTeachers,
    createMoodle, copyMoodle, saveMoodle, rowSelectable, onTaskSelectionChanged, load, resetFilters,
    remove, publish, closeTask, unarchive, batchAction,
  }
}
