import { ref } from "vue";
import http, { apiErrorMessage } from "../../../api/http";

export interface Invigilator {
  id: string;
  teacherNumber?: string;
  name: string;
}

export function useInvigilators(selectedIdsForSession: () => string[] | undefined) {
  const teachers = ref<Invigilator[]>([]);
  const teacherOptionsLoading = ref(false);
  let teacherOptionsRequestId = 0;

  async function searchTeacherOptions(keyword = "") {
    const requestId = ++teacherOptionsRequestId;
    teacherOptionsLoading.value = true;
    try {
      const { data } = await http.get<{ items: Invigilator[] }>("/personnel/teachers", {
        params: {
          page: 1,
          pageSize: 50,
          teacherStatus: "Active",
          keyword: keyword.trim() || undefined,
        },
      });
      if (requestId !== teacherOptionsRequestId) return;
      const selectedIds = new Set(selectedIdsForSession() ?? []);
      const selected = teachers.value.filter((item) =>
        selectedIds.has(item.id),
      );
      teachers.value = [
        ...selected,
        ...data.items.filter((item) => !selectedIds.has(item.id)),
      ];
    } catch (error) {
      if (requestId === teacherOptionsRequestId) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (requestId === teacherOptionsRequestId)
        teacherOptionsLoading.value = false;
    }
  }
  function teacherOptionLabel(teacher: Invigilator) {
    return teacher.teacherNumber
      ? `${teacher.teacherNumber} · ${teacher.name}`
      : teacher.name;
  }

  return { teachers, teacherOptionsLoading, searchTeacherOptions, teacherOptionLabel };
}
