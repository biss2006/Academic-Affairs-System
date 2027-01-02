import ScheduleEntryDialog from "../components/ScheduleEntryDialog.vue"
import SchedulePlanDialogs from "../components/SchedulePlanDialogs.vue"
import ConstraintDialogs from "../components/ConstraintDialogs.vue"
import { useAutoSchedule } from "../composables/useAutoSchedule"
import { useSchedulePublication } from "../composables/useSchedulePublication"
import type { SchedulePeriod } from "../types/period"
import { useI18n } from "vue-i18n"
import { computed, onBeforeUnmount, onMounted, reactive, ref, useTemplateRef } from "vue"
import http, { apiErrorMessage } from "../../../api/http"
import { defaultAcademicTermId } from "../../../utils/academicTerms"

import { useRoute } from "vue-router"

export function useSchedulesPage() {
  const route = useRoute();
  const { t } = useI18n();

  const plans = ref<any[]>([]);
  const selected = ref<any | null>(null);
  const terms = ref<any[]>([]);
  const tasks = ref<any[]>([]);
  const classrooms = ref<any[]>([]);
  const campuses = ref<any[]>([]);
  const buildings = ref<any[]>([]);
  const timeSlots = ref<SchedulePeriod[]>([]);
  const constraints = ref<any[]>([]);
  const loading = ref(false);
  const detailLoading = ref(false);
  const constraintEditor = useTemplateRef<InstanceType<typeof ConstraintDialogs>>("constraintEditor");
  const planEditor = ref<InstanceType<typeof SchedulePlanDialogs>>();
  const entryEditor = ref<InstanceType<typeof ScheduleEntryDialog>>();
  const settingsDrawer = ref(false);
  const settingsTab = ref("time");
  const keyword = ref("");
  const termId = ref<string | undefined>();
  const optimizationSettings = ref<Record<string, number>>({});
  const settingsTermId = ref<string>();
  const settingsFailed = ref(false);
  let schedulingSettingsRequest = 0;
  const constraintFilters = reactive({
    keyword: "",
    collegeId: undefined as string | undefined,
    schedulingMode: undefined as string | undefined,
    classroomMode: undefined as string | undefined,
    constraintState: undefined as string | undefined,
  });

  const weekdays = computed(() => [
    { value: 1, label: t("schedulesScript.monday") },
    { value: 2, label: t("schedulesScript.tuesday") },
    { value: 3, label: t("schedulesScript.wednesday") },
    { value: 4, label: t("schedulesScript.thursday") },
    { value: 5, label: t("schedulesScript.friday") },
    { value: 6, label: t("schedulesScript.saturday") },
    { value: 7, label: t("schedulesScript.sunday") },
  ]);
  const periods = computed(() => {
    const configured = timeSlots.value
      .filter((item) => item.isEnabled)
      .map((item) => item.periodNumber);
    return configured.length
      ? configured
      : Array.from({ length: 12 }, (_, index) => index + 1);
  });
  const statusLabels = computed<Record<string, string>>(() => ({
    Draft: t("schedulesScript.draft"),
    Published: t("schedulesScript.published"),
    Archived: t("schedulesScript.archived"),
  }));
  const patternLabels = computed<Record<string, string>>(() => ({
    All: t("schedulesScript.everyWeek"),
    Odd: t("schedulesScript.oddWeeks"),
    Even: t("schedulesScript.evenWeeks"),
  }));
  const isDraft = computed(() => selected.value?.status === "Draft");
  const { autoJob, autoLoading, autoProgress, autoProgressStatus, autoStatusText,
    autoSchedule, clearAutoSchedulePoll, resumeAutoSchedule } = useAutoSchedule(
    () => selected.value?.id,
    async (planId) => {
      await loadDetail(planId, false);
      const summary = plans.value.find((item) => item.id === planId);
      if (summary && selected.value?.id === planId) summary.entryCount = selected.value.entries.length;
    },
  );
  const {
    publishJob, publishLoading, publishProgress, publishProgressStatus, publishStatusText,
    clearPublishPoll, resumePublish, publishPlan,
  } = useSchedulePublication(() => selected.value?.id, () => loadPlans());
  const scheduleJobLoading = computed(
    () => autoLoading.value || publishLoading.value,
  );
  const constraintColleges = computed(() => {
    const result = new Map<string, string>();
    constraints.value.forEach((item) =>
      result.set(item.collegeId, item.collegeName),
    );
    return [...result]
      .map(([id, name]) => ({ id, name }))
      .sort((a, b) => a.name.localeCompare(b.name, "zh-CN"));
  });
  const filteredConstraints = computed(() => {
    const text = constraintFilters.keyword.trim().toLowerCase();
    return constraints.value.filter((item) => {
      const matchesKeyword =
        !text ||
        [
          item.taskNumber,
          item.name,
          item.courseCode,
          item.courseName,
          ...item.teacherNames,
        ].some((value) => String(value).toLowerCase().includes(text));
      const matchesCollege =
        !constraintFilters.collegeId ||
        item.collegeId === constraintFilters.collegeId;
      const matchesMode =
        !constraintFilters.schedulingMode ||
        item.schedulingMode === constraintFilters.schedulingMode;
      const matchesClassroom =
        !constraintFilters.classroomMode ||
        (constraintFilters.classroomMode === "required"
          ? item.requiresClassroom
          : !item.requiresClassroom);
      const matchesState =
        !constraintFilters.constraintState ||
        (constraintFilters.constraintState === "custom"
          ? item.hasCustomConstraint
          : !item.hasCustomConstraint);
      return (
        matchesKeyword &&
        matchesCollege &&
        matchesMode &&
        matchesClassroom &&
        matchesState
      );
    });
  });
  const filteredEntries = computed(() => {
    const text = keyword.value.trim().toLowerCase();
    if (!text) return selected.value?.entries ?? [];
    return (selected.value?.entries ?? []).filter((entry: any) =>
      [
        entry.taskNumber,
        entry.taskName,
        entry.courseCode,
        entry.courseName,
        entry.classroomName,
        ...entry.teacherNames,
        ...entry.classNames,
      ].some((value) => String(value).toLowerCase().includes(text)),
    );
  });

  function entriesAt(day: number, period: number) {
    return filteredEntries.value.filter(
      (entry: any) => entry.dayOfWeek === day && entry.startPeriod === period,
    );
  }

  function timeLabel(period: number) {
    const slot = timeSlots.value.find((item) => item.periodNumber === period);
    return slot
      ? `${slot.startsAt}—${slot.endsAt}`
      : t("schedulesScript.period", { period });
  }

  async function loadSchedulingSettings() {
    if (disposed) return;
    const selectedTerm = termId.value;
    const request = ++schedulingSettingsRequest;
    if (settingsTermId.value !== selectedTerm) {
      timeSlots.value = [];
      constraints.value = [];
      tasks.value = [];
    }
    settingsTermId.value = undefined;
    settingsFailed.value = false;
    if (!selectedTerm) return;
    try {
      const [timeRes, constraintRes, optimizationRes] = await Promise.all([
        http.get("/schedules/time-slots", {
          params: { academicTermId: selectedTerm },
        }),
        http.get("/schedules/constraints", {
          params: { academicTermId: selectedTerm },
        }),
        http.get("/schedules/optimization-settings", {
          params: { academicTermId: selectedTerm },
        }),
      ]);
      if (request !== schedulingSettingsRequest || termId.value !== selectedTerm)
        return;
      timeSlots.value = timeRes.data;
      constraints.value = constraintRes.data;
      tasks.value = constraintRes.data.filter(
        (item: any) => item.schedulingMode === "Standard",
      );
      optimizationSettings.value = optimizationRes.data;
      settingsTermId.value = selectedTerm;
    } catch (error) {
      if (request === schedulingSettingsRequest) {
        settingsFailed.value = true;
        ElMessage.error(apiErrorMessage(error));
      }
    }
  }

  async function changeTerm() {
    detailRequest++;
    detailLoading.value = false;
    clearAutoSchedulePoll();
    autoJob.value = null;
    clearPublishPoll();
    selected.value = null;
    plans.value = [];
    await Promise.all([loadPlans(false), loadSchedulingSettings()]);
  }

  function resetConstraintFilters() {
    Object.assign(constraintFilters, {
      keyword: "",
      collegeId: undefined,
      schedulingMode: undefined,
      classroomMode: undefined,
      constraintState: undefined,
    });
  }

  function openManualHandling() {
    settingsTab.value = "constraints";
    settingsDrawer.value = true;
  }

  let plansRequest = 0;
  let detailRequest = 0;

  async function loadPlans(keepSelection = true) {
    if (disposed) return;
    const request = ++plansRequest;
    loading.value = true;
    try {
      const response = (
        await http.get("/schedules/plans", {
          params: { academicTermId: termId.value },
        })
      ).data;
      if (request !== plansRequest) return;
      plans.value = response;
      const id =
        keepSelection && selected.value ? selected.value.id : plans.value[0]?.id;
      if (id && plans.value.some((item) => item.id === id)) {
        await loadDetail(id);
      } else {
        selected.value = null;
        clearAutoSchedulePoll();
        autoJob.value = null;
        clearPublishPoll();
      }
    } catch (error) {
      if (request === plansRequest) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === plansRequest) loading.value = false;
    }
  }

  async function loadDetail(id: string, resumeJob = true) {
    if (disposed) return;
    const request = ++detailRequest;
    detailLoading.value = true;
    try {
      const { data } = await http.get(`/schedules/plans/${id}`);
      if (request !== detailRequest) return;
      selected.value = data;
      if (resumeJob && selected.value.status === "Draft") {
        await Promise.all([resumeAutoSchedule(id), resumePublish(id)]);
      } else if (resumeJob) {
        clearAutoSchedulePoll();
        autoJob.value = null;
        await resumePublish(id);
      }
    } catch (error) {
      if (request === detailRequest) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === detailRequest) detailLoading.value = false;
    }
  }

  async function refreshPlans(id?: string) {
    await loadPlans(false);
    if (id && selected.value?.id !== id) await loadDetail(id);
  }

  async function deletePlan() {
    try {
      await ElMessageBox.confirm(
        t("schedulesScript.deleteThisDraftAndAllSchedulingEntries"),
        t("schedulesScript.deleteSchedulingDraft"),
        {
          type: "warning",
        },
      );
      await http.delete(`/schedules/plans/${selected.value.id}`);
      await loadPlans(false);
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function preflightSchedule() {
    try {
      const { data } = await http.get(
        `/schedules/plans/${selected.value.id}/preflight`,
      );
      const message = data.unscheduledTasks
        ? t("schedulesScript.unscheduled", {
            count: data.unscheduledTasks,
            messages: data.messages.join("\n"),
          })
        : t(
            "schedulesScript.theDraftCoversAllTeachingClassesRequiringScheduling",
          );
      await ElMessageBox.alert(
        message,
        t("schedulesScript.checkTitle", {
          scheduled: data.scheduledTasks,
          total: data.totalTasks,
        }),
        { confirmButtonText: t("schedulesScript.ok") },
      );
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function deleteEntry(entry: any) {
    try {
      await ElMessageBox.confirm(
        t("schedulesScript.remove", { name: entry.taskName }),
        t("schedulesScript.removeScheduleEntry"),
        {
          type: "warning",
        },
      );
      await http.delete(
        `/schedules/plans/${selected.value.id}/entries/${entry.id}`,
      );
      await loadDetail(selected.value.id);
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  let disposed = false;
  onMounted(async () => {
    const [termRes, classroomRes, campusRes, buildingRes] = await Promise.all([
      http.get("/base-data/terms"),
      http.get("/base-data/classrooms"),
      http.get("/base-data/campuses"),
      http.get("/base-data/buildings"),
    ]);
    if (disposed) return;
    terms.value = termRes.data;
    classrooms.value = classroomRes.data.filter((item: any) => item.isEnabled);
    campuses.value = campusRes.data.filter((item: any) => item.isEnabled);
    buildings.value = buildingRes.data.filter((item: any) => item.isEnabled);
    const requestedTerm = route.query.academicTermId;
    termId.value = typeof requestedTerm === "string" && terms.value.some(term => term.id === requestedTerm)
      ? requestedTerm : defaultAcademicTermId(terms.value);
    if (typeof route.query.keyword === "string") keyword.value = route.query.keyword.slice(0, 100);
    await Promise.all([loadPlans(false), loadSchedulingSettings()]);
    if (route.query.setup === "time" && requestedTerm && termId.value === requestedTerm)
      settingsDrawer.value = true;
  });

  onBeforeUnmount(() => {
    disposed = true;
    clearAutoSchedulePoll();
    schedulingSettingsRequest++;
    plansRequest++;
    detailRequest++;
  });

  const scheduleSettingsDrawer = {
    t, timeSlots, constraints, constraintEditor, settingsDrawer, settingsTab, termId,
    optimizationSettings, settingsTermId, settingsFailed, constraintFilters, constraintColleges,
    filteredConstraints, loadSchedulingSettings, resetConstraintFilters,
  }

  return {
    t, plans, selected, terms, tasks, classrooms, campuses, buildings, constraints, detailLoading,
    planEditor, entryEditor, settingsDrawer, keyword, termId, weekdays, periods,
    statusLabels, patternLabels, isDraft, autoJob, autoLoading, autoProgress, autoProgressStatus,
    autoStatusText, autoSchedule, publishJob, publishLoading, publishProgress, publishProgressStatus,
    publishStatusText, publishPlan, scheduleJobLoading, filteredConstraints, entriesAt, timeLabel,
    loadSchedulingSettings, changeTerm, openManualHandling, loadDetail, refreshPlans, deletePlan,
    preflightSchedule, deleteEntry, scheduleSettingsDrawer,
  }
}
