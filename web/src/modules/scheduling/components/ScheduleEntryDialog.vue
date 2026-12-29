<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed, reactive, ref } from "vue";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();
const props = defineProps<{
  planId: string;
  tasks: { id: string; taskNumber: string; name: string }[];
  constraints: any[];
  classrooms: any[];
  weekdays: { value: number; label: string }[];
  periods: number[];
  timeLabel: (period: number) => string;
  patternLabels: Record<string, string>;
}>();
const emit = defineEmits<{ saved: [id: string] }>();
const entryDialog = ref(false);
const editingEntryId = ref("");
const entryForm = reactive<Record<string, any>>({});
const selectedTaskConstraint = computed(() =>
  props.constraints.find((item) => item.id === entryForm.teachingTaskId),
);
const entryClassrooms = computed(() =>
  props.classrooms.filter(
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
    ? props.weekdays.filter((day) => allowedDays.includes(day.value))
    : props.weekdays;
});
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
  const room = props.classrooms.find(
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
  const room = props.classrooms.find(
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
    const base = `/schedules/plans/${props.planId}/entries`;
    if (editingEntryId.value)
      await http.put(`${base}/${editingEntryId.value}`, entryForm);
    else await http.post(base, entryForm);
    entryDialog.value = false;
    ElMessage.success(
      editingEntryId.value
        ? t("schedulesScript.scheduleEntryUpdated")
        : t("schedulesScript.scheduleEntryAdded"),
    );
    emit("saved", props.planId);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

defineExpose({ open: openEntry });
</script>

<template>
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
</template>
