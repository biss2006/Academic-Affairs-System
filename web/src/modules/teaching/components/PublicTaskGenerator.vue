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
const props = defineProps<TaskOptions & { academicTermId?: string }>();
function defaults() {
  return {
    academicTermId: props.academicTermId ?? defaultAcademicTermId(props.terms),
    courseId: undefined as string | undefined,
    classesPerTask: 3,
    startWeek: 1,
    endWeek: 16,
    weeklyHours: 2,
    classIds: new Array<string>(),
  };
}
const generationForm = reactive(defaults());
const generationDialog = ref(false);
const generating = ref(false);
const generationCourseFilters = reactive({
  keyword: "",
  collegeId: undefined as string | undefined,
});
const { teachers: eligibleTeachers, load: loadEligibleTeachers, clear: clearGenerationTeachers } =
  useEligibleTeachers(() => generationForm);
const publicCourses = computed(() =>
  props.courses.filter((item) =>
    ["GeneralRequired", "GeneralElective"].includes(item.nature),
  ),
);
const selectedGenerationCourse = computed(() =>
  publicCourses.value.find((item) => item.id === generationForm.courseId),
);
const generationPlannedHours = computed(() => plannedTaskHours(generationForm));
const generationHoursMatch = computed(
  () =>
    !selectedGenerationCourse.value ||
    generationPlannedHours.value ===
      Number(selectedGenerationCourse.value?.totalHours ?? 0),
);
const filteredPublicCourses = computed(() =>
  publicCourses.value.filter((item) =>
    courseMatches(item, generationCourseFilters),
  ),
);
const generationGroupCount = computed(() =>
  Math.ceil(
    (generationForm.classIds?.length ?? 0) /
      (generationForm.classesPerTask || 1),
  ),
);
function openGeneration() {
  Object.assign(generationForm, defaults());
  clearGenerationTeachers();
  Object.assign(generationCourseFilters, { keyword: "", collegeId: undefined });
  generationDialog.value = true;
}

async function generatePublicTasks() {
  if (
    !generationForm.academicTermId ||
    !generationForm.courseId ||
    !generationForm.classIds?.length
  ) {
    ElMessage.warning(
      t("teachingTasksScript.selectTheTermGeneralCourseAndClassesToCombine"),
    );
    return;
  }
  if (!eligibleTeachers.value.length) {
    ElMessage.warning(
      t("teachingTasksScript.thisCourseHasNoApprovedEligibleInstructors"),
    );
    return;
  }
  if (!generationHoursMatch.value) {
    ElMessage.warning(
      t("teachingTasksScript.hours", {
        target: selectedGenerationCourse.value?.totalHours ?? 0,
        planned: generationPlannedHours.value,
      }),
    );
    return;
  }
  try {
    await ElMessageBox.confirm(
      t("teachingTasksScript.generate", {
        classes: generationForm.classIds.length,
        groups: generationGroupCount.value,
        teachers: eligibleTeachers.value.length,
      }),
      t("teachingTasksScript.generateGeneralCourseTeachingTasks"),
      {
        type: "warning",
        confirmButtonText: t("teachingTasksScript.generateDrafts"),
        cancelButtonText: t("teachingTasksScript.cancel"),
      },
    );
    generating.value = true;
    const { data } = await http.post(
      "/teaching-tasks/generate-public-course",
      generationForm,
    );
    generationDialog.value = false;
    ElMessage.success(
      t("teachingTasksScript.generated", { count: data.createdCount }),
    );
    emit("saved");
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  } finally {
    generating.value = false;
  }
}

defineExpose({ openGeneration });
</script>

<template>
  <el-dialog
    v-model="generationDialog"
    :title="
      t('teachingTaskTemplate.generateTeachingTasksForMergedPublicClasses')
    "
    width="760px"
  >
    <div class="generation-notice">
      {{
        t(
          "teachingTaskTemplate.administrativeClassesAreGroupedByCodeInstructorsAreSelectedFromTheCollegeApprovedListPrioritizingThoseWithFewerTeachingTasksThisTerm",
        )
      }}
    </div>
    <el-form label-position="top">
      <div class="form-grid">
        <el-form-item :label="t('batchBusiness.offeringTerm')" required>
          <el-select
            v-model="generationForm.academicTermId"
            @change="loadEligibleTeachers"
          >
            <el-option
              v-for="item in terms"
              :key="item.id"
              :label="academicTermLabel(item)"
              :value="item.id"
              :class="academicTermOptionClass(item)"
            />
          </el-select>
        </el-form-item>
        <el-form-item
          :label="t('teachingTaskTemplate.publicCourse')"
          required
        >
          <el-select
            v-model="generationForm.courseId"
            filterable
            @change="loadEligibleTeachers"
          >
            <el-option
              v-for="item in filteredPublicCourses"
              :key="item.id"
              :label="`${item.code} · ${item.name}`"
              :value="item.id"
            />
          </el-select>
        </el-form-item>
      </div>
      <div class="option-filter-panel">
        <span class="option-filter-title">{{
          t("teachingTaskTemplate.filterPublicCourses")
        }}</span>
        <div class="option-filter-grid course compact">
          <el-input
            v-model="generationCourseFilters.keyword"
            clearable
            :placeholder="t('teachingTaskTemplate.courseCodeOrName')"
          />
          <el-select
            v-model="generationCourseFilters.collegeId"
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
        </div>
        <small>{{
          t("teachingTaskTemplate.showingCountPublicCourses", {
            count: filteredPublicCourses.length,
          })
        }}</small>
      </div>
      <el-alert
        :title="
          eligibleTeachers.length
            ? t('teachingTaskTemplate.countInstructorsApproved', {
                count: eligibleTeachers.length,
              })
            : t(
                'teachingTaskTemplate.selectACourseToViewAvailableInstructors',
              )
        "
        :type="eligibleTeachers.length ? 'success' : 'warning'"
        :closable="false"
        show-icon
      >
        <template #default>
          <span v-if="eligibleTeachers.length">{{
            eligibleTeachers
              .map((item) => item.name)
              .join(t("academicPlanning.separator"))
          }}</span>
        </template>
      </el-alert>
      <el-form-item
        :label="t('teachingTaskTemplate.administrativeClassesToMerge')"
        required
        style="margin-top: 16px"
      >
        <TaskClassPicker
          v-if="generationDialog"
          v-model="generationForm.classIds"
          :available-classes="availableClasses"
          :majors="majors"
        />
      </el-form-item>
      <div class="form-grid three">
        <el-form-item
          :label="
            t('teachingTaskTemplate.administrativeClassesPerTeachingClass')
          "
        >
          <el-input-number
            v-model="generationForm.classesPerTask"
            :min="1"
            :max="10"
          />
        </el-form-item>
        <el-form-item :label="t('batchBusiness.startWeek')">
          <el-input-number
            v-model="generationForm.startWeek"
            :min="1"
            :max="30"
          />
        </el-form-item>
        <el-form-item :label="t('batchBusiness.endWeek')">
          <el-input-number
            v-model="generationForm.endWeek"
            :min="1"
            :max="30"
          />
        </el-form-item>
      </div>
      <el-form-item :label="t('teachingTaskTemplate.hoursPerWeek')">
        <el-input-number
          v-model="generationForm.weeklyHours"
          :min="1"
          :max="40"
        />
      </el-form-item>
      <div
        v-if="selectedGenerationCourse"
        :class="['hours-validation', { invalid: !generationHoursMatch }]"
      >
        <b>{{
          generationHoursMatch
            ? t("teachingTaskTemplate.hoursMatch")
            : t("teachingTaskTemplate.hoursDoNotMatch")
        }}</b>
        <span>
          {{
            t(
              "teachingTaskTemplate.weeksWeeksWeeklyHoursWeekTotalHoursExpectedHoursBelongInTheRegularTimetableAndPracticePracticalHoursAreScheduledSeparately",
              {
                weeks: generationForm.endWeek - generationForm.startWeek + 1,
                weekly: generationForm.weeklyHours,
                total: generationPlannedHours,
                expected: regularScheduleHours(selectedGenerationCourse),
                practice: selectedGenerationCourse.practiceHours,
              },
            )
          }}
        </span>
      </div>
      <div class="generation-preview">
        {{
          t("teachingTaskTemplate.estimatedCountTeachingTaskDrafts", {
            count: generationGroupCount,
          })
        }}
      </div>
    </el-form>
    <template #footer>
      <el-button @click="generationDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        :loading="generating"
        @click="generatePublicTasks"
        >{{ t("teachingTaskTemplate.generateTeachingTaskDrafts") }}</el-button
      >
    </template>
  </el-dialog>
</template>
