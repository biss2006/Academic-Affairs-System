<script setup lang="ts">
import { computed, reactive, ref, toRefs, watch } from "vue";
import { useI18n } from "vue-i18n";
import { useInvigilators, type Invigilator } from "../composables/useInvigilators";
import { parseBuildingIds, roomsForBuildings } from "../examResources";
import { useExamDisplay } from "../../../utils/examDisplay";
import http, { apiErrorMessage } from "../../../api/http";

interface Task {
  id: string;
  collegeId: string;
  collegeName: string;
  courseNature: string;
  taskNumber: string;
  courseCode: string;
  courseName: string;
  name: string;
  teacherNames: string[];
  classNames: string[];
}

interface Session {
  id: string;
  teachingTaskId: string;
  examDate: string;
  startPeriod: number;
  periodCount: number;
  classroomId?: string;
  requiredBuildingId?: string;
  requiredBuildingIds?: string;
  requiredInvigilatorCount: number;
  invigilatorIds: string[];
  invigilatorNames?: string[];
  notes?: string;
  examRooms?: unknown[];
}

const props = defineProps<{
  makeup?: boolean;
  selected: { id: string; sessions: Session[]; scheduledTeachingTaskIds?: string[] };
  tasks: Task[];
  initialTeachers: Invigilator[];
  buildings: { id: string; name: string }[];
  rooms: { id: string; name: string; buildingId: string; buildingName: string; capacity: number }[];
  timeSlots: { periodNumber: number; startsAt: string; endsAt: string }[];
  reload: () => Promise<void>;
}>();
const { t } = useI18n();
const { selected, tasks, timeSlots } = toRefs(props);
const { periodOptions, periodCountOptions, classroomLabel } = useExamDisplay(timeSlots);
const sessionForm = reactive<Partial<Omit<Session, "requiredBuildingIds">> & { requiredBuildingIds: string[] }>({
  requiredBuildingIds: [],
});
const saving = ref(false);
const sessionDialog = ref(false);
const editingSession = ref<Session | null>(null);
const selectedTaskIds = ref<string[]>([]);
const { teachers, teacherOptionsLoading, searchTeacherOptions, teacherOptionLabel } =
  useInvigilators(() => sessionForm.invigilatorIds);
const taskFilter = reactive({ keyword: "", collegeId: "", courseNature: "" });
watch(() => props.initialTeachers, value => { teachers.value = value; }, { immediate: true });

const courseNatureLabels = computed<Record<string, string>>(() => ({
  GeneralRequired: t("examsScript.generalRequired"),
  GeneralElective: t("examsScript.generalElective"),
  MajorRequired: t("examsScript.majorRequired"),
  MajorElective: t("examsScript.majorElective"),
  Practice: t("examsScript.practicalCourse"),
}));
const taskColleges = computed(() => {
  const values = new Map<string, string>();
  tasks.value.forEach((task) =>
    values.set(task.collegeId, task.collegeName),
  );
  return Array.from(values, ([id, name]) => ({ id, name }));
});
const filteredTasks = computed(() => {
  const keyword = taskFilter.keyword.trim().toLowerCase();
  const arrangedIds = new Set<string>(
    props.makeup
      ? (selected.value.sessions ?? [])
          .filter(session => session.id !== editingSession.value?.id)
          .map(session => session.teachingTaskId)
      : selected.value.scheduledTeachingTaskIds ?? [],
  );
  if (!props.makeup && editingSession.value?.teachingTaskId) {
    arrangedIds.delete(editingSession.value.teachingTaskId);
  }
  return tasks.value.filter((task) => {
    if (arrangedIds.has(task.id)) return false;
    if (taskFilter.collegeId && task.collegeId !== taskFilter.collegeId)
      return false;
    if (
      taskFilter.courseNature &&
      task.courseNature !== taskFilter.courseNature
    )
      return false;
    if (!keyword) return true;
    return [
      task.taskNumber,
      task.courseCode,
      task.courseName,
      task.name,
      ...(task.teacherNames ?? []),
      ...(task.classNames ?? []),
    ].some((value) =>
      String(value ?? "")
        .toLowerCase()
        .includes(keyword),
    );
  });
});
function selectFilteredTasks() {
  selectedTaskIds.value = Array.from(
    new Set([
      ...selectedTaskIds.value,
      ...filteredTasks.value.map((task) => task.id),
    ]),
  ).slice(0, 100);
}
function clearFilteredTasks() {
  const visibleIds = new Set(filteredTasks.value.map((task) => task.id));
  selectedTaskIds.value = selectedTaskIds.value.filter(
    (id) => !visibleIds.has(id),
  );
}
function toggleTaskSelection(id: string, checked: boolean) {
  if (checked && selectedTaskIds.value.length >= 100) {
    ElMessage.warning(t("examsScript.selectAtMost100TeachingClasses"));
    return;
  }
  selectedTaskIds.value = checked
    ? Array.from(new Set([...selectedTaskIds.value, id]))
    : selectedTaskIds.value.filter((value) => value !== id);
}
async function openSession(existing?: Session) {
  if (!props.makeup && existing?.examRooms?.length) {
    try {
      await ElMessageBox.confirm(
        t(
          "examsScript.changingTheCourseOrExamTimeClearsTheRelatedMixedRoomsAndSeatsRunRoomAssignmentAgain",
        ),
        t("examsScript.editMixedExamSession"),
        {
          type: "warning",
          confirmButtonText: t("examsScript.continueEditing"),
        },
      );
    } catch {
      return;
    }
  }
  editingSession.value = existing ?? null;
  selectedTaskIds.value = existing ? [existing.teachingTaskId] : [];
  Object.assign(taskFilter, { keyword: "", collegeId: "", courseNature: "" });
  const firstSlot = timeSlots.value[0];
  Object.assign(sessionForm, {
    teachingTaskId: existing?.teachingTaskId ?? undefined,
    classroomId: existing?.classroomId ?? undefined,
    examDate: existing?.examDate ?? "",
    startPeriod: existing?.startPeriod ?? firstSlot?.periodNumber ?? 1,
    periodCount: existing?.periodCount ?? 2,
    requiredBuildingId: existing?.requiredBuildingId ?? undefined,
    requiredBuildingIds: parseBuildingIds(existing?.requiredBuildingIds),
    requiredInvigilatorCount: existing?.requiredInvigilatorCount ?? 2,
    invigilatorIds: existing?.invigilatorIds ?? [],
    notes: existing?.notes ?? "",
  });
  if (existing?.invigilatorIds?.length) {
    const selected = existing.invigilatorIds.map(
      (id: string, index: number) => ({
        id,
        teacherNumber: "",
        name:
          existing.invigilatorNames?.[index] ??
          t("examsScript.selectedInstructor"),
      }),
    );
    teachers.value = [
      ...selected,
      ...teachers.value.filter(
        (item) => !existing.invigilatorIds.includes(item.id),
      ),
    ];
  }
  sessionDialog.value = true;
}

async function saveSession() {
  if (saving.value) return;
  saving.value = true;
  const root = props.makeup ? "/makeup-exams" : "/exams";
  try {
    const payload = { ...sessionForm };
    if (editingSession.value) {
      await http.put(
        `${root}/plans/${selected.value.id}/sessions/${editingSession.value.id}`,
        payload,
      );
    } else {
      if (selectedTaskIds.value.length === 0) {
        ElMessage.warning(t("examsScript.selectAtLeastOneTeachingClass"));
        return;
      }
      const res = await http.post(
        `${root}/plans/${selected.value.id}/sessions/batch`,
        {
          teachingTaskIds: selectedTaskIds.value,
          examDate: payload.examDate,
          startPeriod: payload.startPeriod,
          periodCount: payload.periodCount,
          requiredBuildingId: payload.requiredBuildingId,
          requiredBuildingIds: payload.requiredBuildingIds,
          requiredInvigilatorCount: payload.requiredInvigilatorCount,
          notes: payload.notes,
        },
      );
      ElMessage.success(
        props.makeup
          ? t("examsScript.createdMakeups", { count: res.data.createdCount })
          : t("examsScript.createdExams", { count: res.data.createdCount }),
      );
    }
    sessionDialog.value = false;
    editingSession.value = null;
    await props.reload();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ openSession });
</script>

<template>
  <el-dialog
    v-model="sessionDialog"
    :title="
      editingSession
        ? (makeup ? t('examsTemplate.editMakeupExamSession') : t('examsTemplate.editExamSession'))
        : (makeup ? t('examsTemplate.scheduleMakeupExamSessionsInBulk') : t('examsTemplate.scheduleExamSessionsInBulk'))
    "
    width="960px"
    top="3vh"
  >
    <el-form label-position="top">
      <el-form-item
        v-if="editingSession"
        :label="t('batchBusiness.teachingClass')"
      >
        <el-select
          v-model="sessionForm.teachingTaskId"
          filterable
          :placeholder="t('batchBusiness.selectTeachingClass')"
        >
          <el-option
            v-for="x in tasks"
            :key="x.id"
            :label="`${x.taskNumber} · ${x.courseName}`"
            :value="x.id"
          />
        </el-select>
      </el-form-item>
      <template v-else>
        <div class="task-filter-grid">
          <el-input
            v-model="taskFilter.keyword"
            clearable
            :placeholder="
              t(
                'batchBusiness.courseTeachingClassInstructorOrAdministrativeClass',
              )
            "
          />
          <el-select
            v-model="taskFilter.collegeId"
            clearable
            :placeholder="t('batchBusiness.allOfferingDepartments')"
          >
            <el-option
              v-for="x in taskColleges"
              :key="x.id"
              :label="x.name"
              :value="x.id"
            />
          </el-select>
          <el-select
            v-model="taskFilter.courseNature"
            clearable
            :placeholder="t('courses.allNatures')"
          >
            <el-option
              v-for="(label, value) in courseNatureLabels"
              :key="value"
              :label="label"
              :value="value"
            />
          </el-select>
        </div>
        <div class="task-selection-actions">
          <span>{{
            t("examsTemplate.availableAvailableSelectedSelected", {
              available: filteredTasks.length,
              selected: selectedTaskIds.length,
            })
          }}</span>
          <el-button link type="primary" @click="selectFilteredTasks">{{
            t("workflowBatch.selectAllFilteredResults")
          }}</el-button>
          <el-button link @click="clearFilteredTasks">{{
            t("workflowBatch.clearSelectionInFilteredResults")
          }}</el-button>
        </div>
        <el-table :data="filteredTasks" height="260" size="small">
          <el-table-column :label="t('batchBusiness.select')" width="64">
            <template #default="scope">
              <el-checkbox
                :model-value="selectedTaskIds.includes(scope.row.id)"
                @click.stop
                @update:model-value="
                  toggleTaskSelection(scope.row.id, Boolean($event))
                "
              />
            </template>
          </el-table-column>
          <el-table-column
            prop="taskNumber"
            :label="t('batchBusiness.teachingClassNumber')"
            width="130"
          />
          <el-table-column
            prop="courseName"
            :label="t('businessLabels.course')"
            min-width="150"
          />
          <el-table-column
            prop="collegeName"
            :label="t('batchBusiness.offeringDepartment')"
            min-width="130"
          />
          <el-table-column
            :label="t('batchBusiness.instructor')"
            min-width="120"
          >
            <template #default="scope">{{
              scope.row.teacherNames?.join(t("academicPlanning.separator")) ||
              t("examsTemplate.toBeAssigned2")
            }}</template>
          </el-table-column>
          <el-table-column
            :label="t('businessLabels.administrativeClass')"
            min-width="150"
          >
            <template #default="scope">{{
              scope.row.classNames?.join(t("academicPlanning.separator")) ||
              "-"
            }}</template>
          </el-table-column>
        </el-table>
      </template>
      <div class="form-grid">
        <el-form-item :label="t('businessLabels.examDate')">
          <el-date-picker
            v-model="sessionForm.examDate"
            type="date"
            value-format="YYYY-MM-DD"
            :placeholder="t('batchBusiness.selectDate')"
          />
        </el-form-item>
        <el-form-item :label="t('batchBusiness.startingPeriod')">
          <el-select v-model="sessionForm.startPeriod">
            <el-option
              v-for="opt in periodOptions()"
              :key="opt.value"
              :label="opt.label"
              :value="opt.value"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('batchBusiness.numberOfPeriods')">
          <el-select v-model="sessionForm.periodCount">
            <el-option
              v-for="opt in periodCountOptions()"
              :key="opt.value"
              :label="opt.label"
              :value="opt.value"
            />
          </el-select>
        </el-form-item>
      </div>
      <div class="form-grid">
        <el-form-item :label="t('batchBusiness.teachingBuildingRestriction')">
          <el-select
            v-model="sessionForm.requiredBuildingIds"
            multiple
            clearable
            :placeholder="t('batchBusiness.anyTeachingBuilding')"
          >
            <el-option
              v-for="x in buildings"
              :key="x.id"
              :label="x.name"
              :value="x.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('batchBusiness.invigilatorsRequired')">
          <el-input-number
            v-model="sessionForm.requiredInvigilatorCount"
            :min="1"
            :max="10"
          />
        </el-form-item>
      </div>
      <el-form-item
        v-if="editingSession"
        :label="t('batchBusiness.examRoomLeaveBlankForAutomaticAssignment')"
      >
        <el-select
          v-model="sessionForm.classroomId"
          clearable
          filterable
          :placeholder="t('batchBusiness.leaveBlankForAutomaticAssignment')"
        >
          <el-option
            v-for="x in roomsForBuildings(rooms, sessionForm.requiredBuildingIds)"
            :key="x.id"
            :label="classroomLabel(x)"
            :value="x.id"
          />
        </el-select>
      </el-form-item>
      <el-form-item
        v-if="editingSession"
        :label="
          t('batchBusiness.invigilatorLeaveBlankForAutomaticAssignment')
        "
      >
        <el-select
          v-model="sessionForm.invigilatorIds"
          multiple
          filterable
          remote
          clearable
          :remote-method="searchTeacherOptions"
          :loading="teacherOptionsLoading"
          :placeholder="
            t(
              'batchBusiness.searchByEmployeeNumberOrNameLeaveBlankForAutomaticAssignment',
            )
          "
        >
          <el-option
            v-for="x in teachers"
            :key="x.id"
            :label="teacherOptionLabel(x)"
            :value="x.id"
          />
        </el-select>
      </el-form-item>
      <el-form-item :label="t('businessLabels.notes')">
        <el-input
          v-model="sessionForm.notes"
          maxlength="500"
          :placeholder="t('businessLabels.optional')"
        />
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="sessionDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" :loading="saving" @click="saveSession">
        {{
          editingSession
            ? t("businessLabels.saveChanges")
            : t("examsTemplate.createCountSessions", {
                count: selectedTaskIds.length,
              })
        }}
      </el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.task-filter-grid,
.task-selection-actions {
  display: flex;
  align-items: center;
  gap: 10px;
}
.task-filter-grid {
  display: grid;
  grid-template-columns: minmax(240px, 1.5fr) minmax(160px, 1fr) minmax(
      160px,
      1fr
    );
  margin-bottom: 10px;
}
.task-selection-actions {
  justify-content: flex-end;
  margin-bottom: 8px;
}
.task-selection-actions span {
  margin-right: auto;
}
@media (max-width: 720px) {
  .task-filter-grid {
    grid-template-columns: 1fr;
  }
  .task-selection-actions {
    align-items: flex-start;
    flex-direction: column;
  }
}
</style>
