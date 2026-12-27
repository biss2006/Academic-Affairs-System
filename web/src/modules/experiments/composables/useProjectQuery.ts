import { computed, onMounted, onUnmounted, ref, shallowRef, type Ref } from "vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { defaultAcademicTermId, type AcademicTermLike } from "../../../utils/academicTerms";
import type { ExperimentOptions, ProjectRow, ProjectGroup } from "../types/projects";

export function useProjectQuery(isStudent: Readonly<Ref<boolean>>) {
  const loading = ref(false);
  const terms = ref<AcademicTermLike[]>([]);
  const termId = ref("");
  const projects = shallowRef<ProjectRow[]>([]);
  const total = ref(0);
  const page = ref(1);
  const pageSize = ref(20);
  const selectedProjectIds = ref<string[]>([]);
  function emptyOptions(): ExperimentOptions {
    return {
      tasks: [], colleges: [], scheduleEntries: [], classrooms: [], teachers: [], periods: [],
      tasksTruncated: false, scheduleEntriesTruncated: false,
    };
  }
  const options = shallowRef(emptyOptions());
  const modeFilter = ref("");
  const statusFilter = ref("");
  const offeringCollegeId = ref("");
  const courseKeyword = ref("");
  const classKeyword = ref("");
  const teacherKeyword = ref("");
  const taskKeyword = ref("");
  const projectGroups = computed(() => {
    const groups = new Map<string, ProjectGroup>();
    projects.value.forEach((project) => {
      const classKey = [...(project.classNames ?? [])].sort().join("|");
      const key = `${project.academicTermId}-${project.courseCode}-${classKey}`;
      const group: ProjectGroup = groups.get(key) ?? {
        key,
        termName: project.termName,
        courseCode: project.courseCode,
        courseName: project.courseName,
        classNames: project.classNames,
        taskNumbers: [],
        projects: [],
      };
      if (!group.taskNumbers.includes(project.taskNumber))
        group.taskNumbers.push(project.taskNumber);
      group.projects.push(project);
      groups.set(key, group);
    });
    return [...groups.values()];
  });
  let optionRequest: AbortController | undefined;
  let listRequest: AbortController | undefined;
  let disposed = false;
  onUnmounted(() => {
    disposed = true;
    optionRequest?.abort();
    listRequest?.abort();
  });

  async function loadOptions() {
    if (disposed || isStudent.value) return;
    optionRequest?.abort();
    optionRequest = new AbortController();
    const { signal } = optionRequest;
    try {
      const { data } = await http.get<ExperimentOptions>("/experiments/options", {
        signal,
        params: {
          academicTermId: termId.value || undefined,
          offeringCollegeId: offeringCollegeId.value || undefined,
          courseKeyword: courseKeyword.value.trim() || undefined,
        },
      });
      if (!signal.aborted) options.value = data;
    } catch (error) {
      if (signal.aborted) return;
      options.value = emptyOptions();
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function load() {
    if (disposed) return;
    listRequest?.abort();
    listRequest = new AbortController();
    const { signal } = listRequest;
    loading.value = true;
    try {
      if (isStudent.value) {
        const { data } = await http.get<ProjectRow[]>("/experiments/student", {
          signal, params: { academicTermId: termId.value || undefined },
        });
        if (signal.aborted) return;
        projects.value = data;
        total.value = data.length;
      } else {
        const { data } = await http.get<{ items: ProjectRow[]; total: number }>("/experiments/management", {
          signal,
          params: {
            academicTermId: termId.value || undefined,
            arrangementMode: modeFilter.value || undefined,
            status: statusFilter.value || undefined,
            offeringCollegeId: offeringCollegeId.value || undefined,
            courseKeyword: courseKeyword.value.trim() || undefined,
            classKeyword: classKeyword.value.trim() || undefined,
            teacherKeyword: teacherKeyword.value.trim() || undefined,
            taskKeyword: taskKeyword.value.trim() || undefined,
            page: page.value,
            pageSize: pageSize.value,
          },
        });
        if (signal.aborted) return;
        projects.value = data.items;
        total.value = data.total;
      }
    } catch (error) {
      if (signal.aborted) return;
      projects.value = [];
      total.value = 0;
      ElMessage.error(apiErrorMessage(error));
    } finally {
      if (!signal.aborted) loading.value = false;
    }
  }

  async function searchTaskOptions() {
    page.value = 1;
    selectedProjectIds.value = [];
    await Promise.all([loadOptions(), load()]);
  }

  async function changePage(nextPage: number) {
    page.value = nextPage;
    selectedProjectIds.value = [];
    await load();
  }

  async function changePageSize(size: number) {
    pageSize.value = size;
    await changePage(1);
  }

  const startup = new AbortController();
  onUnmounted(() => startup.abort());
  onMounted(async () => {
    try {
      const { data } = await http.get<AcademicTermLike[]>("/base-data/terms", { signal: startup.signal });
      if (disposed) return;
      terms.value = data;
      termId.value = defaultAcademicTermId(terms.value) ?? "";
    } catch (error) {
      if (disposed) return;
      ElMessage.error(apiErrorMessage(error));
    }
    await searchTaskOptions();
  });

  return {
    loading, terms, termId, projects, projectGroups, total, page, pageSize, selectedProjectIds,
    options, modeFilter, statusFilter, offeringCollegeId, courseKeyword, classKeyword,
    teacherKeyword, taskKeyword, load, searchTaskOptions, changePage, changePageSize,
  };
}
