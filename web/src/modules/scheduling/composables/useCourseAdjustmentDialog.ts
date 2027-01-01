import { useI18n } from "vue-i18n"
import { computed, reactive, ref } from "vue"
import http, { apiErrorMessage } from "../../../api/http"

export type CourseAdjustmentDialogProps = { tasks: any[]; weekdayLabel: (day: number) => string }

export function useCourseAdjustmentDialog(props: Readonly<CourseAdjustmentDialogProps>, emit: (event: 'created') => void) {
  const { t } = useI18n();
  const dialog = ref(false);
  const sessionOptions = ref<any[]>([]);
  const classrooms = ref<any[]>([]);
  const periods = ref<any[]>([]);
  const hasConfiguredPeriods = ref(false);
  const sessionTask = ref<any>(null);
  const sessionLoading = ref(false);
  const creating = ref(false);
  const substituteTeachers = ref<{ id: string; name: string; teacherNumber: string }[]>([]);
  const substituteTeachersLoading = ref(false);
  let sessionRequest = 0;
  const form = reactive({
    teachingTaskId: undefined as string | undefined,
    sourceKey: undefined as string | undefined,
    type: "Reschedule" as string,
    reason: "",
    submit: true,
    targetDate: "" as string,
    startPeriod: undefined as number | undefined,
    classroomId: undefined as string | undefined,
    substituteTeacherId: undefined as string | undefined,
  });

  const sourceRequired = computed(() =>
    ["Reschedule", "Cancel", "Makeup"].includes(form.type),
  );
  const selectedSession = computed(() =>
    sessionOptions.value.find((item) => sessionKey(item) === form.sourceKey),
  );

  const periodOptions = computed(() => {
    const duration = selectedSession.value?.periodCount ?? 1;
    if (hasConfiguredPeriods.value) {
      const enabled = new Set(periods.value.map((item) => item.periodNumber));
      return periods.value.filter((item) =>
        Array.from({ length: duration }, (_, offset) => item.periodNumber + offset)
          .every((period) => enabled.has(period)),
      ).map((item) => ({
        value: item.periodNumber,
        label: t("adjustmentBatch.periodNumberNameStartEnd", {
          number: item.periodNumber,
          name: item.name,
          start: item.startsAt,
          end: item.endsAt,
        }),
      }));
    }
    return Array.from({ length: Math.max(0, 13 - duration) }, (_, i) => ({
      value: i + 1,
      label: t("adjustmentBatch.periodNumber", { number: i + 1 }),
    }));
  });

  function sessionKey(session: any) {
    return `${session.scheduleEntryId}:${session.week}`;
  }

  function sessionLabel(session: any) {
    const end = session.startPeriod + session.periodCount - 1;
    const room = session.classroomName
      ? ` · ${session.buildingName ?? ""}${session.classroomName}`
      : ` · ${t("adjustmentBatch.noFixedClassroom")}`;
    return t("adjustmentBatch.weekWeekDateDayPeriodsStartEndRoom", {
      week: session.week,
      date: session.date,
      day: props.weekdayLabel(session.dayOfWeek),
      start: session.startPeriod,
      end,
      room,
    });
  }

  function openCreate() {
    Object.assign(form, {
      teachingTaskId: undefined,
      sourceKey: undefined,
      type: "Reschedule",
      reason: "",
      submit: true,
      targetDate: "",
      startPeriod: undefined,
      classroomId: undefined,
      substituteTeacherId: undefined,
    });
    dialog.value = true;
    void loadSessionOptions();
  }

  async function loadSessionOptions() {
    const request = ++sessionRequest;
    sessionOptions.value = [];
    classrooms.value = [];
    periods.value = [];
    hasConfiguredPeriods.value = false;
    sessionTask.value = null;
    form.sourceKey = undefined;
    changeTarget();
    sessionLoading.value = false;
    if (!form.teachingTaskId || !sourceRequired.value) return;
    sessionLoading.value = true;
    try {
      const data = (
        await http.get(
          `/course-adjustments/tasks/${form.teachingTaskId}/session-options`,
        )
      ).data;
      if (request !== sessionRequest) return;
      sessionTask.value = data.task;
      sessionOptions.value = data.sessions;
      classrooms.value = data.classrooms;
      periods.value = data.periods;
      hasConfiguredPeriods.value = data.hasConfiguredPeriods;
    } catch (error) {
      if (request === sessionRequest) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === sessionRequest) sessionLoading.value = false;
    }
  }

  function selectSession() {
    if (!periodOptions.value.some((option) => option.value === form.startPeriod))
      form.startPeriod = undefined;
  }

  async function submit() {
    if (creating.value || sessionLoading.value) return;
    if (!form.teachingTaskId) {
      ElMessage.warning(t("adjustmentBatch.selectATeachingClass"));
      return;
    }
    if (sourceRequired.value && !selectedSession.value) {
      ElMessage.warning(t("adjustmentBatch.selectTheOriginalClassSession"));
      return;
    }
    if (selectedSession.value?.hasExistingAdjustment) {
      ElMessage.warning(
        t(
          "adjustmentBatch.thisSessionAlreadyHasAnAdjustmentSelectAnotherSession",
        ),
      );
      return;
    }
    if (showTarget(form.type) && !form.targetDate) {
      ElMessage.warning(t("adjustmentBatch.selectATargetDate"));
      return;
    }
    if (showTarget(form.type) && !form.startPeriod) {
      ElMessage.warning(t("adjustmentBatch.selectATargetPeriod"));
      return;
    }
    if (!form.reason.trim()) {
      ElMessage.warning(t("adjustmentBatch.enterAReasonForTheRequest"));
      return;
    }
    if (showSub(form.type) && !form.substituteTeacherId) {
      ElMessage.warning(t("adjustmentBatch.selectASubstituteTeacher"));
      return;
    }
    creating.value = true;
    const sendForReview = form.submit;
    try {
      await http.post("/course-adjustments", {
        teachingTaskId: form.teachingTaskId,
        type: form.type,
        reason: form.reason.trim(),
        submit: sendForReview,
        sourceScheduleEntryId: sourceRequired.value ? selectedSession.value?.scheduleEntryId : undefined,
        sourceWeek: sourceRequired.value ? selectedSession.value?.week : undefined,
        targetDate: showTarget(form.type) ? form.targetDate : undefined,
        startPeriod: showTarget(form.type) ? form.startPeriod : undefined,
        classroomId: showTarget(form.type) ? form.classroomId || undefined : undefined,
        substituteTeacherId: showSub(form.type) ? form.substituteTeacherId : undefined,
      });
      dialog.value = false;
      ElMessage.success(t(sendForReview ? "adjustmentBatch.requestSubmitted" : "adjustmentBatch.draftSaved"));
      emit("created");
    } catch (e) {
      ElMessage.error(apiErrorMessage(e));
    } finally {
      creating.value = false;
    }
  }

  async function loadSubstituteTeachers() {
    if (substituteTeachersLoading.value) return;
    substituteTeachersLoading.value = true;
    try {
      substituteTeachers.value = (await http.get("/course-adjustments/substitute-teacher-options")).data;
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      substituteTeachersLoading.value = false;
    }
  }

  function changeType() {
    changeTarget();
    form.substituteTeacherId = undefined;
    if (showSub(form.type)) {
      void loadSubstituteTeachers();
      void loadSessionOptions();
    } else if (form.teachingTaskId && !sessionTask.value && !sessionLoading.value)
      void loadSessionOptions();
  }

  function changeTarget() {
    form.targetDate = "";
    form.startPeriod = undefined;
    form.classroomId = undefined;
  }
  function showTarget(type: string) {
    return type === "Reschedule" || type === "Makeup";
  }
  function showSub(type: string) {
    return type === "Substitute";
  }

  return {
    t, dialog, sessionOptions, classrooms, sessionTask, sessionLoading, creating, substituteTeachers,
    substituteTeachersLoading, form, sourceRequired, selectedSession, periodOptions, sessionKey,
    sessionLabel, openCreate, loadSessionOptions, selectSession, submit, loadSubstituteTeachers,
    changeType, showTarget, showSub,
  }
}
