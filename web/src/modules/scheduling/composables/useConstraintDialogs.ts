import { computed, reactive, ref, toRefs } from "vue"
import { useI18n } from "vue-i18n"
import http, { apiErrorMessage } from "../../../api/http"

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

export type ConstraintDialogsProps = {
  buildings: (LocationOption & { campusId: string })[];
  classrooms: Classroom[];
  campuses: LocationOption[];
  filteredConstraints: TaskConstraint[];
  weekdays: { label: string; value: number }[];
  periods: number[];
  timeLabel: (period: number) => string;
  termId?: string;
  loadSchedulingSettings: () => Promise<void>;
}

export function useConstraintDialogs(props: Readonly<ConstraintDialogsProps>) {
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

  const batchConstraintDialog = {
    filteredConstraints, t, constraintBatchForm, constraintBatchDialog, constraintBatchSaving,
    experimentVenueNatures, batchFilteredBuildings, batchFilteredClassrooms,
    batchFilteredExperimentBuildings, batchFilteredExperimentClassrooms, saveConstraintBatch, props,
  }

  return {
    t, constraintForm, constraintDialog, experimentVenueNatures, filteredBuildings,
    filteredClassrooms, filteredExperimentBuildings, filteredExperimentClassrooms, openConstraint,
    saveConstraint, openConstraintBatch, batchConstraintDialog,
  }
}
