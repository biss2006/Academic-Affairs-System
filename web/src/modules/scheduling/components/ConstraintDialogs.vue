<script setup lang="ts">
import { computed, reactive, ref, toRefs } from "vue";
import { useI18n } from "vue-i18n";
import http, { apiErrorMessage } from "../../../api/http";

interface Scope {
  requiredCampusId?: string;
  requiredBuildingId?: string;
  experimentRequiredCampusId?: string;
  experimentRequiredBuildingId?: string;
  allowedClassroomIds: string[];
  allowedExperimentClassroomIds: string[];
  allowedDayOfWeeks: number[];
  earliestPeriod?: number;
  latestPeriod?: number;
  preferredDayOfWeeks?: number[];
  preferredEarliestPeriod?: number;
  preferredLatestPeriod?: number;
  schedulingMode: string;
  requiresClassroom: boolean;
}

interface TaskConstraint extends Scope {
  id: string;
  taskNumber: string;
  name: string;
  coursePracticeHours: number;
  allowedExperimentVenueNatures: number;
}

interface LocationOption { id: string; name: string }
interface Classroom extends LocationOption {
  buildingId: string;
  buildingName: string;
  campusId: string;
  teachingVenueNature: string | number;
  capacity: number;
  roomType: string;
}

const props = defineProps<{
  buildings: (LocationOption & { campusId: string })[];
  classrooms: Classroom[];
  campuses: LocationOption[];
  filteredConstraints: TaskConstraint[];
  weekdays: { label: string; value: number }[];
  periods: number[];
  timeLabel: (period: number) => string;
  termId?: string;
  loadSchedulingSettings: () => Promise<void>;
}>();
const { buildings, classrooms, filteredConstraints, termId } = toRefs(props);
const { t } = useI18n();
const constraintForm = reactive<Partial<Scope> & {
  title?: string;
  teachingTaskId?: string;
  coursePracticeHours?: number;
  allowedExperimentVenueNatures?: number[];
}>({});
const constraintBatchForm = reactive<Partial<Scope> & {
  updateSchedulingMode?: boolean;
  updateRequiresClassroom?: boolean;
  updateClassroomScope?: boolean;
  updateExperimentClassroomScope?: boolean;
  updateDays?: boolean;
  updatePeriodRange?: boolean;
  allowedExperimentVenueNatures?: number[];
}>({});
const constraintDialog = ref(false);
const constraintBatchDialog = ref(false);
const constraintBatchSaving = ref(false);
const experimentVenueNatures = computed(() => [
  { value: 1, label: t("schedulesScript.generalClassroom") },
  { value: 2, label: t("schedulesScript.laboratory") },
  { value: 4, label: t("schedulesScript.trainingRoom") },
  { value: 8, label: t("schedulesScript.computerLab") },
  { value: 16, label: t("schedulesScript.languageLab") },
  { value: 32, label: t("schedulesScript.sportsVenue") },
  { value: 64, label: t("schedulesScript.artsVenue") },
]);
const venueNatureValue = (value: unknown) => {
  if (typeof value === "number") return value;
  if (typeof value !== "string") return 0;
  const names: Record<string, number> = {
    GeneralClassroom: 1,
    Laboratory: 2,
    TrainingRoom: 4,
    ComputerLab: 8,
    LanguageLab: 16,
    SportsVenue: 32,
    ArtsVenue: 64,
  };
  return value
    .split(",")
    .reduce((sum, name) => sum | (names[name.trim()] ?? 0), 0);
};
const filteredBuildings = computed(() =>
  constraintForm.requiredCampusId
    ? buildings.value.filter(
        (item) => item.campusId === constraintForm.requiredCampusId,
      )
    : buildings.value,
);
const filteredClassrooms = computed(() =>
  classrooms.value.filter(
    (item) =>
      (!constraintForm.requiredCampusId ||
        item.campusId === constraintForm.requiredCampusId) &&
      (!constraintForm.requiredBuildingId ||
        item.buildingId === constraintForm.requiredBuildingId),
  ),
);
const filteredExperimentBuildings = computed(() =>
  constraintForm.experimentRequiredCampusId
    ? buildings.value.filter(
        (item) => item.campusId === constraintForm.experimentRequiredCampusId,
      )
    : buildings.value,
);
const filteredExperimentClassrooms = computed(() =>
  classrooms.value.filter(
    (item) =>
      (!constraintForm.experimentRequiredCampusId ||
        item.campusId === constraintForm.experimentRequiredCampusId) &&
      (!constraintForm.experimentRequiredBuildingId ||
        item.buildingId === constraintForm.experimentRequiredBuildingId) &&
      (!(constraintForm.allowedExperimentVenueNatures ?? []).length ||
        (venueNatureValue(item.teachingVenueNature) &
          (constraintForm.allowedExperimentVenueNatures ?? []).reduce(
            (value: number, nature: number) => value | nature,
            0,
          )) !==
          0),
  ),
);
const batchFilteredBuildings = computed(() =>
  constraintBatchForm.requiredCampusId
    ? buildings.value.filter(
        (item) => item.campusId === constraintBatchForm.requiredCampusId,
      )
    : buildings.value,
);
const batchFilteredClassrooms = computed(() =>
  classrooms.value.filter(
    (item) =>
      (!constraintBatchForm.requiredCampusId ||
        item.campusId === constraintBatchForm.requiredCampusId) &&
      (!constraintBatchForm.requiredBuildingId ||
        item.buildingId === constraintBatchForm.requiredBuildingId),
  ),
);
const batchFilteredExperimentBuildings = computed(() =>
  constraintBatchForm.experimentRequiredCampusId
    ? buildings.value.filter(
        (item) =>
          item.campusId === constraintBatchForm.experimentRequiredCampusId,
      )
    : buildings.value,
);
const batchFilteredExperimentClassrooms = computed(() =>
  classrooms.value.filter(
    (item) =>
      (!constraintBatchForm.experimentRequiredCampusId ||
        item.campusId === constraintBatchForm.experimentRequiredCampusId) &&
      (!constraintBatchForm.experimentRequiredBuildingId ||
        item.buildingId === constraintBatchForm.experimentRequiredBuildingId) &&
      (!(constraintBatchForm.allowedExperimentVenueNatures ?? []).length ||
        (venueNatureValue(item.teachingVenueNature) &
          (constraintBatchForm.allowedExperimentVenueNatures ?? []).reduce(
            (value: number, nature: number) => value | nature,
            0,
          )) !==
          0),
  ),
);
function openConstraint(item: TaskConstraint) {
  Object.assign(constraintForm, {
    teachingTaskId: item.id,
    title: `${item.taskNumber} · ${item.name}`,
    coursePracticeHours: item.coursePracticeHours,
    schedulingMode: item.schedulingMode,
    requiresClassroom: item.requiresClassroom,
    requiredCampusId: item.requiredCampusId,
    requiredBuildingId: item.requiredBuildingId,
    experimentRequiredCampusId: item.experimentRequiredCampusId,
    experimentRequiredBuildingId: item.experimentRequiredBuildingId,
    allowedClassroomIds: [...item.allowedClassroomIds],
    allowedExperimentClassroomIds: [...item.allowedExperimentClassroomIds],
    allowedExperimentVenueNatures: experimentVenueNatures.value
      .filter(
        (nature) =>
          (Number(item.allowedExperimentVenueNatures) & nature.value) !== 0,
      )
      .map((nature) => nature.value),
    allowedDayOfWeeks: item.allowedDayOfWeeks.length
      ? [...item.allowedDayOfWeeks]
      : [1, 2, 3, 4, 5],
    earliestPeriod: item.earliestPeriod,
    latestPeriod: item.latestPeriod,
    preferredDayOfWeeks: [...(item.preferredDayOfWeeks ?? [])],
    preferredEarliestPeriod: item.preferredEarliestPeriod,
    preferredLatestPeriod: item.preferredLatestPeriod,
  });
  constraintDialog.value = true;
}

async function saveConstraint() {
  try {
    const payload = {
      schedulingMode: constraintForm.schedulingMode,
      requiresClassroom: constraintForm.requiresClassroom,
      requiredCampusId: constraintForm.requiredCampusId || null,
      requiredBuildingId: constraintForm.requiredBuildingId || null,
      experimentRequiredCampusId:
        constraintForm.experimentRequiredCampusId || null,
      experimentRequiredBuildingId:
        constraintForm.experimentRequiredBuildingId || null,
      allowedClassroomIds: constraintForm.allowedClassroomIds ?? [],
      allowedExperimentClassroomIds:
        constraintForm.allowedExperimentClassroomIds ?? [],
      allowedExperimentVenueNatures: (
        constraintForm.allowedExperimentVenueNatures ?? []
      ).reduce((value: number, nature: number) => value | nature, 0),
      allowedDayOfWeeks: constraintForm.allowedDayOfWeeks ?? [],
      earliestPeriod: constraintForm.earliestPeriod || null,
      latestPeriod: constraintForm.latestPeriod || null,
      preferredDayOfWeeks: constraintForm.preferredDayOfWeeks ?? [],
      preferredEarliestPeriod: constraintForm.preferredEarliestPeriod || null,
      preferredLatestPeriod: constraintForm.preferredLatestPeriod || null,
    };
    await http.put(
      `/schedules/constraints/${constraintForm.teachingTaskId}`,
      payload,
    );
    constraintDialog.value = false;
    ElMessage.success(t("schedulesScript.schedulingConstraintsSaved"));
    await props.loadSchedulingSettings();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function openConstraintBatch() {
  if (!filteredConstraints.value.length) {
    ElMessage.warning(
      t("schedulesScript.noEditableTeachingTasksMatchTheCurrentFilters"),
    );
    return;
  }
  Object.assign(constraintBatchForm, {
    updateSchedulingMode: false,
    schedulingMode: "Standard",
    updateRequiresClassroom: false,
    requiresClassroom: true,
    updateClassroomScope: false,
    requiredCampusId: undefined,
    requiredBuildingId: undefined,
    allowedClassroomIds: [],
    updateExperimentClassroomScope: false,
    experimentRequiredCampusId: undefined,
    experimentRequiredBuildingId: undefined,
    allowedExperimentVenueNatures: [],
    allowedExperimentClassroomIds: [],
    updateDays: false,
    allowedDayOfWeeks: [1, 2, 3, 4, 5],
    updatePeriodRange: false,
    earliestPeriod: undefined,
    latestPeriod: undefined,
  });
  constraintBatchDialog.value = true;
}

async function saveConstraintBatch() {
  if (
    !constraintBatchForm.updateSchedulingMode &&
    !constraintBatchForm.updateRequiresClassroom &&
    !constraintBatchForm.updateClassroomScope &&
    !constraintBatchForm.updateExperimentClassroomScope &&
    !constraintBatchForm.updateDays &&
    !constraintBatchForm.updatePeriodRange
  ) {
    ElMessage.warning(t("schedulesScript.selectAtLeastOneSettingToChange"));
    return;
  }
  const targets = [...filteredConstraints.value];
  try {
    await ElMessageBox.confirm(
      t("schedulesScript.confirmBulk", { count: targets.length }),
      t("schedulesScript.changeSchedulingConstraintsInBulk"),
      {
        type: "warning",
        confirmButtonText: t("schedulesScript.updateFilteredResults"),
        cancelButtonText: t("schedulesScript.cancel"),
      },
    );
    constraintBatchSaving.value = true;
    const flexible =
      constraintBatchForm.updateSchedulingMode &&
      constraintBatchForm.schedulingMode === "Flexible";
    const updateClassroomScope =
      !flexible &&
      !(
        constraintBatchForm.updateRequiresClassroom &&
        !constraintBatchForm.requiresClassroom
      ) &&
      constraintBatchForm.updateClassroomScope;
    const updateExperimentClassroomScope =
      !flexible &&
      !(
        constraintBatchForm.updateRequiresClassroom &&
        !constraintBatchForm.requiresClassroom
      ) &&
      constraintBatchForm.updateExperimentClassroomScope;
    const { data } = await http.put("/schedules/constraints/batch", {
      academicTermId: termId?.value,
      teachingTaskIds: targets.map((item) => item.id),
      schedulingMode: constraintBatchForm.updateSchedulingMode
        ? constraintBatchForm.schedulingMode
        : null,
      requiresClassroom:
        !flexible && constraintBatchForm.updateRequiresClassroom
          ? constraintBatchForm.requiresClassroom
          : null,
      updateClassroomScope,
      requiredCampusId: updateClassroomScope
        ? constraintBatchForm.requiredCampusId || null
        : null,
      requiredBuildingId: updateClassroomScope
        ? constraintBatchForm.requiredBuildingId || null
        : null,
      allowedClassroomIds: updateClassroomScope
        ? constraintBatchForm.allowedClassroomIds
        : null,
      updateExperimentClassroomScope,
      experimentRequiredCampusId: updateExperimentClassroomScope
        ? constraintBatchForm.experimentRequiredCampusId || null
        : null,
      experimentRequiredBuildingId: updateExperimentClassroomScope
        ? constraintBatchForm.experimentRequiredBuildingId || null
        : null,
      allowedExperimentVenueNatures: updateExperimentClassroomScope
        ? (constraintBatchForm.allowedExperimentVenueNatures ?? []).reduce(
            (value: number, nature: number) => value | nature,
            0,
          )
        : null,
      allowedExperimentClassroomIds: updateExperimentClassroomScope
        ? constraintBatchForm.allowedExperimentClassroomIds
        : null,
      allowedDayOfWeeks:
        !flexible && constraintBatchForm.updateDays
          ? constraintBatchForm.allowedDayOfWeeks
          : null,
      updatePeriodRange: !flexible && constraintBatchForm.updatePeriodRange,
      earliestPeriod:
        !flexible && constraintBatchForm.updatePeriodRange
          ? constraintBatchForm.earliestPeriod || null
          : null,
      latestPeriod:
        !flexible && constraintBatchForm.updatePeriodRange
          ? constraintBatchForm.latestPeriod || null
          : null,
    });
    constraintBatchDialog.value = false;
    ElMessage.success(
      t("schedulesScript.updated", { count: data.affectedCount }),
    );
    await props.loadSchedulingSettings();
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  } finally {
    constraintBatchSaving.value = false;
  }
}

defineExpose({ openConstraint, openConstraintBatch });
</script>

<template>
  <el-dialog
    v-model="constraintDialog"
    :title="t('schedulesTemplate.setCourseSchedulingConstraints')"
    width="720px"
  >
    <div class="constraint-title">{{ constraintForm.title }}</div>
    <el-form label-position="top">
      <el-form-item :label="t('batchBusiness.teachingMode')">
        <el-radio-group v-model="constraintForm.schedulingMode">
          <el-radio-button value="Standard">{{
            t("workflowBatch.regularScheduling")
          }}</el-radio-button>
          <el-radio-button value="Flexible">{{
            t("workflowBatch.flexibleCourse")
          }}</el-radio-button>
        </el-radio-group>
        <small class="field-hint">{{
          t(
            "schedulesTemplate.flexibleCoursesAreExcludedFromAutomaticSchedulingAndShownSeparatelyOnClassAndPersonalTimetables",
          )
        }}</small>
      </el-form-item>
      <template v-if="constraintForm.schedulingMode === 'Standard'">
        <el-form-item>
          <el-switch
            v-model="constraintForm.requiresClassroom"
            :active-text="t('schedulesTemplate.classroomRequired2')"
            in:active-text="t('schedulesTemplate.noClassroomRequired')"
          />
        </el-form-item>
        <template v-if="constraintForm.requiresClassroom">
          <div class="form-grid">
            <el-form-item :label="t('schedulesTemplate.restrictCampus')">
              <el-select
                v-model="constraintForm.requiredCampusId"
                clearable
                @change="
                  constraintForm.requiredBuildingId = undefined;
                  constraintForm.allowedClassroomIds = [];
                "
              >
                <el-option
                  v-for="item in campuses"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
            </el-form-item>
            <el-form-item :label="t('schedulesTemplate.restrictBuilding')">
              <el-select
                v-model="constraintForm.requiredBuildingId"
                clearable
                @change="constraintForm.allowedClassroomIds = []"
              >
                <el-option
                  v-for="item in filteredBuildings"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
            </el-form-item>
          </div>
          <el-form-item
            :label="t('schedulesTemplate.selectAvailableClassrooms')"
          >
            <el-select
              v-model="constraintForm.allowedClassroomIds"
              multiple
              filterable
              collapse-tags
            >
              <el-option
                v-for="item in filteredClassrooms"
                :key="item.id"
                :label="
                  t('schedulesDynamic.room', {
                    building: item.buildingName,
                    name: item.name,
                    capacity: item.capacity,
                  })
                "
                :value="item.id"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('schedulesTemplate.allowedLabVenueTypes')">
            <el-checkbox-group
              v-model="constraintForm.allowedExperimentVenueNatures"
            >
              <el-checkbox
                v-for="nature in experimentVenueNatures"
                :key="nature.value"
                :value="nature.value"
                >{{ nature.label }}</el-checkbox
              >
            </el-checkbox-group>
            <small class="field-hint">{{
              t(
                "schedulesTemplate.appliesOnlyToLabSessionsIfNoneAreSelectedAllLabTeachingVenuesAreAllowed",
              )
            }}</small>
          </el-form-item>
          <section
            v-if="constraintForm.coursePracticeHours"
            class="experiment-classroom-scope"
          >
            <div class="experiment-classroom-scope__title">
              {{ t("schedulesTemplate.selectAvailableLabVenues") }}
            </div>
            <div class="form-grid">
              <el-form-item :label="t('schedulesTemplate.restrictLabCampus')">
                <el-select
                  v-model="constraintForm.experimentRequiredCampusId"
                  clearable
                  @change="
                    constraintForm.experimentRequiredBuildingId = undefined;
                    constraintForm.allowedExperimentClassroomIds = [];
                  "
                >
                  <el-option
                    v-for="item in campuses"
                    :key="item.id"
                    :label="item.name"
                    :value="item.id"
                  />
                </el-select>
              </el-form-item>
              <el-form-item
                :label="t('schedulesTemplate.restrictLabBuilding')"
              >
                <el-select
                  v-model="constraintForm.experimentRequiredBuildingId"
                  clearable
                  @change="constraintForm.allowedExperimentClassroomIds = []"
                >
                  <el-option
                    v-for="item in filteredExperimentBuildings"
                    :key="item.id"
                    :label="item.name"
                    :value="item.id"
                  />
                </el-select>
              </el-form-item>
            </div>
            <el-form-item
              :label="t('schedulesTemplate.selectAvailableLabVenues')"
            >
              <el-select
                v-model="constraintForm.allowedExperimentClassroomIds"
                multiple
                filterable
                collapse-tags
              >
                <el-option
                  v-for="item in filteredExperimentClassrooms"
                  :key="item.id"
                  :label="
                    t('schedulesDynamic.roomType', {
                      building: item.buildingName,
                      name: item.name,
                      type: item.roomType,
                      capacity: item.capacity,
                    })
                  "
                  :value="item.id"
                />
              </el-select>
              <small class="field-hint">{{
                t(
                  "schedulesTemplate.chooseLabsWithinTheAllowedVenueTypesLeaveEmptyToFilterAutomaticallyByType",
                )
              }}</small>
            </el-form-item>
          </section>
        </template>
        <el-form-item :label="t('schedulesTemplate.allowedTeachingDays')">
          <el-checkbox-group v-model="constraintForm.allowedDayOfWeeks">
            <el-checkbox
              v-for="day in weekdays"
              :key="day.value"
              :value="day.value"
              >{{ day.label }}</el-checkbox
            >
          </el-checkbox-group>
        </el-form-item>
        <div class="form-grid">
          <el-form-item :label="t('schedulesTemplate.earliestStartPeriod')">
            <el-select v-model="constraintForm.earliestPeriod" clearable>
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
          <el-form-item :label="t('schedulesTemplate.latestEndPeriod')">
            <el-select v-model="constraintForm.latestPeriod" clearable>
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
        </div>
        <el-divider content-position="left">{{
          t("schedulesTemplate.schedulingPreferencesOptional")
        }}</el-divider>
        <el-form-item :label="t('schedulesTemplate.preferredDays')">
          <el-checkbox-group v-model="constraintForm.preferredDayOfWeeks">
            <el-checkbox
              v-for="day in weekdays"
              :key="day.value"
              :value="day.value"
              >{{ day.label }}</el-checkbox
            >
          </el-checkbox-group>
          <small class="field-hint">{{
            t(
              "schedulesTemplate.notAHardConstraintTheAlgorithmPrefersTheseDaysWhenConflictFree",
            )
          }}</small>
        </el-form-item>
        <div class="form-grid">
          <el-form-item
            :label="t('schedulesTemplate.preferredEarliestStart')"
          >
            <el-select
              v-model="constraintForm.preferredEarliestPeriod"
              clearable
            >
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
          <el-form-item :label="t('schedulesTemplate.preferredLatestEnd')">
            <el-select
              v-model="constraintForm.preferredLatestPeriod"
              clearable
            >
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
        </div>
      </template>
    </el-form>
    <template #footer>
      <el-button @click="constraintDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" @click="saveConstraint">{{
        t("schedulesTemplate.saveConstraints")
      }}</el-button>
    </template>
  </el-dialog>

  <el-dialog
    v-model="constraintBatchDialog"
    :title="t('schedulesTemplate.bulkEditFilteredResults')"
    width="720px"
  >
    <div class="constraint-title">
      {{
        t("schedulesDynamic.affects", { count: filteredConstraints.length })
      }}
    </div>
    <el-alert
      :title="
        t(
          'schedulesTemplate.selectOnlySettingsToChangeUnselectedSettingsKeepTheirValues',
        )
      "
      type="info"
      :closable="false"
      show-icon
    />
    <el-form label-position="top" class="constraint-batch-form">
      <el-checkbox v-model="constraintBatchForm.updateSchedulingMode">{{
        t("schedulesTemplate.changeTeachingMode")
      }}</el-checkbox>
      <el-form-item
        v-if="constraintBatchForm.updateSchedulingMode"
        :label="t('schedulesTemplate.setTeachingMode')"
      >
        <el-radio-group v-model="constraintBatchForm.schedulingMode">
          <el-radio-button value="Standard">{{
            t("workflowBatch.regularScheduling")
          }}</el-radio-button>
          <el-radio-button value="Flexible">{{
            t("workflowBatch.flexibleCourse")
          }}</el-radio-button>
        </el-radio-group>
      </el-form-item>
      <template
        v-if="
          !(
            constraintBatchForm.updateSchedulingMode &&
            constraintBatchForm.schedulingMode === 'Flexible'
          )
        "
      >
        <el-checkbox v-model="constraintBatchForm.updateRequiresClassroom">{{
          t("schedulesTemplate.changeVenueRequirement")
        }}</el-checkbox>
        <el-form-item
          v-if="constraintBatchForm.updateRequiresClassroom"
          :label="t('schedulesTemplate.setVenueRequirement')"
        >
          <el-switch
            v-model="constraintBatchForm.requiresClassroom"
            :active-text="t('schedulesTemplate.classroomRequired2')"
            in:active-text="t('schedulesTemplate.noClassroomRequired')"
            @change="
              !constraintBatchForm.requiresClassroom &&
              (constraintBatchForm.updateClassroomScope = false)
            "
          />
        </el-form-item>
        <template
          v-if="
            !(
              constraintBatchForm.updateRequiresClassroom &&
              !constraintBatchForm.requiresClassroom
            )
          "
        >
          <el-checkbox v-model="constraintBatchForm.updateClassroomScope">
            {{ t("schedulesTemplate.setClassroomScopeInBulk") }}
          </el-checkbox>
          <div
            v-if="constraintBatchForm.updateClassroomScope"
            class="batch-classroom-scope"
          >
            <el-alert
              :title="
                t(
                  'schedulesTemplate.setsClassroomRequiredLeavingCampusBuildingAndClassroomsEmptyClearsExistingRestrictionsAndPermitsAutomaticAssignment',
                )
              "
              type="warning"
              :closable="false"
              show-icon
            />
            <div class="form-grid">
              <el-form-item
                :label="t('schedulesTemplate.setCampusRestriction')"
              >
                <el-select
                  v-model="constraintBatchForm.requiredCampusId"
                  clearable
                  @change="
                    constraintBatchForm.requiredBuildingId = undefined;
                    constraintBatchForm.allowedClassroomIds = [];
                  "
                >
                  <el-option
                    v-for="item in campuses"
                    :key="item.id"
                    :label="item.name"
                    :value="item.id"
                  />
                </el-select>
              </el-form-item>
              <el-form-item
                :label="t('schedulesTemplate.setBuildingRestriction')"
              >
                <el-select
                  v-model="constraintBatchForm.requiredBuildingId"
                  clearable
                  @change="constraintBatchForm.allowedClassroomIds = []"
                >
                  <el-option
                    v-for="item in batchFilteredBuildings"
                    :key="item.id"
                    :label="item.name"
                    :value="item.id"
                  />
                </el-select>
              </el-form-item>
            </div>
            <el-form-item
              :label="t('schedulesTemplate.setAvailableClassrooms')"
            >
              <el-select
                v-model="constraintBatchForm.allowedClassroomIds"
                multiple
                filterable
                collapse-tags
                collapse-tags-tooltip
                :placeholder="
                  t('schedulesTemplate.leaveEmptyToAllowAnyClassroomInScope')
                "
              >
                <el-option
                  v-for="item in batchFilteredClassrooms"
                  :key="item.id"
                  :label="
                    t('schedulesDynamic.room', {
                      building: item.buildingName,
                      name: item.name,
                      capacity: item.capacity,
                    })
                  "
                  :value="item.id"
                />
              </el-select>
            </el-form-item>
          </div>
        </template>
        <el-checkbox
          v-model="constraintBatchForm.updateExperimentClassroomScope"
        >
          {{ t("schedulesTemplate.setLabVenuesInBulk") }}
        </el-checkbox>
        <div
          v-if="constraintBatchForm.updateExperimentClassroomScope"
          class="batch-classroom-scope"
        >
          <el-alert
            :title="
              t(
                'schedulesTemplate.appliesOnlyToTasksWithLabHoursWithoutSpecificVenuesAssignmentUsesVenueTypes',
              )
            "
            type="warning"
            :closable="false"
            show-icon
          />
          <el-form-item
            :label="t('schedulesTemplate.setAllowedLabVenueTypes')"
          >
            <el-checkbox-group
              v-model="constraintBatchForm.allowedExperimentVenueNatures"
            >
              <el-checkbox
                v-for="nature in experimentVenueNatures"
                :key="nature.value"
                :value="nature.value"
                >{{ nature.label }}</el-checkbox
              >
            </el-checkbox-group>
          </el-form-item>
          <div class="form-grid">
            <el-form-item
              :label="t('schedulesTemplate.setLabCampusRestriction')"
            >
              <el-select
                v-model="constraintBatchForm.experimentRequiredCampusId"
                clearable
                @change="
                  constraintBatchForm.experimentRequiredBuildingId =
                    undefined;
                  constraintBatchForm.allowedExperimentClassroomIds = [];
                "
              >
                <el-option
                  v-for="item in campuses"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
            </el-form-item>
            <el-form-item
              :label="t('schedulesTemplate.setLabBuildingRestriction')"
            >
              <el-select
                v-model="constraintBatchForm.experimentRequiredBuildingId"
                clearable
                @change="
                  constraintBatchForm.allowedExperimentClassroomIds = []
                "
              >
                <el-option
                  v-for="item in batchFilteredExperimentBuildings"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
            </el-form-item>
          </div>
          <el-form-item :label="t('schedulesTemplate.setAvailableLabVenues')">
            <el-select
              v-model="constraintBatchForm.allowedExperimentClassroomIds"
              multiple
              filterable
              collapse-tags
              :placeholder="
                t(
                  'schedulesTemplate.leaveEmptyToAllowAnyLabVenueOfAnAllowedType',
                )
              "
            >
              <el-option
                v-for="item in batchFilteredExperimentClassrooms"
                :key="item.id"
                :label="
                  t('schedulesDynamic.roomType', {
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
        </div>
        <el-checkbox v-model="constraintBatchForm.updateDays">{{
          t("schedulesTemplate.changeAllowedDays")
        }}</el-checkbox>
        <el-form-item
          v-if="constraintBatchForm.updateDays"
          :label="t('schedulesTemplate.setAllowedTeachingDays')"
        >
          <el-checkbox-group v-model="constraintBatchForm.allowedDayOfWeeks">
            <el-checkbox
              v-for="day in weekdays"
              :key="day.value"
              :value="day.value"
              >{{ day.label }}</el-checkbox
            >
          </el-checkbox-group>
        </el-form-item>
        <el-checkbox v-model="constraintBatchForm.updatePeriodRange">{{
          t("schedulesTemplate.changePeriodRange")
        }}</el-checkbox>
        <div v-if="constraintBatchForm.updatePeriodRange" class="form-grid">
          <el-form-item
            :label="t('schedulesTemplate.setEarliestStartPeriod')"
          >
            <el-select v-model="constraintBatchForm.earliestPeriod" clearable>
              <el-option
                v-for="period in periods"
                :key="period"
                :label="t('schedulesDynamic.period', { period })"
                :value="period"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('schedulesTemplate.setLatestEndPeriod')">
            <el-select v-model="constraintBatchForm.latestPeriod" clearable>
              <el-option
                v-for="period in periods"
                :key="period"
                :label="t('schedulesDynamic.period', { period })"
                :value="period"
              />
            </el-select>
          </el-form-item>
        </div>
      </template>
    </el-form>
    <template #footer>
      <el-button @click="constraintBatchDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        :loading="constraintBatchSaving"
        @click="saveConstraintBatch"
      >
        {{ t("schedulesTemplate.updateFilteredResults") }}
      </el-button>
    </template>
  </el-dialog>
</template>
