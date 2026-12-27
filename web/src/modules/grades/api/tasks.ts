import http from "../../../api/http";
import type { GradeTask, TaskFilters } from "../types/tasks";

export const taskPageSize = 12;

export async function queryGradeTasks(filters: TaskFilters, page: number, sheetId?: string, taskId?: string) {
  const criteria = sheetId || taskId ? { sheetId, taskId } : {
    academicTermId: filters.termId,
    status: filters.status,
    keyword: filters.taskKeyword.trim() || undefined,
    teacherKeyword: filters.teacherKeyword.trim() || undefined,
    classKeyword: filters.classKeyword.trim() || undefined,
    isArchived: filters.archiveFilter,
  };
  const { data } = await http.get<{ items: GradeTask[]; total: number }>("/grades/sheets", {
    params: { ...criteria, page, pageSize: taskPageSize },
  });
  return data;
}
