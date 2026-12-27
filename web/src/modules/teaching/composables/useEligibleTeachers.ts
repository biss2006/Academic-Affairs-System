import { onBeforeUnmount, ref } from "vue";
import http, { apiErrorMessage } from "../../../api/http";

interface EligibleTeacher {
  teacherId: string;
  name: string;
  title?: string;
  teacherNumber: string;
  collegeName: string;
}

export function useEligibleTeachers(selection: () => { academicTermId?: string; courseId?: string }) {
  const teachers = ref<EligibleTeacher[]>([]);
  let version = 0;

  function clear() {
    version++;
    teachers.value = [];
  }

  async function load() {
    clear();
    const request = version;
    const { academicTermId, courseId } = selection();
    if (!academicTermId || !courseId) return;
    try {
      const { data } = await http.get<EligibleTeacher[]>("/teacher-course-applications/eligible", {
        params: { academicTermId, courseId },
      });
      if (request === version) teachers.value = data;
    } catch (error) {
      if (request === version) ElMessage.error(apiErrorMessage(error));
    }
  }

  onBeforeUnmount(clear);
  return { teachers, load, clear };
}
