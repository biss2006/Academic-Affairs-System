import type { Ref } from "vue";
import { useI18n } from "vue-i18n";
import { getDisplayLocale } from "../i18n";

interface TimeSlot { periodNumber: number; startsAt: string; endsAt: string }
interface SessionPeriod { startPeriod: number; periodCount: number }
interface Classroom { name: string; capacity: number; buildingName: string }

export function useExamDisplay(timeSlots: Ref<TimeSlot[]>) {
  const { t } = useI18n();
function timeText(startsAt: string) {
  return new Date(startsAt).toLocaleTimeString(getDisplayLocale(), {
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  });
}
function dateOnlyText(value: string) {
  if (!value) return "";
  return new Intl.DateTimeFormat(getDisplayLocale(), {
    month: "2-digit",
    day: "2-digit",
    weekday: "short",
  }).format(new Date(value));
}
function periodLabel(session: SessionPeriod) {
  const end = session.startPeriod + session.periodCount - 1;
  const startSlot = timeSlots.value.find(
    (s) => s.periodNumber === session.startPeriod,
  );
  const endSlot = timeSlots.value.find((s) => s.periodNumber === end);
  const timeRange =
    startSlot && endSlot ? `${startSlot.startsAt}—${endSlot.endsAt}` : "";
  return t("examsScript.periodRange", {
    start: session.startPeriod,
    end,
    time: timeRange ? " · " + timeRange : "",
  });
}

function periodOptions() {
  const max =
    timeSlots.value.length > 0
      ? timeSlots.value[timeSlots.value.length - 1].periodNumber
      : 12;
  return Array.from({ length: max }, (_, i) => ({
    value: i + 1,
    label: t("examsScript.period", { number: i + 1 }),
  }));
}
function periodCountOptions() {
  return [1, 2, 3, 4].map((n) => ({
    value: n,
    label: t("examsScript.subperiod", { number: n }),
  }));
}
function classroomLabel(room: Classroom) {
  return t("examsScript.room", {
    name: room.name,
    capacity: room.capacity,
    building: room.buildingName,
  });
}

  return { timeText, dateOnlyText, periodLabel, periodOptions, periodCountOptions, classroomLabel };
}
