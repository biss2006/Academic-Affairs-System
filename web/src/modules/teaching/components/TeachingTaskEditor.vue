<script setup lang="ts">
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, reactive, ref } from "vue";
import http, { apiErrorMessage } from "../../../api/http";
import { useEligibleTeachers } from "../composables/useEligibleTeachers";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from "../../../utils/academicTerms";
import TaskClassPicker from "./TaskClassPicker.vue";
import type { TaskOptions } from "../types/taskOptions";
import { courseMatches, plannedTaskHours, regularScheduleHours } from "../taskCourses";

const emit = defineEmits<{ saved: [] }>();
const props = defineProps<TaskOptions & { manageableCourses: TaskOptions["courses"] }>();
const saving = ref(false);
interface TaskDraft {
  taskNumber: string;
  name: string;
  academicTermId?: string;
  courseId?: string;
  capacity: number;
  startWeek: number;
  endWeek: number;
  weeklyHours: number;
  schedulingMode: string;
  teacherIds: string[];
  primaryTeacherId?: string;
  classIds: string[];
  notes: string;
}
const form = ref<TaskDraft>(defaults());

const dialogVisible = ref(false);
const editingId = ref("");
const manualCourseFilters = reactive({
  keyword: "",
  collegeId: undefined as string | undefined,
  nature: undefined as string | undefined,
});
const { teachers: manualEligibleTeachers, load: loadManualEligibleTeachers, clear: clearManualTeachers } =
  useEligibleTeachers(() => form.value);
const courseNatureLabels = computed<Record<string, string>>(() => ({
  GeneralRequired: t("teachingTasksScript.generalRequired"),
  GeneralElective: t("teachingTasksScript.generalElective"),
  MajorRequired: t("teachingTasksScript.majorRequired"),
  MajorElective: t("teachingTasksScript.majorElective"),
  Practice: t("teachingTasksScript.practicalCourse"),
}));
const selectedCourse = computed(() =>
  props.courses.find((item) => item.id === form.value.courseId),
);
const selectedCourseTargetHours = computed(() =>
  Number(selectedCourse.value?.totalHours ?? 0),
);
const plannedHours = computed(() => plannedTaskHours(form.value));
const hoursMatch = computed(
  () =>
    !selectedCourse.value ||
    plannedHours.value === selectedCourseTargetHours.value,
);
const assignableTeachers = computed(() =>
  manualEligibleTeachers.value.map((item) => ({
    id: item.teacherId,
    teacherNumber: item.teacherNumber,
    name: item.name,
    title: item.title,
    collegeName: item.collegeName,
  })),
);
const selectedTeachers = computed(() =>
  assignableTeachers.value.filter((item) => form.value.teacherIds?.includes(item.id)),
);
const filteredManageableCourses = computed(() =>
  props.manageableCourses.filter((item) =>
    courseMatches(item, manualCourseFilters),
  ),
);

function defaults() {
  return {
    taskNumber: "",
    name: "",
    academicTermId: defaultAcademicTermId(props.terms),
    courseId: undefined,
    capacity: 60,
    startWeek: 1,
    endWeek: 16,
    weeklyHours: 2,
    schedulingMode: "Standard",
    teacherIds: [],
    primaryTeacherId: undefined,
    classIds: [],
    notes: "",
  };
}

function resetForm(detail?: Partial<TaskDraft>) {
  form.value = { ...defaults(), ...detail };
  Object.assign(manualCourseFilters, { keyword: "", collegeId: undefined, nature: undefined });
}

let openRequest = 0;
function openCreate() {
  openRequest++;
  editingId.value = "";
  clearManualTeachers();
  resetForm();
  dialogVisible.value = true;
}

async function openEdit(id: string) {
  const request = ++openRequest;
  try {
    const detail = (await http.get<Partial<TaskDraft>>(`/teaching-tasks/${id}`)).data;
    if (request !== openRequest) return;
    editingId.value = id;
    resetForm(detail);
    await loadManualEligibleTeachers();
    if (request === openRequest) dialogVisible.value = true;
  } catch (error) {
    if (request === openRequest) ElMessage.error(apiErrorMessage(error));
  }
}

function onTeachersChanged(values: string[]) {
  if (form.value.primaryTeacherId && !values.includes(form.value.primaryTeacherId)) {
    form.value.primaryTeacherId = undefined;
  }
}

async function save() {
  if (saving.value) return;
  if (
    !form.value.taskNumber?.trim() ||
    !form.value.name?.trim() ||
    !form.value.academicTermId ||
    !form.value.courseId
  ) {
    ElMessage.warning(
      t("teachingTasksScript.enterTheTaskNumberNameTermAndCourse"),
    );
    return;
  }
  if (form.value.startWeek > form.value.endWeek) {
    ElMessage.warning(
      t("teachingTasksScript.theStartWeekCannotBeAfterTheEndWeek"),
    );
    return;
  }
  if (!hoursMatch.value) {
    ElMessage.warning(
      t("teachingTasksScript.hours", {
        target: selectedCourseTargetHours.value,
        planned: plannedHours.value,
      }),
    );
    return;
  }
  saving.value = true;
  try {
    if (editingId.value)
      await http.put(`/teaching-tasks/${editingId.value}`, form.value);
    else await http.post("/teaching-tasks", form.value);
    ElMessage.success(
      editingId.value
        ? t("teachingTasksScript.teachingTaskUpdated")
        : t("teachingTasksScript.teachingTaskDraftCreated"),
    );
    dialogVisible.value = false;
    emit("saved");
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ openCreate, openEdit });
</script>

<template>
  <el-dialog
    v-model="dialogVisible"
    :title="
      editingId
        ? t('teachingTaskTemplate.editTeachingTask')
        : t('teachingTaskTemplate.newTeachingTask')
    "
    width="720px"
  >
    <el-form label-position="top">
      <div class="form-grid">
        <el-form-item :label="t('teachingTaskTemplate.taskNumber')" required
          ><el-input
            v-model="form.taskNumber"
            :placeholder="t('teachingTaskTemplate.forExample20261CS10101')"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.teachingClassName')" required
          ><el-input v-model="form.name"
        /></el-form-item>
      </div>
      <div class="form-grid">
        <el-form-item :label="t('batchBusiness.offeringTerm')" required
          ><el-select
            v-model="form.academicTermId"
            @change="loadManualEligibleTeachers"
            ><el-option
              v-for="item in terms"
              :key="item.id"
              :label="academicTermLabel(item)"
              :value="item.id"
              :class="academicTermOptionClass(item)" /></el-select
        ></el-form-item>
        <el-form-item :label="t('businessLabels.course')" required>
          <el-select
            v-model="form.courseId"
            filterable
            @change="
              form.teacherIds = [];
              form.primaryTeacherId = undefined;
              loadManualEligibleTeachers();
            "
          >
            <el-option
              v-for="item in filteredManageableCourses"
              :key="item.id"
              :label="
                t(
                  'teachingTaskTemplate.codeNameRegularRegularPracticalPracticeHours',
                  {
                    code: item.code,
                    name: item.name,
                    regular: regularScheduleHours(item),
                    practice: item.practiceHours,
                  },
                )
              "
              :value="item.id"
            />
          </el-select>
        </el-form-item>
      </div>
      <div class="option-filter-panel">
        <span class="option-filter-title">{{
          t("teachingTaskTemplate.filterCourses")
        }}</span>
        <div class="option-filter-grid course">
          <el-input
            v-model="manualCourseFilters.keyword"
            clearable
            :placeholder="t('teachingTaskTemplate.courseCodeOrName')"
          />
          <el-select
            v-model="manualCourseFilters.collegeId"
            clearable
            :placeholder="t('batchBusiness.allOfferingDepartments')"
          >
            <el-option
              v-for="item in courseColleges"
              :key="item.id"
              :label="item.name"
              :value="item.id"
            />
          </el-select>
          <el-select
            v-model="manualCourseFilters.nature"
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
        <small>{{
          t("teachingTaskTemplate.showingCountMaintainableCourses", {
            count: filteredManageableCourses.length,
          })
        }}</small>
      </div>
      <div class="form-grid three">
        <el-form-item :label="t('businessLabels.capacity')"
          ><el-input-number v-model="form.capacity" :min="1"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.startWeek')"
          ><el-input-number v-model="form.startWeek" :min="1" :max="30"
        /></el-form-item>
        <el-form-item :label="t('batchBusiness.endWeek')"
          ><el-input-number v-model="form.endWeek" :min="1" :max="30"
        /></el-form-item>
      </div>
      <el-form-item :label="t('teachingTaskTemplate.hoursPerWeek')"
        ><el-input-number v-model="form.weeklyHours" :min="1" :max="40"
      /></el-form-item>
      <div
        v-if="selectedCourse"
        :class="['hours-validation', { invalid: !hoursMatch }]"
      >
        <b>{{
          hoursMatch
            ? t("teachingTaskTemplate.hoursMatch")
            : t("teachingTaskTemplate.hoursDoNotMatch")
        }}</b>
        <span>
          {{
            t(
              "teachingTaskTemplate.weeksWeeksWeeklyHoursWeekTotalHoursTheSelectedTeachingModeRequiresExpectedHours",
              {
                weeks: form.endWeek - form.startWeek + 1,
                weekly: form.weeklyHours,
                total: plannedHours,
                expected: selectedCourseTargetHours,
              },
            )
          }}
          <template v-if="form.schedulingMode === 'Standard'">
            {{
              t(
                "teachingTaskTemplate.theHoursPracticalHoursAreScheduledSeparatelyInLabManagement",
                { hours: selectedCourse.practiceHours },
              )
            }}
          </template>
        </span>
      </div>
      <el-form-item :label="t('batchBusiness.teachingMode')">
        <el-radio-group v-model="form.schedulingMode">
          <el-radio-button value="Standard">{{
            t("workflowBatch.regularScheduling")
          }}</el-radio-button>
          <el-radio-button value="Flexible">{{
            t("workflowBatch.flexibleCourse")
          }}</el-radio-button>
        </el-radio-group>
        <small class="field-hint">
          {{
            t(
              "teachingTaskTemplate.regularSchedulingIncludesLecturesAndLabsChooseFlexibleCourseOnlyWhenNoFixedDayPeriodOrVenueIsRequired",
            )
          }}
        </small>
      </el-form-item>
      <el-form-item :label="t('teachingTaskTemplate.instructors')">
        <el-select
          v-model="form.teacherIds"
          multiple
          filterable
          @change="onTeachersChanged"
        >
          <el-option
            v-for="item in assignableTeachers"
            :key="item.id"
            :label="`${item.teacherNumber} · ${item.name}`"
            :value="item.id"
          />
        </el-select>
        <small v-if="selectedCourse" class="field-hint">{{
          t(
            "teachingTaskTemplate.onlyInstructorsApprovedOrDirectlyAssignedByTheCollegeForThisTermAreShown",
          )
        }}</small>
      </el-form-item>
      <el-form-item :label="t('teachingTaskTemplate.leadInstructor')">
        <el-select
          v-model="form.primaryTeacherId"
          clearable
          :disabled="!form.teacherIds?.length"
        >
          <el-option
            v-for="item in selectedTeachers"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
      </el-form-item>
      <el-form-item
        :label="
          t(
            'teachingTaskTemplate.linkedAdministrativeClassesOptionalForElectives',
          )
        "
      >
        <TaskClassPicker
          v-if="dialogVisible"
          v-model="form.classIds"
          :available-classes="availableClasses"
          :majors="majors"
        />
      </el-form-item>
      <el-form-item :label="t('businessLabels.notes')"
        ><el-input v-model="form.notes" type="textarea" :rows="2"
      /></el-form-item>
    </el-form>
    <template #footer
      ><el-button @click="dialogVisible = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" :loading="saving" @click="save">{{
        t("workflowBatch.saveDraft")
      }}</el-button></template
    >
  </el-dialog>
</template>
