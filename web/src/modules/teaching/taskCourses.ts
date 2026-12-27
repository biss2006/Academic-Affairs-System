import type { TaskCourse } from "./types/taskOptions";

export const regularScheduleHours = (course: TaskCourse) =>
  Math.max(
    0,
    Number(course?.totalHours ?? 0) - Number(course?.practiceHours ?? 0),
  );

export function courseMatches(
  item: TaskCourse,
  filters: { keyword: string; collegeId?: string; nature?: string },
) {
  const keyword = filters.keyword.trim().toLocaleLowerCase();
  return (
    (!keyword ||
      item.code.toLocaleLowerCase().includes(keyword) ||
      item.name.toLocaleLowerCase().includes(keyword)) &&
    (!filters.collegeId || item.collegeId === filters.collegeId) &&
    (!filters.nature || item.nature === filters.nature)
  );
}

export function plannedTaskHours({ startWeek, endWeek, weeklyHours }: {
  startWeek: number; endWeek: number; weeklyHours: number;
}) {
  return startWeek && endWeek && weeklyHours && endWeek >= startWeek
    ? (endWeek - startWeek + 1) * weeklyHours
    : 0;
}
