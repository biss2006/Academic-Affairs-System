<script setup lang="ts">
import SchedulePlanDialogs from "../components/SchedulePlanDialogs.vue";
import ConstraintDialogs from "../components/ConstraintDialogs.vue";
import { useAutoSchedule } from "../composables/useAutoSchedule";
import { useSchedulePublication } from "../composables/useSchedulePublication";
import SchedulePeriods from "../components/SchedulePeriods.vue";
import ScheduleOptimization from "../components/ScheduleOptimization.vue";
import type { SchedulePeriod } from "../types/period";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onBeforeUnmount, onMounted, reactive, ref } from "vue";
import {
  CopyDocument,
  EditPen,
  Plus,
  Promotion,
  Refresh,
  Search,
  Setting,
} from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from "../../../utils/academicTerms";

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
const constraintEditor = ref<InstanceType<typeof ConstraintDialogs>>();
const planEditor = ref<InstanceType<typeof SchedulePlanDialogs>>();
const entryDialog = ref(false);
const settingsDrawer = ref(false);
const settingsTab = ref("time");
const editingEntryId = ref("");
const keyword = ref("");
const termId = ref<string | undefined>();
const entryForm = reactive<Record<string, any>>({});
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
const selectedTaskConstraint = computed(() =>
  constraints.value.find((item) => item.id === entryForm.teachingTaskId),
);
const entryClassrooms = computed(() =>
  classrooms.value.filter(
    (room) =>
      (entryForm.kind === "Experiment" ||
        !selectedTaskConstraint.value?.requiredCampusId ||
        room.campusId === selectedTaskConstraint.value.requiredCampusId) &&
      (entryForm.kind === "Experiment" ||
        !selectedTaskConstraint.value?.requiredBuildingId ||
        room.buildingId === selectedTaskConstraint.value.requiredBuildingId) &&
      (entryForm.kind === "Experiment" ||
        !selectedTaskConstraint.value?.allowedClassroomIds?.length ||
        selectedTaskConstraint.value.allowedClassroomIds.includes(room.id)) &&
      (entryForm.kind !== "Experiment" ||
        !selectedTaskConstraint.value?.experimentRequiredCampusId ||
        room.campusId ===
          selectedTaskConstraint.value.experimentRequiredCampusId) &&
      (entryForm.kind !== "Experiment" ||
        !selectedTaskConstraint.value?.experimentRequiredBuildingId ||
        room.buildingId ===
          selectedTaskConstraint.value.experimentRequiredBuildingId) &&
      (entryForm.kind !== "Experiment" ||
        !selectedTaskConstraint.value?.allowedExperimentClassroomIds?.length ||
        selectedTaskConstraint.value.allowedExperimentClassroomIds.includes(
          room.id,
        )),
  ),
);
const entryWeekdays = computed(() => {
  const allowedDays = selectedTaskConstraint.value?.allowedDayOfWeeks ?? [];
  return allowedDays.length
    ? weekdays.value.filter((day) => allowedDays.includes(day.value))
    : weekdays.value;
});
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

function openEntry(entry?: any, day?: number, period?: number) {
  editingEntryId.value = entry?.id ?? "";
  Object.assign(entryForm, {
    teachingTaskId: entry?.teachingTaskId,
    kind: entry?.kind ?? "Lecture",
    classroomId: entry?.classroomId,
    dayOfWeek: entry?.dayOfWeek ?? day ?? 1,
    startPeriod: entry?.startPeriod ?? period ?? 1,
    periodCount: entry?.periodCount ?? 2,
    startWeek: entry?.startWeek ?? 1,
    endWeek: entry?.endWeek ?? 16,
    weekPattern: entry?.weekPattern ?? "All",
    notes: entry?.notes ?? "",
  });
  entryDialog.value = true;
}

function changeEntryTask() {
  if (editingEntryId.value) return;
  const task = selectedTaskConstraint.value;
  if (!task) return;
  entryForm.startWeek = task.startWeek;
  entryForm.endWeek = task.endWeek;
  if (
    task.allowedDayOfWeeks?.length &&
    !task.allowedDayOfWeeks.includes(entryForm.dayOfWeek)
  ) {
    entryForm.dayOfWeek = task.allowedDayOfWeeks[0];
  }
  if (task.requiresClassroom === false && entryForm.kind !== "Experiment") {
    entryForm.classroomId = null;
    return;
  }
  const room = classrooms.value.find(
    (item) => item.id === entryForm.classroomId,
  );
  if (
    room &&
    ((entryForm.kind !== "Experiment" &&
      task.requiredCampusId &&
      room.campusId !== task.requiredCampusId) ||
      (entryForm.kind !== "Experiment" &&
        task.requiredBuildingId &&
        room.buildingId !== task.requiredBuildingId) ||
      (entryForm.kind !== "Experiment" &&
        task.allowedClassroomIds?.length &&
        !task.allowedClassroomIds.includes(room.id)) ||
      (entryForm.kind === "Experiment" &&
        task.experimentRequiredCampusId &&
        room.campusId !== task.experimentRequiredCampusId) ||
      (entryForm.kind === "Experiment" &&
        task.experimentRequiredBuildingId &&
        room.buildingId !== task.experimentRequiredBuildingId) ||
      (entryForm.kind === "Experiment" &&
        task.allowedExperimentClassroomIds?.length &&
        !task.allowedExperimentClassroomIds.includes(room.id)))
  ) {
    entryForm.classroomId = null;
  }
}

function changeEntryKind() {
  const room = classrooms.value.find(
    (item) => item.id === entryForm.classroomId,
  );
  const task = selectedTaskConstraint.value;
  if (
    entryForm.kind === "Experiment" &&
    room &&
    task?.allowedExperimentClassroomIds?.length &&
    !task.allowedExperimentClassroomIds.includes(room.id)
  ) {
    entryForm.classroomId = null;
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

async function saveEntry() {
  if (
    !entryForm.teachingTaskId ||
    ((entryForm.kind === "Experiment" ||
      selectedTaskConstraint.value?.requiresClassroom !== false) &&
      !entryForm.classroomId)
  ) {
    ElMessage.warning(
      t("schedulesScript.selectATeachingTaskAndAClassroomIfRequired"),
    );
    return;
  }
  const task = selectedTaskConstraint.value;
  if (
    task &&
    (entryForm.startWeek < task.startWeek || entryForm.endWeek > task.endWeek)
  ) {
    ElMessage.warning(
      t("schedulesScript.weekRange", {
        start: task.startWeek,
        end: task.endWeek,
      }),
    );
    return;
  }
  if (
    task?.allowedDayOfWeeks?.length &&
    !task.allowedDayOfWeeks.includes(entryForm.dayOfWeek)
  ) {
    ElMessage.warning(
      t("schedulesScript.theSelectedDayIsNotAllowedForThisTeachingTask"),
    );
    return;
  }
  if (
    entryForm.kind !== "Experiment" &&
    selectedTaskConstraint.value?.requiresClassroom === false
  )
    entryForm.classroomId = null;
  try {
    const base = `/schedules/plans/${selected.value.id}/entries`;
    if (editingEntryId.value)
      await http.put(`${base}/${editingEntryId.value}`, entryForm);
    else await http.post(base, entryForm);
    entryDialog.value = false;
    ElMessage.success(
      editingEntryId.value
        ? t("schedulesScript.scheduleEntryUpdated")
        : t("schedulesScript.scheduleEntryAdded"),
    );
    await loadDetail(selected.value.id);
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
  termId.value = defaultAcademicTermId(terms.value);
  await Promise.all([loadPlans(false), loadSchedulingSettings()]);
});

onBeforeUnmount(() => {
  disposed = true;
  clearAutoSchedulePoll();
  schedulingSettingsRequest++;
  plansRequest++;
  detailRequest++;
});
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.timetableBoard') }}</span>
        <h2>{{ t("dashboard.admin.actions.schedules.label") }}</h2>
        <p>
          {{
            t(
              "schedulesTemplate.automaticallyAssignInstructorsClassesAndVenuesUsingPeriodTimesAndCourseConstraintsThenFineTuneIndividualEntries",
            )
          }}
        </p>
      </div>
      <div class="page-actions">
        <el-button :icon="Setting" @click="settingsDrawer = true">{{
          t("schedulesTemplate.schedulingRulesAndPeriods")
        }}</el-button>
        <el-button type="primary" :icon="Plus" @click="planEditor?.openPlan()">{{
          t("schedulesTemplate.newTimetableVersion2")
        }}</el-button>
      </div>
    </section>

    <section class="schedule-toolbar">
      <el-select
        v-model="termId"
        :placeholder="t('batchBusiness.selectTerm')"
        @change="changeTerm"
      >
        <el-option
          v-for="item in terms"
          :key="item.id"
          :label="academicTermLabel(item)"
          :value="item.id"
          :class="academicTermOptionClass(item)"
        />
      </el-select>
      <div class="schedule-version-strip">
        <button
          v-for="plan in plans"
          :key="plan.id"
          type="button"
          :class="{ active: selected?.id === plan.id }"
          @click="loadDetail(plan.id)"
        >
          <b>{{ plan.version }}</b>
          <span>{{ statusLabels[plan.status] }}</span>
          <small>{{
            t("schedulesDynamic.entries", { count: plan.entryCount })
          }}</small>
        </button>
        <span v-if="plans.length === 0">{{
          t("schedulesTemplate.noTimetableVersionsForThisTerm")
        }}</span>
      </div>
    </section>

    <section v-if="selected" v-loading="detailLoading" class="schedule-sheet">
      <header class="schedule-sheet-head">
        <div>
          <span>{{ selected.termName }} · {{ selected.version }}</span>
          <h3>{{ selected.name }}</h3>
          <p>
            {{
              t("schedulesDynamic.entriesStatus", {
                count: selected.entries.length,
                status: statusLabels[selected.status],
              })
            }}
          </p>
        </div>
        <div class="plan-actions">
          <el-button
            v-if="isDraft"
            :disabled="scheduleJobLoading"
            @click="planEditor?.openPlan(selected)"
            >{{ t("schedulesTemplate.editVersion") }}</el-button
          >
          <el-button
            v-if="selected.status === 'Published'"
            type="warning"
            plain
            :icon="EditPen"
            @click="planEditor?.openClone(selected)"
          >
            {{ t("schedulesTemplate.reviseAfterPublication") }}
          </el-button>
          <el-button
            v-else
            :icon="CopyDocument"
            :disabled="scheduleJobLoading"
            @click="planEditor?.openClone(selected)"
          >
            {{ t("schedulesTemplate.copyAndRevise") }}
          </el-button>
          <el-button
            v-if="isDraft"
            :disabled="scheduleJobLoading"
            @click="preflightSchedule"
          >
            {{ t("schedulesTemplate.checkBeforeScheduling") }}
          </el-button>
          <el-button
            v-if="isDraft"
            type="warning"
            plain
            :icon="Promotion"
            :loading="autoLoading"
            :disabled="publishLoading"
            @click="autoSchedule"
          >
            {{ t("operationsBatch.automaticScheduling") }}
          </el-button>
          <el-button
            v-if="isDraft"
            type="primary"
            :icon="Plus"
            :disabled="scheduleJobLoading"
            @click="openEntry()"
            >{{ t("schedulesTemplate.addScheduleEntry") }}</el-button
          >
          <el-button
            v-if="isDraft"
            type="success"
            :icon="Promotion"
            :loading="publishLoading"
            :disabled="autoLoading"
            @click="publishPlan"
          >
            {{
              publishLoading
                ? t("schedulesTemplate.checkingAndPublishing")
                : t("schedulesTemplate.publishTimetable")
            }}
          </el-button>
          <el-button
            v-if="isDraft"
            type="danger"
            plain
            :disabled="scheduleJobLoading"
            @click="deletePlan"
            >{{ t("workflowBatch.deleteDraft") }}</el-button
          >
        </div>
      </header>

      <div
        v-if="autoJob"
        class="auto-schedule-progress"
        :class="`is-${String(autoJob.status).toLowerCase()}`"
      >
        <div>
          <b>{{ autoStatusText }}</b>
          <span v-if="autoJob.status === 'Running'">
            {{
              t("schedulesTemplate.theBackgroundJobContinuesIfYouLeaveThisPage")
            }}
          </span>
          <span
            v-else-if="
              autoJob.status === 'Succeeded' && autoJob.messages.length
            "
          >
            {{
              t("schedulesDynamic.manual", { count: autoJob.messages.length })
            }}
          </span>
        </div>
        <el-progress
          :percentage="autoProgress"
          :status="autoProgressStatus"
          :indeterminate="autoJob.status === 'Queued'"
          :duration="2"
        />
        <div
          v-if="autoJob.status === 'Succeeded' && autoJob.messages.length"
          class="auto-schedule-issues"
        >
          <div class="auto-schedule-issues-head">
            <b>{{
              t("schedulesTemplate.unscheduledTasksAndRecommendations")
            }}</b>
            <el-button
              size="small"
              type="warning"
              plain
              @click="openManualHandling"
            >
              {{ t("schedulesTemplate.checkSchedulingConstraints") }}
            </el-button>
          </div>
          <ol>
            <li v-for="message in autoJob.messages" :key="message">
              {{ message }}
            </li>
          </ol>
        </div>
      </div>

      <div
        v-if="publishJob"
        class="auto-schedule-progress"
        :class="`is-${String(publishJob.status).toLowerCase()}`"
      >
        <div>
          <b>{{ publishStatusText }}</b>
          <span v-if="publishLoading">{{
            t("schedulesTemplate.theBackgroundJobContinuesIfYouLeaveThisPage")
          }}</span>
          <span v-else-if="publishJob.status === 'Failed'">
            {{
              t(
                "schedulesTemplate.theDraftWasNotPublishedAddressTheReasonsAboveAndTryAgain",
              )
            }}
          </span>
        </div>
        <el-progress
          :percentage="publishProgress"
          :status="publishProgressStatus"
          :indeterminate="publishJob.status === 'Queued'"
          :duration="2"
        />
      </div>

      <div class="schedule-search">
        <el-input
          v-model="keyword"
          :prefix-icon="Search"
          clearable
          :placeholder="
            t(
              'schedulesTemplate.filterByCourseInstructorAdministrativeClassOrClassroom',
            )
          "
        />
        <el-button :icon="Refresh" @click="keyword = ''">{{
          t("schedulesTemplate.clearFilters")
        }}</el-button>
        <span>{{
          t("schedulesTemplate.oddEvenWeeksAndWeekRangesAppearOnCourseCards")
        }}</span>
      </div>

      <div class="timetable-scroll">
        <div class="timetable-grid">
          <div class="timetable-corner">{{ t("attendanceBatch.period") }}</div>
          <div v-for="day in weekdays" :key="day.value" class="timetable-day">
            {{ day.label }}
          </div>
          <template v-for="period in periods" :key="period">
            <div class="timetable-period">
              <b>{{ period }}</b>
              <span>{{ timeLabel(period) }}</span>
            </div>
            <div
              v-for="day in weekdays"
              :key="`${day.value}-${period}`"
              class="timetable-cell"
              :class="{ editable: isDraft }"
              @dblclick="isDraft && openEntry(undefined, day.value, period)"
            >
              <article
                v-for="entry in entriesAt(day.value, period)"
                :key="entry.id"
                class="schedule-card"
                :class="{
                  readonly: !isDraft,
                  experiment: entry.kind === 'Experiment',
                }"
                @click="isDraft && openEntry(entry)"
              >
                <span>
                  {{
                    entry.kind === "Experiment"
                      ? t("attendanceBatch.labClass")
                      : t("schedulesTemplate.lecture")
                  }}
                  · {{ entry.courseCode }} ·
                  {{ patternLabels[entry.weekPattern] }}
                </span>
                <b>{{ entry.courseName }}</b>
                <small
                  >{{ entry.teacherNames.join("、") }} ·
                  {{
                    entry.classroomName ||
                    t("schedulesTemplate.noClassroomRequired")
                  }}</small
                >
                <i>{{
                  t("schedulesDynamic.weekPeriods", {
                    start: entry.startWeek,
                    end: entry.endWeek,
                    count: entry.periodCount,
                  })
                }}</i>
                <button
                  v-if="isDraft"
                  type="button"
                  @click.stop="deleteEntry(entry)"
                >
                  ×
                </button>
              </article>
              <span
                v-if="isDraft && entriesAt(day.value, period).length === 0"
                class="cell-add"
                >{{ t("schedulesTemplate.doubleClickToAdd") }}</span
              >
            </div>
          </template>
        </div>
      </div>
    </section>
    <el-empty
      v-else
      :description="t('schedulesTemplate.selectOrCreateATimetableVersion')"
    />

    <SchedulePlanDialogs
      ref="planEditor"
      :terms="terms"
      :term-id="termId"
      :plan-count="plans.length"
      :refresh-plans="refreshPlans"
    />

    <el-dialog
      v-model="entryDialog"
      :title="
        editingEntryId
          ? t('schedulesTemplate.editScheduleEntry')
          : t('schedulesTemplate.addScheduleEntry')
      "
      width="680px"
    >
      <el-form label-position="top">
        <el-form-item :label="t('dashboard.teacher.teachingTasks')" required>
          <el-select
            v-model="entryForm.teachingTaskId"
            filterable
            @change="changeEntryTask"
          >
            <el-option
              v-for="item in tasks"
              :key="item.id"
              :label="`${item.taskNumber} · ${item.name}`"
              :value="item.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('schedulesTemplate.sessionType')" required>
          <el-radio-group v-model="entryForm.kind" @change="changeEntryKind">
            <el-radio-button value="Lecture">{{
              t("schedulesTemplate.lecture")
            }}</el-radio-button>
            <el-radio-button
              value="Experiment"
              :disabled="!selectedTaskConstraint?.coursePracticeHours"
            >
              {{ t("attendanceBatch.labClass") }}
            </el-radio-button>
          </el-radio-group>
        </el-form-item>
        <el-alert
          v-if="selectedTaskConstraint"
          :title="
            t('schedulesDynamic.constraint', {
              total: selectedTaskConstraint.courseTotalHours,
              theory:
                selectedTaskConstraint.courseTotalHours -
                selectedTaskConstraint.coursePracticeHours,
              practice: selectedTaskConstraint.coursePracticeHours,
              start: selectedTaskConstraint.startWeek,
              end: selectedTaskConstraint.endWeek,
              days: entryWeekdays.map((day) => day.label).join(', '),
            })
          "
          type="info"
          :closable="false"
          show-icon
        />
        <el-alert
          v-if="
            selectedTaskConstraint?.requiresClassroom === false &&
            entryForm.kind !== 'Experiment'
          "
          :title="
            t(
              'schedulesTemplate.thisCourseDoesNotUseAClassroomInstructorAndAdministrativeClassConflictsAreStillChecked',
            )
          "
          type="info"
          :closable="false"
          show-icon
        />
        <el-form-item
          v-else
          :label="
            entryForm.kind === 'Experiment'
              ? t('classroomReservation.kicker')
              : t('baseData.classroom')
          "
          required
          :hint="
            selectedTaskConstraint?.requiredBuildingId
              ? t('schedulesTemplate.showOnlyClassroomsAllowedByConstraints')
              : ''
          "
        >
          <el-select v-model="entryForm.classroomId" filterable>
            <el-option
              v-for="item in entryClassrooms"
              :key="item.id"
              :label="
                t('schedulesDynamic.roomFull', {
                  campus: item.campusName,
                  building: item.buildingName,
                  name: item.name,
                  type: item.roomType,
                  capacity: item.capacity,
                })
              "
              :value="item.id"
            />
          </el-select>
        </el-form-item>
        <div class="form-grid three">
          <el-form-item :label="t('freeClassrooms.weekday')"
            ><el-select v-model="entryForm.dayOfWeek"
              ><el-option
                v-for="day in entryWeekdays"
                :key="day.value"
                :label="day.label"
                :value="day.value" /></el-select
          ></el-form-item>
          <el-form-item :label="t('freeClassrooms.startPeriod')">
            <el-select v-model="entryForm.startPeriod">
              <el-option
                v-for="period in periods"
                :key="period"
                :label="
                  t('schedulesDynamic.periodTime', {
                    period,
                    time: timeLabel(period),
                  })
                "
                :value="period"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('freeClassrooms.periodCount')"
            ><el-input-number v-model="entryForm.periodCount" :min="1" :max="6"
          /></el-form-item>
        </div>
        <div class="form-grid three">
          <el-form-item :label="t('batchBusiness.startWeek')"
            ><el-input-number v-model="entryForm.startWeek" :min="1" :max="30"
          /></el-form-item>
          <el-form-item :label="t('batchBusiness.endWeek')"
            ><el-input-number v-model="entryForm.endWeek" :min="1" :max="30"
          /></el-form-item>
          <el-form-item :label="t('schedulesTemplate.oddEvenWeeks')"
            ><el-select v-model="entryForm.weekPattern"
              ><el-option
                v-for="(label, value) in patternLabels"
                :key="value"
                :label="label"
                :value="value" /></el-select
          ></el-form-item>
        </div>
        <el-form-item :label="t('businessLabels.notes')"
          ><el-input v-model="entryForm.notes" type="textarea" :rows="2"
        /></el-form-item>
      </el-form>
      <template #footer
        ><el-button @click="entryDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button
        ><el-button type="primary" @click="saveEntry">{{
          t("schedulesTemplate.checkConflictsAndSave")
        }}</el-button></template
      >
    </el-dialog>

    <el-drawer
      v-model="settingsDrawer"
      :title="t('schedulesTemplate.schedulingRulesAndPeriods')"
      size="760px"
      class="schedule-settings-drawer"
    >
      <el-button v-if="settingsFailed" @click="loadSchedulingSettings">{{ t("common.reload") }}</el-button>
      <el-tabs v-else v-model="settingsTab" v-loading="!!termId && settingsTermId !== termId">
        <el-tab-pane
          :label="t('schedulesTemplate.periodTimetable')"
          name="time"
        >
          <SchedulePeriods
            v-if="termId && settingsTermId === termId"
            :key="termId"
            v-model="timeSlots"
            :term-id="termId"
            :reload="loadSchedulingSettings"
          />
        </el-tab-pane>

        <el-tab-pane
          :label="t('schedulesTemplate.automaticSchedulingOptimization')"
          name="optimization"
        >
          <ScheduleOptimization
            v-if="termId && settingsTermId === termId"
            :key="termId"
            :settings="optimizationSettings"
            :term-id="termId"
          />
        </el-tab-pane>

        <el-tab-pane
          :label="t('schedulesTemplate.courseSchedulingConstraints')"
          name="constraints"
        >
          <div class="settings-lead">
            <div>
              <b>{{ t("schedulesTemplate.courseSchedulingConstraints") }}</b>
              <span>{{
                t(
                  "schedulesTemplate.bulkEditFilteredResultsFlexibleCoursesDoNotOccupyRegularTimesOrVenues",
                )
              }}</span>
            </div>
            <div>
              <el-button @click="resetConstraintFilters">{{
                t("schedulesTemplate.resetFilters")
              }}</el-button>
              <el-button
                type="primary"
                :disabled="!filteredConstraints.length"
                @click="constraintEditor?.openConstraintBatch()"
                >{{
                  t("schedulesDynamic.bulkTitle", {
                    count: filteredConstraints.length,
                  })
                }}</el-button
              >
            </div>
          </div>
          <div class="constraint-filter-grid">
            <el-input
              v-model="constraintFilters.keyword"
              clearable
              :placeholder="t('schedulesTemplate.taskCourseOrInstructor')"
              :prefix-icon="Search"
            />
            <el-select
              v-model="constraintFilters.collegeId"
              clearable
              :placeholder="t('batchBusiness.allOfferingDepartments')"
            >
              <el-option
                v-for="item in constraintColleges"
                :key="item.id"
                :label="item.name"
                :value="item.id"
              />
            </el-select>
            <el-select
              v-model="constraintFilters.schedulingMode"
              clearable
              :placeholder="t('schedulesTemplate.allTeachingModes')"
            >
              <el-option
                :label="t('workflowBatch.regularScheduling')"
                value="Standard"
              />
              <el-option
                :label="t('workflowBatch.flexibleCourse')"
                value="Flexible"
              />
            </el-select>
            <el-select
              v-model="constraintFilters.classroomMode"
              clearable
              :placeholder="t('schedulesTemplate.allVenueRequirements')"
            >
              <el-option
                :label="t('schedulesTemplate.classroomRequired')"
                value="required"
              />
              <el-option
                :label="t('schedulesTemplate.noClassroomRequired2')"
                value="not-required"
              />
            </el-select>
            <el-select
              v-model="constraintFilters.constraintState"
              clearable
              :placeholder="t('schedulesTemplate.allConstraintStatuses')"
            >
              <el-option
                :label="t('schedulesTemplate.customConstraints')"
                value="custom"
              />
              <el-option
                :label="t('schedulesTemplate.defaultConstraints')"
                value="default"
              />
            </el-select>
          </div>
          <div class="constraint-result-summary">
            {{
              t("schedulesDynamic.taskCounts", {
                total: constraints.length,
                shown: filteredConstraints.length,
              })
            }}
          </div>
          <div class="constraint-list">
            <article v-for="item in filteredConstraints" :key="item.id">
              <div>
                <span>{{
                  t("schedulesDynamic.weeklyHours", {
                    number: item.taskNumber,
                    hours: item.weeklyHours,
                  })
                }}</span>
                <b>{{ item.name }} · {{ item.courseName }}</b>
                <small
                  >{{ item.collegeName }} ·
                  {{
                    item.teacherNames.join("、") ||
                    t("schedulesTemplate.noInstructorAssigned")
                  }}
                  · {{ item.capacity }}
                  {{ t("graduationAudits.people") }}</small
                >
              </div>
              <div class="constraint-badges">
                <el-tag
                  v-if="item.schedulingMode === 'Flexible'"
                  type="success"
                  >{{ t("workflowBatch.flexibleCourse") }}</el-tag
                >
                <el-tag :type="item.requiresClassroom ? 'primary' : 'info'">
                  {{
                    item.requiresClassroom
                      ? t("schedulesTemplate.usesClassroom")
                      : t("schedulesTemplate.noClassroomRequired2")
                  }}
                </el-tag>
                <el-tag v-if="item.requiredBuildingId" type="warning">{{
                  t("schedulesTemplate.restrictBuilding")
                }}</el-tag>
                <el-tag v-if="item.allowedClassroomIds.length" type="warning">
                  {{
                    t("schedulesDynamic.specifiedRooms", {
                      count: item.allowedClassroomIds.length,
                    })
                  }}
                </el-tag>
              </div>
              <el-button @click="constraintEditor?.openConstraint(item)">{{
                t("schedulesTemplate.setConstraints")
              }}</el-button>
            </article>
            <el-empty
              v-if="!filteredConstraints.length"
              :description="
                t('schedulesTemplate.noTeachingTasksMatchTheFilters')
              "
            />
          </div>
        </el-tab-pane>
      </el-tabs>
    </el-drawer>

    <ConstraintDialogs
      ref="constraintEditor"
      :term-id="termId"
      :classrooms="classrooms"
      :campuses="campuses"
      :buildings="buildings"
      :weekdays="weekdays"
      :periods="periods"
      :time-label="timeLabel"
      :filtered-constraints="filteredConstraints"
      :load-scheduling-settings="loadSchedulingSettings"
    />
  </div>
</template>
