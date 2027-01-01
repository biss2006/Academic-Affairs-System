import { useI18n } from "vue-i18n"
import { computed, onMounted, reactive, ref } from "vue"
import http, { apiErrorMessage } from "../../../api/http"
import { useAuthStore } from "../../../stores/auth"
import { academicTermRowClass, defaultAcademicTermId } from "../../../utils/academicTerms"

export function useEvaluationPage() {
  const { t } = useI18n();

  const auth = useAuthStore();
  const roles = computed(() => auth.user?.roles ?? []);
  const isStudent = computed(() => roles.value.includes("Student"));
  const isTeacher = computed(
    () =>
      roles.value.includes("Teacher") &&
      !roles.value.some((r: string) =>
        ["SuperAdmin", "AcademicAdmin", "CollegeAdmin"].includes(r),
      ),
  );
  const isAdmin = computed(() =>
    roles.value.some((r: string) => ["SuperAdmin", "AcademicAdmin"].includes(r)),
  );
  const isStaff = computed(() =>
    roles.value.some((r: string) =>
      ["SuperAdmin", "AcademicAdmin", "CollegeAdmin", "Leader"].includes(r),
    ),
  );

  // ── Admin: Setups ──
  const setups = ref<any[]>([]);
  const terms = ref<any[]>([]);
  const setupLoading = ref(false);
  const setupDialog = ref(false);
  const editingSetup = ref<any>(null);
  const setupForm = reactive({
    academicTermId: undefined as string | undefined,
    name: "",
    startsAt: "",
    endsAt: "",
    dimensions: [] as { name: string; maxScore: number }[],
  });

  const dimSum = computed(() =>
    setupForm.dimensions.reduce((s, d) => s + d.maxScore, 0),
  );

  function addDim() {
    setupForm.dimensions.push({ name: "", maxScore: 10 });
  }
  function removeDim(i: number) {
    setupForm.dimensions.splice(i, 1);
  }

  function resetSetupForm() {
    setupForm.academicTermId = defaultAcademicTermId(terms.value);
    setupForm.name = "";
    setupForm.startsAt = "";
    setupForm.endsAt = "";
    setupForm.dimensions = [
      { name: t('businessDefaults.evaluation.attitude'), maxScore: 20 },
      { name: t('businessDefaults.evaluation.content'), maxScore: 30 },
      { name: t('businessDefaults.evaluation.methods'), maxScore: 30 },
      { name: t('businessDefaults.evaluation.outcomes'), maxScore: 20 },
    ];
  }

  function setupRowClass({ row }: { row: any }) {
    return academicTermRowClass({
      isCurrent: row.termIsCurrent,
      isArchived: row.termIsArchived,
    });
  }

  async function loadSetups() {
    setupLoading.value = true;
    try {
      setups.value = (await http.get("/evaluations/setups")).data;
    } catch (e) {
      ElMessage.error(apiErrorMessage(e));
    } finally {
      setupLoading.value = false;
    }
  }

  function openCreate() {
    editingSetup.value = null;
    resetSetupForm();
    setupDialog.value = true;
  }
  function openEdit(setup: any) {
    editingSetup.value = setup;
    setupForm.academicTermId = setup.academicTermId;
    setupForm.name = setup.name;
    setupForm.startsAt = setup.startsAt?.split("T")[0] ?? "";
    setupForm.endsAt = setup.endsAt?.split("T")[0] ?? "";
    setupForm.dimensions = (setup.dimensions ?? []).map((d: any) => ({
      name: d.name,
      maxScore: d.maxScore,
    }));
    setupDialog.value = true;
  }

  async function saveSetup() {
    if (!setupForm.name.trim()) {
      ElMessage.warning(t("evaluationBatch.enterAPlanName"));
      return;
    }
    if (!setupForm.academicTermId) {
      ElMessage.warning(t("businessLabels.selectTerm"));
      return;
    }
    if (dimSum.value !== 100) {
      ElMessage.warning(t("evaluationBatch.dimensionMaximumScoresMustTotal100"));
      return;
    }
    try {
      const payload = {
        academicTermId: setupForm.academicTermId,
        name: setupForm.name,
        startsAt: setupForm.startsAt || null,
        endsAt: setupForm.endsAt || null,
        dimensions: setupForm.dimensions,
      };
      if (editingSetup.value) {
        await http.put(`/evaluations/setups/${editingSetup.value.id}`, payload);
        ElMessage.success(t("evaluationBatch.planUpdated"));
      } else {
        await http.post("/evaluations/setups", payload);
        ElMessage.success(t("evaluationBatch.planCreated"));
      }
      setupDialog.value = false;
      await loadSetups();
    } catch (e) {
      ElMessage.error(apiErrorMessage(e));
    }
  }

  async function openSetup(id: string) {
    try {
      await http.post(`/evaluations/setups/${id}/open`);
      ElMessage.success(t("evaluationBatch.evaluationOpened"));
      await loadSetups();
    } catch (e) {
      ElMessage.error(apiErrorMessage(e));
    }
  }
  async function closeSetup(id: string) {
    try {
      await http.post(`/evaluations/setups/${id}/close`);
      ElMessage.success(t("evaluationBatch.evaluationClosed"));
      await loadSetups();
    } catch (e) {
      ElMessage.error(apiErrorMessage(e));
    }
  }
  async function deleteSetup(id: string) {
    try {
      await ElMessageBox.confirm(
        t("evaluationBatch.thisCannotBeUndoneDeleteThePlan"),
        t("evaluationBatch.deleteEvaluationPlan"),
        { type: "warning", confirmButtonText: t("businessLabels.delete") },
      );
      await http.delete(`/evaluations/setups/${id}`);
      ElMessage.success(t("baseData.deleted"));
      await loadSetups();
    } catch (e: any) {
      if (e !== "cancel" && e !== "close") ElMessage.error(apiErrorMessage(e));
    }
  }

  // ── Admin: Results ──
  const resultSetupId = ref<string>();
  const results = ref<any>(null);
  const resultLoading = ref(false);

  async function loadResults() {
    if (!resultSetupId.value) return;
    resultLoading.value = true;
    try {
      results.value = (
        await http.get(`/evaluations/setups/${resultSetupId.value}/results`)
      ).data;
    } catch (e) {
      ElMessage.error(apiErrorMessage(e));
    } finally {
      resultLoading.value = false;
    }
  }

  // ── Teacher: Results ──
  const teacherResults = ref<any[]>([]);
  const teacherLoading = ref(false);

  async function loadTeacherResults() {
    teacherLoading.value = true;
    try {
      teacherResults.value =
        (await http.get("/evaluations/my-results")).data.tasks ?? [];
    } catch (e) {
      ElMessage.error(apiErrorMessage(e));
    } finally {
      teacherLoading.value = false;
    }
  }

  // ── Init ──
  onMounted(async () => {
    if (isAdmin.value || isStaff.value) {
      const [tRes] = await Promise.all([http.get("/base-data/terms")]);
      terms.value = tRes.data;
      await loadSetups();
    }
    if (isTeacher.value) await loadTeacherResults();
  });

  return {
    t, roles, isStudent, isTeacher, isAdmin, isStaff, setups, terms, setupLoading, setupDialog,
    editingSetup, setupForm, dimSum, addDim, removeDim, setupRowClass, openCreate, openEdit,
    saveSetup, openSetup, closeSetup, deleteSetup, resultSetupId, results, resultLoading,
    loadResults, teacherResults, teacherLoading,
  }
}
