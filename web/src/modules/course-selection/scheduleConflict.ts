export interface CourseSchedule {
  dayOfWeek: number;
  startPeriod: number;
  periodCount: number;
  startWeek: number;
  endWeek: number;
  weekPattern: string;
}

function includesWeek(schedule: CourseSchedule, week: number) {
  return (
    schedule.weekPattern === "All" ||
    (schedule.weekPattern === "Odd" && week % 2 === 1) ||
    (schedule.weekPattern === "Even" && week % 2 === 0)
  );
}

export function schedulesOverlap(first: CourseSchedule, second: CourseSchedule) {
  if (first.dayOfWeek !== second.dayOfWeek) return false;
  const periodsOverlap =
    first.startPeriod < second.startPeriod + second.periodCount &&
    second.startPeriod < first.startPeriod + first.periodCount;
  if (!periodsOverlap) return false;
  const startWeek = Math.max(first.startWeek, second.startWeek);
  const endWeek = Math.min(first.endWeek, second.endWeek);
  for (let week = startWeek; week <= endWeek; week += 1) {
    if (includesWeek(first, week) && includesWeek(second, week)) return true;
  }
  return false;
}
