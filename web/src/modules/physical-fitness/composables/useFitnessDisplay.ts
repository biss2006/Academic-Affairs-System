import { getDisplayLocale } from "../../../i18n";
import { computed } from "vue";
import { useI18n } from "vue-i18n";
import { gradeCode, statusCode, type EnumValue } from "../records";

function statusType(status: EnumValue) {
  const code = statusCode(status);
  return code === 1 ? "success" : code === 4 ? "info" : "warning";
}
function gradeType(
  grade?: EnumValue,
): "success" | "primary" | "warning" | "danger" {
  const code = gradeCode(grade);
  return code === 4
    ? "success"
    : code === 3
      ? "primary"
      : code === 2
        ? "warning"
        : "danger";
}
function duration(value?: number) {
  if (value == null) return "—";
  const seconds = Math.round(Number(value));
  return `${Math.floor(seconds / 60)}′${String(seconds % 60).padStart(2, "0")}″`;
}
function formatDate(value?: string) {
  return value
    ? new Intl.DateTimeFormat(getDisplayLocale()).format(
        new Date(`${value}T00:00:00`),
      )
    : "—";
}
export function useFitnessDisplay() {
  const { t } = useI18n();
  const statusLabels = computed<Record<number, string>>(() => ({
    1: t("physicalFitnessScript.normal"),
    2: t("physicalFitnessScript.missing"),
    3: t("physicalFitnessScript.deferred"),
    4: t("physicalFitnessScript.exempt"),
  }));
  const gradeLabels = computed<Record<number, string>>(() => ({
    1: t("physicalFitnessScript.fail"),
    2: t("physicalFitnessScript.pass"),
    3: t("physicalFitnessScript.good"),
    4: t("physicalFitnessScript.excellent"),
  }));
  const itemLabels = computed<Record<number, string>>(() => ({
    3: "BMI",
    4: t("physicalFitnessScript.vitalCapacity"),
    5: t("physicalFitnessScript.message50MSprint"),
    6: t("physicalFitnessScript.sitAndReach"),
    7: t("physicalFitnessScript.standingLongJump"),
    8: t("physicalFitnessScript.strengthTest"),
    9: t("physicalFitnessScript.enduranceRun"),
  }));
  return { statusLabels, gradeLabels, itemLabels, statusType, gradeType, duration, formatDate };
}
