import OfferingRosterDrawer from "../components/OfferingRosterDrawer.vue"
import { getDisplayLocale } from "../../../i18n"
import { useI18n } from "vue-i18n"
import { computed, onMounted, reactive, ref } from "vue"
import http, { apiErrorMessage } from "../../../api/http"
import { useAuthStore } from "../../../stores/auth"
import { defaultAcademicTermId } from "../../../utils/academicTerms"

export function useCourseSelectionPage() {
  const { t } = useI18n();

  const auth = useAuthStore();
  const managerRoles = ["SuperAdmin", "AcademicAdmin", "CollegeAdmin"];
  const isManager = computed(
    () => auth.user?.roles.some((role) => managerRoles.includes(role)) ?? false,
  );
  const canManageRounds = computed(
    () =>
      auth.user?.roles.some((role) =>
        ["SuperAdmin", "AcademicAdmin"].includes(role),
      ) ?? false,
  );
  const isStudent = computed(
    () => auth.user?.roles.includes("Student") && !isManager.value,
  );
  const terms = ref<any[]>([]);
  const gradeOptions = ref<number[]>([]);
  const rounds = ref<any[]>([]);
  const selectedRound = ref<any | null>(null);
  const offerings = ref<any[]>([]);
  const tasks = ref<any[]>([]);
  const enrollments = ref<any[]>([]);
  const loading = ref(false);
  const detailLoading = ref(false);
  const roundDialog = ref(false);
  const offeringDialog = ref(false);
  const rosterDrawer = ref<InstanceType<typeof OfferingRosterDrawer>>();
  const editingRoundId = ref("");
  const editingOfferingId = ref("");
  const previewOfferingId = ref("");
  const roundForm = reactive<Record<string, any>>({});
  const offeringForm = reactive<Record<string, any>>({});

  const statusLabels = computed<Record<string, string>>(() => ({
    Draft: t("courseSelectionScript.draft"),
    Open: t("courseSelectionScript.open"),
    Closed: t("courseSelectionScript.closed2"),
  }));
  const scopeLabels = computed<Record<string, string>>(() => ({
    All: t("courseSelectionScript.generalEnrollment"),
    RetakeOnly: t("courseSelectionScript.retakesOnly"),
  }));
  const selectedCredits = computed(() =>
    offerings.value
      .filter((item) => item.enrollmentStatus === "Enrolled")
      .reduce((sum, item) => sum + Number(item.credits), 0),
  );
  const creditPercent = computed(() => {
    const maximum = Number(selectedRound.value?.maxCredits || 1);
    return Math.min(100, Math.round((selectedCredits.value / maximum) * 100));
  });
  const selectedCount = computed(
    () =>
      offerings.value.filter((item) => item.enrollmentStatus === "Enrolled")
        .length,
  );
  const selectableTasks = computed(() => {
    const usedTaskIds = new Set(
      offerings.value
        .filter((item) => item.id !== editingOfferingId.value)
        .map((item) => item.teachingTaskId),
    );
    return tasks.value.filter((item) => !usedTaskIds.has(item.id));
  });

  function formatDateTime(value: string) {
    if (!value) return "—";
    return new Intl.DateTimeFormat(getDisplayLocale(), {
      month: "2-digit",
      day: "2-digit",
      hour: "2-digit",
      minute: "2-digit",
      hour12: false,
    }).format(new Date(value));
  }

  function roundGradeLabel(round: any) {
    const grades = (round?.eligibleGrades ?? []).map(Number);
    return grades.length
      ? grades
          .map((grade: number) =>
            t("courseSelectionScript.year", { year: grade }),
          )
          .join("、")
      : t("courseSelectionScript.allYears");
  }

  function roundLimitLabel(round: any) {
    const courseLimit = round?.maxCourseCount
      ? t("courseSelectionScript.courseLimit", { count: round.maxCourseCount })
      : t("courseSelectionScript.noCourseCountLimit");
    return t("courseSelectionScript.round", {
      grades: roundGradeLabel(round),
      limit: courseLimit,
      credits: round.maxCredits,
    });
  }

  function toPickerValue(value: string) {
    if (!value) return "";
    const date = new Date(value);
    const pad = (number: number) => String(number).padStart(2, "0");
    return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}:00`;
  }

  function toIso(value: string) {
    return new Date(value.replace(" ", "T")).toISOString();
  }

  async function loadRounds(keepSelection = true) {
    loading.value = true;
    try {
      rounds.value = (await http.get("/course-selections/rounds")).data;
      const previousId = keepSelection ? selectedRound.value?.id : undefined;
      const preferred =
        rounds.value.find((item) => item.id === previousId) ??
        rounds.value.find((item) => item.isAvailableNow && item.termIsCurrent) ??
        rounds.value.find((item) => item.termIsCurrent) ??
        rounds.value.find((item) => item.isAvailableNow) ??
        rounds.value[0];
      if (preferred) await selectRound(preferred);
      else {
        selectedRound.value = null;
        offerings.value = [];
      }
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      loading.value = false;
    }
  }

  async function selectRound(round: any) {
    selectedRound.value = round;
    offerings.value = [];
    enrollments.value = [];
    previewOfferingId.value = "";
    detailLoading.value = true;
    try {
      if (isStudent.value) {
        const [optionResponse, enrollmentResponse] = await Promise.all([
          http.get("/course-selections/student/options", {
            params: { roundId: round.id },
          }),
          http.get("/course-selections/student/enrollments", {
            params: { academicTermId: round.academicTermId },
          }),
        ]);
        offerings.value = optionResponse.data.offerings;
        enrollments.value = enrollmentResponse.data;
      } else {
        offerings.value = (
          await http.get(`/course-selections/rounds/${round.id}/offerings`)
        ).data;
        if (round.status === "Draft") await loadTasks(round.academicTermId);
      }
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      detailLoading.value = false;
    }
  }

  async function loadTasks(academicTermId: string) {
    const { data } = await http.get("/teaching-tasks/options", {
      params: {
        academicTermId,
        status: "Published",
      },
    });
    tasks.value = data;
  }

  function openRound(round?: any) {
    editingRoundId.value = round?.id ?? "";
    const now = new Date();
    const ends = new Date(now.getTime() + 7 * 86400000);
    const withdrawal = new Date(now.getTime() + 14 * 86400000);
    Object.assign(roundForm, {
      academicTermId: round?.academicTermId ?? defaultAcademicTermId(terms.value),
      name: round?.name ?? "",
      startsAt: round
        ? toPickerValue(round.startsAt)
        : toPickerValue(now.toISOString()),
      endsAt: round
        ? toPickerValue(round.endsAt)
        : toPickerValue(ends.toISOString()),
      withdrawalEndsAt: round
        ? toPickerValue(round.withdrawalEndsAt)
        : toPickerValue(withdrawal.toISOString()),
      maxCredits: round?.maxCredits ?? 30,
      maxCourseCount: round?.maxCourseCount ?? undefined,
      scope: round?.scope ?? "All",
      eligibleGrades: [...(round?.eligibleGrades ?? [])],
      notes: round?.notes ?? "",
    });
    roundDialog.value = true;
  }

  async function saveRound() {
    if (!roundForm.academicTermId || !roundForm.name?.trim()) {
      ElMessage.warning(
        t("courseSelectionScript.selectATermAndEnterTheRoundName"),
      );
      return;
    }
    try {
      const payload = {
        ...roundForm,
        maxCourseCount: roundForm.maxCourseCount || null,
        eligibleGrades: roundForm.eligibleGrades ?? [],
        startsAt: toIso(roundForm.startsAt),
        endsAt: toIso(roundForm.endsAt),
        withdrawalEndsAt: toIso(roundForm.withdrawalEndsAt),
      };
      if (editingRoundId.value) {
        await http.put(
          `/course-selections/rounds/${editingRoundId.value}`,
          payload,
        );
      } else {
        await http.post("/course-selections/rounds", payload);
      }
      roundDialog.value = false;
      ElMessage.success(
        editingRoundId.value
          ? t("courseSelectionScript.enrollmentRoundUpdated")
          : t("courseSelectionScript.enrollmentRoundDraftCreated"),
      );
      await loadRounds(false);
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function deleteRound(round: any) {
    try {
      await ElMessageBox.confirm(
        t("courseSelectionScript.delete", { name: round.name }),
        t("courseSelectionScript.deleteDraft"),
        {
          type: "warning",
        },
      );
      await http.delete(`/course-selections/rounds/${round.id}`);
      await loadRounds(false);
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function openSelection(round: any) {
    try {
      await ElMessageBox.confirm(
        t(
          "courseSelectionScript.openingLocksTheRoundAndClassSettingsStudentsCanEnrollDuringTheConfiguredWindow",
        ),
        t("courseSelectionScript.openEnrollment"),
        {
          type: "warning",
          confirmButtonText: t("courseSelectionScript.confirmOpening"),
          cancelButtonText: t("courseSelectionScript.cancel"),
        },
      );
      await http.post(`/course-selections/rounds/${round.id}/open`);
      ElMessage.success(t("courseSelectionScript.enrollmentRoundOpened"));
      await loadRounds();
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function closeSelection(round: any) {
    try {
      await ElMessageBox.confirm(
        t(
          "courseSelectionScript.afterClosingStudentsCannotEnrollOrWithdrawParticipantsWillReceiveTheirFinalResults",
        ),
        t("courseSelectionScript.closeEnrollment"),
        {
          type: "warning",
          confirmButtonText: t("courseSelectionScript.confirmClosing"),
          cancelButtonText: t("courseSelectionScript.cancel"),
        },
      );
      const { data } = await http.post(
        `/course-selections/rounds/${round.id}/close`,
      );
      ElMessage.success(
        t("courseSelectionScript.closed", { count: data.notifiedStudentCount }),
      );
      await loadRounds();
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  function openOffering(offering?: any) {
    editingOfferingId.value = offering?.id ?? "";
    Object.assign(offeringForm, {
      teachingTaskId: offering?.teachingTaskId,
      capacity: offering?.capacity ?? 60,
      isOpenToAll: offering?.isOpenToAll ?? false,
      notes: offering?.notes ?? "",
    });
    offeringDialog.value = true;
  }

  function onTaskChanged(taskId: string) {
    const task = tasks.value.find((item) => item.id === taskId);
    if (task) offeringForm.capacity = task.capacity;
  }

  async function saveOffering() {
    if (!offeringForm.teachingTaskId) {
      ElMessage.warning(
        t("courseSelectionScript.selectATeachingClassToAddToEnrollment"),
      );
      return;
    }
    try {
      const base = `/course-selections/rounds/${selectedRound.value.id}/offerings`;
      if (editingOfferingId.value) {
        await http.put(`${base}/${editingOfferingId.value}`, offeringForm);
      } else {
        await http.post(base, offeringForm);
      }
      offeringDialog.value = false;
      ElMessage.success(
        editingOfferingId.value
          ? t("courseSelectionScript.teachingClassSettingsUpdated")
          : t("courseSelectionScript.teachingClassAddedToThisRound"),
      );
      await selectRound(selectedRound.value);
      await loadRounds();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function deleteOffering(offering: any) {
    try {
      await ElMessageBox.confirm(
        t("courseSelectionScript.removeOffering", { name: offering.taskName }),
        t("courseSelectionScript.removeTeachingClass"),
        {
          type: "warning",
        },
      );
      await http.delete(
        `/course-selections/rounds/${selectedRound.value.id}/offerings/${offering.id}`,
      );
      await selectRound(selectedRound.value);
    } catch (error: any) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function refreshRound() {
    if (selectedRound.value) await selectRound(selectedRound.value);
  }

  onMounted(async () => {
    try {
      if (isManager.value) {
        const [termResponse, optionResponse] = await Promise.all([
          http.get("/base-data/terms"),
          canManageRounds.value
            ? http.get("/course-selections/configuration-options")
            : Promise.resolve({ data: { grades: [] } }),
        ]);
        terms.value = termResponse.data;
        gradeOptions.value = optionResponse.data.grades;
      }
      await loadRounds(false);
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  });

  const selectionRoundDialog = { t, terms, gradeOptions, roundDialog, editingRoundId, roundForm, saveRound }

  return {
    t, isManager, canManageRounds, isStudent, rounds, selectedRound, offerings, enrollments, loading,
    detailLoading, offeringDialog, rosterDrawer, editingOfferingId, previewOfferingId, offeringForm,
    statusLabels, scopeLabels, selectedCredits, creditPercent, selectedCount, selectableTasks,
    formatDateTime, roundGradeLabel, roundLimitLabel, loadRounds, selectRound, openRound,
    deleteRound, openSelection, closeSelection, openOffering, onTaskChanged, saveOffering,
    deleteOffering, refreshRound, selectionRoundDialog,
  }
}
