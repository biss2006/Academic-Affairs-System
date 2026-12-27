import { onMounted, onUnmounted, ref } from "vue";
import { getDisplayLocale } from "../../../i18n";

export function serverUtcTime(value: string | null | undefined) {
  if (!value) return Number.NaN;
  const normalized = /(?:Z|[+-]\d{2}:\d{2})$/i.test(value)
    ? value
    : `${value}Z`;
  return new Date(normalized).getTime();
}

export function formatServerTime(value: string) {
  return new Date(serverUtcTime(value)).toLocaleTimeString(getDisplayLocale(), {
    hour: "2-digit",
    minute: "2-digit",
  });
}

export function useCheckInClock() {
  const now = ref(Date.now());
  let timer: number | undefined;
  onMounted(() => {
    timer = window.setInterval(() => {
      now.value = Date.now();
    }, 1000);
  });
  onUnmounted(() => window.clearInterval(timer));

  function remainingTime(end: string) {
    const remaining = serverUtcTime(end) - now.value;
    if (!(remaining > 0)) return null;
    return {
      minutes: Math.floor(remaining / 60000),
      seconds: String(Math.floor((remaining % 60000) / 1000)).padStart(2, "0"),
    };
  }

  return { now, remainingTime };
}
