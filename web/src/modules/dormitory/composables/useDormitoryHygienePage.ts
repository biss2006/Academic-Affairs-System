import CustomExportDialog from "../../../components/CustomExportDialog.vue"
import { useRoute, useRouter } from "vue-router"
import { getDisplayLocale } from "../../../i18n"
import { useI18n } from "vue-i18n"
import { computed, onMounted, reactive, ref, watch, useTemplateRef } from "vue"
import type { HousingOverview } from "../types/housing"
import { ElMessage, ElMessageBox } from "element-plus"
import http, { apiErrorMessage } from "../../../api/http"
import { downloadApiFile, importExcel } from "../../../api/excel"
import { useAuthStore } from "../../../stores/auth"
import HousingDialogs from "../components/HousingDialogs.vue"
import type { Building } from "../types/housing"
import { enumCode } from "../enumCode"
import { localDateValue } from "../localDateValue"

export type DormitoryHygieneViewProps = { section?: string }

export function useDormitoryHygienePage(props: Readonly<DormitoryHygieneViewProps>) {
  const { t } = useI18n();
  const route = useRoute();
  const router = useRouter();
  const targetApplicationId = computed(() => typeof route.query.id === 'string' ? route.query.id : undefined);
  const housing = ref<InstanceType<typeof HousingDialogs>>();
  const auth = useAuthStore(),
    roles = computed(() => auth.user?.roles ?? []);
  const isStudent = computed(
    () =>
      roles.value.includes("Student") &&
      !roles.value.some((x) =>
        [
          "SuperAdmin",
          "AcademicAdmin",
          "DormitoryAdmin",
          "CollegeAdmin",
          "Counselor",
        ].includes(x),
      ),
  );
  const canManage = computed(() =>
    roles.value.some((x) =>
      ["SuperAdmin", "AcademicAdmin", "DormitoryAdmin"].includes(x),
    ),
  );
  const canCounselor = computed(() =>
    roles.value.some((x) =>
      ["SuperAdmin", "AcademicAdmin", "CollegeAdmin", "Counselor"].includes(x),
    ),
  );
  const loading = ref(false),
    saving = ref(false),
    activeTab = ref(props.section ?? "overview");
  const overview = ref<HousingOverview>(),
    buildings = ref<Building[]>([]),
    applications = ref<any[]>([]),
    myApplications = ref<any[]>([]);
  const applicationPage = ref(1),
    applicationPageSize = ref(20),
    applicationTotal = ref(0);
  const mine = reactive<{ room?: any; scores: any[] }>({ scores: [] });
  const transferDialog = ref(false),
    checkInDateDialog = ref(false),
    applicationDialog = ref(false),
    finalDialog = ref(false);
  const transferStudent = ref<any>(),
    editingOccupant = ref<any>(),
    finalApplication = ref<any>();
  const transferForm = reactive({
    targetBedId: "",
    transferDate: localDateValue(),
    reason: "",
  });
  const checkInDateForm = reactive({ checkInDate: localDateValue() });
  const applicationForm = reactive({ type: 1, reason: "" }),
    finalForm = reactive({ approved: true, targetBedId: "", comment: "" });
  const terms = ref<any[]>([]);
  const housingFile = ref<HTMLInputElement>();
  const pageTitle = computed(() =>
    isStudent.value
      ? t("dormScript.myHousingServices")
      : ((
          {
            overview: t("dormScript.housingOverview"),
            buildings: t("dormScript.buildingsAndBeds"),
            allocation: t("dormScript.roomAllocationAndTransfers"),
            applications: t("dormScript.housingApplications"),
            scores: t("dormScript.dormitoryHygieneScores"),
          } as Record<string, string>
        )[activeTab.value] ?? t("dormScript.housingServices")),
  );
  const pageDescription = computed(() =>
    isStudent.value
      ? t(
          "dormScript.viewHousingDetailsAndHygieneResultsOrApplyToTransferOrCheckOut",
        )
      : ((
          {
            overview: t(
              "dormScript.viewOccupancyVacanciesAndResourceUsageAcrossBuildings",
            ),
            buildings: t(
              "dormScript.manageBuildingsRoomsBedsAndOccupancyWithExcelImportAndExport",
            ),
            allocation: t(
              "dormScript.allocateStudentsManuallyOrAutomaticallyWithPriorityForTheSameMajorAndManageTransfers",
            ),
            applications: t(
              "dormScript.reviewStudentTransferAndCheckoutRequestsAsCounselorOrHousingManager",
            ),
            scores: t(
              "dormScript.enterImportExportAndPublishDormitoryHygieneInspectionScores",
            ),
          } as Record<string, string>
        )[activeTab.value] ?? t("dormScript.housingServices")),
  );
  const gender = (v: any) =>
      (
        ({
          0: t("dormScript.any"),
          1: t("dormScript.male"),
          2: t("dormScript.female"),
        }) as Record<number, string>
      )[enumCode(v, { Any: 0, Unknown: 0, Male: 1, Female: 2 })] ??
      t("dormScript.any");
  const appStatus = (v: any) =>
      enumCode(v, {
        Submitted: 1,
        CounselorApproved: 2,
        Approved: 3,
        Rejected: 4,
        Cancelled: 5,
      }),
    appType = (v: any) => enumCode(v, { Transfer: 1, Checkout: 2 });
  const appStatusLabel = (v: any) =>
    (
      ({
        1: t("dormScript.awaitingCounselorReview"),
        2: t("dormScript.awaitingHousingManagerReview"),
        3: t("dormScript.completed"),
        4: t("dormScript.rejected"),
        5: t("dormScript.withdrawn"),
      }) as Record<number, string>
    )[appStatus(v)] ?? t("dormScript.unknown");
  const grade = (v: any) =>
      enumCode(v, { Excellent: 1, Good: 2, Qualified: 3, Unqualified: 4 }),
    gradeLabel = (v: any) =>
      (
        ({
          1: t("dormScript.excellent"),
          2: t("dormScript.good"),
          3: t("dormScript.pass"),
          4: t("dormScript.fail"),
        }) as Record<number, string>
      )[grade(v)] ?? "—";
  const fmt = (v?: string) =>
    v
      ? new Intl.DateTimeFormat(getDisplayLocale()).format(
          new Date(v.length === 10 ? `${v}T00:00:00` : v),
        )
      : "—";
  async function safe(fn: () => Promise<void>) {
    try {
      await fn();
    } catch (e) {
      ElMessage.error(apiErrorMessage(e));
    }
  }
  async function load() {
    loading.value = true;
    await safe(async () => {
      if (isStudent.value) {
        const [h, a] = await Promise.all([
          http.get("/dormitory-hygiene/mine"),
          http.get("/dormitory-services/applications/mine"),
          loadTerms(),
        ]);
        mine.room = h.data.room;
        mine.scores = h.data.scores ?? [];
        myApplications.value = a.data ?? [];
      } else {
        const tasks = [
          loadOverview(),
          loadBuildings(),
          loadApps(),
          loadTerms(),
        ];
        await Promise.all(tasks);
      }
    });
    loading.value = false;
  }
  async function loadTerms() {
    terms.value = (await http.get("/base-data/terms")).data ?? [];
  }
  async function loadOverview() {
    overview.value = (await http.get<HousingOverview>("/dormitory-services/overview")).data;
  }
  async function loadBuildings() {
    buildings.value =
      (await http.get("/dormitory-services/buildings")).data ?? [];
  }
  async function loadApps(page = applicationPage.value) {
    applicationPage.value = page;
    const { data } = await http.get("/dormitory-services/applications", {
      params: { page, pageSize: applicationPageSize.value, id: targetApplicationId.value },
    });
    applications.value = data.items ?? [];
    applicationTotal.value = data.total ?? 0;
  }
  async function refreshHousing() {
    await Promise.all([loadBuildings(), loadOverview()]);
  }
  async function downloadHousingTemplate() {
    await safe(async () =>
      downloadApiFile(
        "/dormitory-services/excel/template.xlsx",
        t("dormScript.housingDataImportTemplateXlsx"),
      ),
    );
  }
  const exportDialog = useTemplateRef<InstanceType<typeof CustomExportDialog>>("exportDialog");
  async function openHousingExport() {
    await safe(async () => {
      const { data } = await http.get<string[]>("/dormitory-services/excel/export-columns");
      exportDialog.value?.open(data, t("dormScript.housingDataXlsx"));
    });
  }
  async function exportSelected(columns: number[], filename: string, format: string) {
    await safe(async () => {
      await downloadApiFile("/dormitory-services/excel/export.xlsx", filename, { params: { columns: columns.join(","), format } }, filename);
    });
  }

  async function importHousing(event: Event) {
    const input = event.target as HTMLInputElement,
      file = input.files?.[0];
    input.value = "";
    if (!file) return;
    saving.value = true;
    await safe(async () => {
      const { data } = await importExcel(
        "/dormitory-services/excel/import.xlsx",
        file,
      );
      ElMessage.success(
        t("dormScript.importHousing", {
          buildings: data.createdBuildings,
          rooms: data.createdRooms,
          beds: data.createdBeds,
          assigned: data.assigned,
        }),
      );
      await refreshHousing();
    });
    saving.value = false;
  }
  function openTransfer(o: any) {
    transferStudent.value = o;
    Object.assign(transferForm, {
      targetBedId: "",
      transferDate: localDateValue(),
      reason: "",
    });
    transferDialog.value = true;
  }
  async function transfer() {
    if (!transferForm.targetBedId)
      return ElMessage.warning(t("dormScript.selectABed"));
    await safe(async () => {
      await http.post(
        `/dormitory-services/occupancies/${transferStudent.value.studentId}/transfer`,
        transferForm,
      );
      transferDialog.value = false;
      ElMessage.success(t("dormScript.roomTransferCompleted"));
      await refreshHousing();
    });
  }
  function openCheckInDate(o: any) {
    editingOccupant.value = o;
    checkInDateForm.checkInDate = o.checkInDate ?? localDateValue();
    checkInDateDialog.value = true;
  }
  async function saveCheckInDate() {
    if (!editingOccupant.value || !checkInDateForm.checkInDate)
      return ElMessage.warning(t("dormScript.selectACheckInDate"));
    saving.value = true;
    await safe(async () => {
      await http.put(
        `/dormitory-services/occupancies/${editingOccupant.value.studentId}/check-in-date`,
        checkInDateForm,
      );
      checkInDateDialog.value = false;
      ElMessage.success(t("dormScript.checkInDateUpdated"));
      await refreshHousing();
    });
    saving.value = false;
  }
  async function createApplication() {
    if (!applicationForm.reason.trim())
      return ElMessage.warning(t("dormScript.enterAReason"));
    await safe(async () => {
      await http.post("/dormitory-services/applications", {
        ...applicationForm,
        preferredBuildingId: null,
        preferredRoomId: null,
      });
      applicationDialog.value = false;
      applicationForm.reason = "";
      myApplications.value = (
        await http.get("/dormitory-services/applications/mine")
      ).data;
      ElMessage.success(t("dormScript.applicationSubmitted"));
    });
  }
  async function cancelApp(id: string) {
    await safe(async () => {
      await http.post(`/dormitory-services/applications/${id}/cancel`);
      myApplications.value = (
        await http.get("/dormitory-services/applications/mine")
      ).data;
    });
  }
  async function counselorReview(x: any, approved: boolean) {
    try {
      const { value } = await ElMessageBox.prompt(
        t("dormScript.reviewComments"),
        t("dormScript.counselorReview"),
        { inputType: "textarea" },
      );
      await http.post(
        `/dormitory-services/applications/${x.id}/counselor-review`,
        { approved, comment: value },
      );
      await loadApps();
    } catch (e) {
      if (e !== "cancel" && e !== "close") ElMessage.error(apiErrorMessage(e));
    }
  }
  function openFinal(x: any) {
    finalApplication.value = x;
    Object.assign(finalForm, { approved: true, targetBedId: "", comment: "" });
    finalDialog.value = true;
  }
  async function finalReview() {
    if (
      finalForm.approved &&
      appType(finalApplication.value.type) === 1 &&
      !finalForm.targetBedId
    )
      return ElMessage.warning(t("dormScript.selectTheDestinationBed"));
    await safe(async () => {
      await http.post(
        `/dormitory-services/applications/${finalApplication.value.id}/final-review`,
        { ...finalForm, targetBedId: finalForm.targetBedId || null },
      );
      finalDialog.value = false;
      await Promise.all([loadApps(), refreshHousing()]);
      ElMessage.success(t("dormScript.finalReviewCompleted"));
    });
  }
  watch(
    () => props.section,
    (x) => {
      if (x) activeTab.value = x;
    },
  );
  onMounted(load);

  return {
    t, router, targetApplicationId, housing, isStudent, canManage, canCounselor, loading, saving,
    activeTab, overview, buildings, applications, myApplications, applicationPage,
    applicationPageSize, applicationTotal, mine, transferDialog, checkInDateDialog,
    applicationDialog, finalDialog, transferStudent, editingOccupant, finalApplication, transferForm,
    checkInDateForm, applicationForm, finalForm, terms, housingFile, pageTitle, pageDescription,
    gender, appStatus, appType, appStatusLabel, gradeLabel, fmt, safe, loadApps, refreshHousing,
    downloadHousingTemplate, openHousingExport, exportSelected, importHousing,
    openTransfer, transfer, openCheckInDate, saveCheckInDate, createApplication, cancelApp,
    counselorReview, openFinal, finalReview,
  }
}
