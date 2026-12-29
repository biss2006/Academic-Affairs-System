<script setup lang="ts">
import StudentHygieneCalculator from "../components/StudentHygieneCalculator.vue";
import HygieneCalculationPanel from "../components/HygieneCalculationPanel.vue";
import CustomExportDialog from "../../../components/CustomExportDialog.vue";
import { useRoute, useRouter } from "vue-router";
import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import {
  computed,
  onMounted,
  reactive,
  ref,
  watch,
} from "vue";
import HousingOverviewPanel from "../components/HousingOverviewPanel.vue";
import type { HousingOverview } from "../types/housing";
import {
  Download,
  HomeFilled,
  Plus,
  Upload,
} from "@element-plus/icons-vue";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { downloadApiFile, importExcel } from "../../../api/excel";
import { useAuthStore } from "../../../stores/auth";
import VacantBedPicker from "../../../components/VacantBedPicker.vue";
import HousingDialogs from "../components/HousingDialogs.vue";
import type { Building } from "../types/housing";
import { enumCode } from "../enumCode";
import { localDateValue } from "../localDateValue";
import HousingAllocationPanel from "../components/HousingAllocationPanel.vue";
import HygieneScoresPanel from "../components/HygieneScoresPanel.vue";

const props = defineProps<{ section?: string }>();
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
const exportDialog = ref<InstanceType<typeof CustomExportDialog>>();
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
</script>

<template>
  <div class="page" v-loading="loading">
    <header class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.campusLiving') }}</span>
        <h1>{{ pageTitle }}</h1>
        <p>{{ pageDescription }}</p>
      </div>
      <el-button
        v-if="isStudent && mine.room"
        type="primary"
        size="large"
        :icon="Plus"
        @click="applicationDialog = true"
        >{{ t("dormTemplate.submitAccommodationRequest") }}</el-button
      >
    </header>
    <template v-if="isStudent"
      ><section v-if="mine.room" class="room-banner">
        <HomeFilled />
        <div>
          <small>{{ t("dormTemplate.currentAccommodation") }}</small>
          <h2>{{ mine.room.buildingName }} · {{ mine.room.roomNumber }}</h2>
          <span>{{
            t("dormTemplate.bedBedCheckedInDate", {
              bed: mine.room.bedNumber,
              date: fmt(mine.room.checkInDate),
            })
          }}</span>
        </div>
      </section>
      <el-empty v-else :description="t('batchBusiness.noDormitoryAssigned')" />
      <section class="panel">
        <div class="title">
          <div>
            <h2>{{ t("dormTemplate.myAccommodationRequests") }}</h2>
            <p>
              {{
                t(
                  "dormTemplate.afterCounselorReviewDormitoryStaffMakeTheFinalDecisionAndChangeTheBedAssignment",
                )
              }}
            </p>
          </div>
        </div>
        <el-table :data="myApplications"
          ><el-table-column :label="t('businessLabels.type')" width="90"
            ><template #default="{ row }">{{
              appType(row.type) === 1
                ? t("dormTemplate.transfer")
                : t("dormTemplate.checkOut")
            }}</template></el-table-column
          ><el-table-column
            prop="reason"
            :label="t('businessLabels.reason')"
          /><el-table-column :label="t('businessLabels.status')" width="150"
            ><template #default="{ row }">{{
              appStatusLabel(row.status)
            }}</template></el-table-column
          ><el-table-column
            prop="finalComment"
            :label="t('businessLabels.reviewComment')"
          /><el-table-column width="160"
            ><template #default="{ row }"
              ><el-button
                link
                type="primary"
                @click="
                  $router.push({
                    path: '/approvals',
                    query: {
                      progressType: 'DormitoryApplication',
                      progressId: row.id,
                    },
                  })
                "
                >{{ t("approvalProgress.title") }}</el-button
              ><el-button
                v-if="appStatus(row.status) === 1"
                link
                type="danger"
                @click="cancelApp(row.id)"
                >{{ t("teachingPreferences.withdraw") }}</el-button
              ></template
            ></el-table-column
          ></el-table
        >
      </section>
      <StudentHygieneCalculator :terms="terms" :scores="mine.scores" :fmt="fmt" />
      <section class="cards">
        <article v-for="x in mine.scores" :key="x.id">
          <div class="score-head">
            <div>
              <small
                >{{ fmt(x.inspectionDate) }} · {{ x.buildingName }}
                {{ x.roomNumber }} ·
                {{
                  t("dormTemplateCounts.bedBed", { bed: x.bedNumber })
                }}</small
              >
              <h3>{{ x.batchName }}</h3>
            </div>
            <b>{{
              t("dormTemplateCounts.scorePoints", { score: x.totalScore })
            }}</b>
          </div>
          <div class="score-tags">
            <el-tag>{{ gradeLabel(x.grade) }}</el-tag
            ><el-tag v-if="x.isViolation" type="danger">{{
              t("batchBusiness.violation")
            }}</el-tag>
          </div>
          <p>{{ x.issues || t("dormTemplate.noIssuesInThisInspection") }}</p>
        </article>
      </section></template
    >
    <template v-else
      ><el-tabs v-if="!props.section" v-model="activeTab"
        ><el-tab-pane
          :label="t('batchBusiness.occupancyOverview')"
          name="overview" /><el-tab-pane
          :label="t('batchBusiness.buildingsAndBeds')"
          name="buildings" /><el-tab-pane
          v-if="canManage"
          :label="t('batchBusiness.allocationAndTransfers')"
          name="allocation" /><el-tab-pane
          :label="t('batchBusiness.accommodationRequests')"
          name="applications" /><el-tab-pane
          :label="t('batchBusiness.hygieneScores')"
          name="scores"
      /></el-tabs>
      <HousingOverviewPanel v-if="activeTab === 'overview'" :overview="overview" />
      <section v-else-if="activeTab === 'buildings'" class="panel">
        <div class="title">
          <div>
            <h2>{{ t("dormTemplate.buildingsRoomsAndBeds") }}</h2>
            <p>
              {{
                t(
                  "dormTemplate.occupiedBedsCanBeDeletedOnlyAfterTransferOrCheckoutExcelImportsMergeByCodeAndDoNotDeleteRecordsAbsentFromTheFile",
                )
              }}
            </p>
          </div>
          <div v-if="canManage" class="tools">
            <el-button :icon="Download" @click="downloadHousingTemplate">{{
              t("dormTemplate.importTemplate")
            }}</el-button
            ><el-button :icon="Upload" @click="housingFile?.click()">{{
              t("businessLabels.batchImport")
            }}</el-button
            ><input
              ref="housingFile"
              hidden
              type="file"
              accept=".xlsx"
              @change="importHousing"
            /><el-button :icon="Download" @click="openHousingExport">{{
              t("businessLabels.exportAll")
            }}</el-button
            ><el-button type="primary" @click="housing?.openBuilding()">{{
              t("dormTemplate.addBuilding")
            }}</el-button>
          </div>
        </div>
        <el-collapse
          ><el-collapse-item v-for="b in buildings" :key="b.id" :name="b.id"
            ><template #title
              ><div class="building">
                <b>{{ b.name }}</b
                ><small
                  >{{ b.code }} · {{ gender(b.genderPolicy) }} ·
                  {{
                    t("dormTemplateCounts.countFloors", { count: b.floorCount })
                  }}</small
                >
              </div></template
            >
            <div class="tools" v-if="canManage">
              <el-button size="small" @click="housing?.openRoom(b)">{{
                t("dormTemplate.addRoom")
              }}</el-button
              ><el-button size="small" @click="housing?.openBuilding(b)">{{
                t("dormTemplate.editBuilding")
              }}</el-button>
            </div>
            <el-table :data="b.rooms"
              ><el-table-column :label="t('shared.bed.room')" width="120"
                ><template #default="{ row }"
                  ><b>{{ row.roomNumber }}</b
                  ><small class="block">{{
                    t("dormTemplateCounts.floorFloorGender", {
                      floor: row.floor,
                      gender: gender(row.genderPolicy),
                    })
                  }}</small></template
                ></el-table-column
              ><el-table-column :label="t('batchBusiness.bedsAndOccupancy')"
                ><template #default="{ row }"
                  ><div class="beds">
                    <div
                      v-for="bed in row.beds"
                      :key="bed.id"
                      :class="['bed', { used: bed.occupant }]"
                    >
                      <b>{{
                        t("dormTemplateCounts.bedBed", { bed: bed.bedNumber })
                      }}</b
                      ><span>{{
                        bed.occupant
                          ? `${bed.occupant.name} · ${bed.occupant.studentNumber}`
                          : t("dormTemplate.vacant")
                      }}</span
                      ><small v-if="bed.occupant">{{
                        bed.occupant.majorName
                      }}</small
                      ><small v-if="bed.occupant"
                        >{{ t("batchBusiness.checkIn") }}
                        {{ fmt(bed.occupant.checkInDate) }}</small
                      >
                      <div v-if="canManage && bed.occupant" class="bed-actions">
                        <el-button
                          link
                          @click="openCheckInDate(bed.occupant)"
                          >{{ t("dormTemplate.changeDate") }}</el-button
                        ><el-button link @click="openTransfer(bed.occupant)">{{
                          t("dormTemplate.transfer")
                        }}</el-button>
                      </div>
                    </div>
                  </div></template
                ></el-table-column
              ><el-table-column :label="t('batchBusiness.checkIn')" width="80"
                ><template #default="{ row }"
                  >{{ row.occupiedCount }}/{{ row.capacity }}</template
                ></el-table-column
              ><el-table-column v-if="canManage" width="120"
                ><template #default="{ row }"
                  ><el-button link @click="housing?.openBeds(b, row.id)">{{
                    t("dormTemplate.bed")
                  }}</el-button
                  ><el-button link @click="housing?.openRoom(b, row.id)">{{
                    t("businessLabels.edit")
                  }}</el-button></template
                ></el-table-column
              ></el-table
            ></el-collapse-item
          ></el-collapse
        >
      </section>
      <HousingAllocationPanel
        v-else-if="activeTab === 'allocation'"
        :buildings="buildings" :safe="safe" :gender="gender" :refresh-housing="refreshHousing"
      />
      <section v-else-if="activeTab === 'applications'" class="panel">
        <el-alert v-if="targetApplicationId" :closable="false" type="info" show-icon>
          {{ t('dormTemplate.selectedApplication') }}
          <el-button link type="primary" @click="router.replace({ query: {} }).then(() => loadApps(1))">{{ t('approvalCenter.selection.showAll') }}</el-button>
        </el-alert>
        <div class="title">
          <div>
            <h2>{{ t("dormTemplate.transferAndCheckoutReview") }}</h2>
            <p>
              {{
                t(
                  "dormTemplate.theCounselorVerifiesDormitoryStaffChangeOrReleaseTheBedAtFinalReview",
                )
              }}
            </p>
          </div>
        </div>
        <el-table :data="applications"
          ><el-table-column :label="t('batchBusiness.student')"
            ><template #default="{ row }"
              ><b>{{ row.studentName }}</b
              ><small class="block"
                >{{ row.studentNumber }} · {{ row.className }}</small
              ></template
            ></el-table-column
          ><el-table-column :label="t('businessLabels.type')"
            ><template #default="{ row }">{{
              appType(row.type) === 1
                ? t("dormTemplate.transfer")
                : t("dormTemplate.checkOut")
            }}</template></el-table-column
          ><el-table-column
            prop="current"
            :label="t('batchBusiness.currentBed')"
          /><el-table-column
            prop="reason"
            :label="t('businessLabels.reason')"
          /><el-table-column :label="t('businessLabels.status')"
            ><template #default="{ row }">{{
              appStatusLabel(row.status)
            }}</template></el-table-column
          ><el-table-column :label="t('businessLabels.actions')" width="200"
            ><template #default="{ row }"
              ><template v-if="appStatus(row.status) === 1 && canCounselor"
                ><el-button
                  link
                  type="success"
                  @click="counselorReview(row, true)"
                  >{{ t("businessLabels.approve") }}</el-button
                ><el-button
                  link
                  type="danger"
                  @click="counselorReview(row, false)"
                  >{{ t("businessLabels.reject") }}</el-button
                ></template
              ><el-button
                v-if="appStatus(row.status) === 2 && canManage"
                link
                @click="openFinal(row)"
                >{{ t("dormTemplate.dormitoryFinalReview") }}</el-button
              ></template
            ></el-table-column
          ></el-table
        ><el-pagination
          class="student-pagination"
          background
          :current-page="applicationPage"
          :page-size="applicationPageSize"
          :total="applicationTotal"
          layout="total, prev, pager, next"
          @current-change="loadApps"
        />
      </section>
      <template v-else>
        <HygieneCalculationPanel v-if="canManage" :terms="terms" :fmt="fmt" />
        <HygieneScoresPanel :buildings="buildings" :safe="safe" :can-manage="canManage" :fmt="fmt" :grade-label="gradeLabel" />
      </template>
    </template>
    <HousingDialogs ref="housing" v-model:saving="saving" :safe="safe" :refresh-housing="refreshHousing" />
    <el-dialog
      v-model="transferDialog"
      :title="t('batchBusiness.transferAccommodation')"
      width="560"
      ><el-form label-position="top"
        ><el-form-item :label="t('batchBusiness.student')">{{
          transferStudent?.name
        }}</el-form-item
        ><el-form-item :label="t('batchBusiness.targetBed')"
          ><VacantBedPicker
            v-model="transferForm.targetBedId"
            :buildings="buildings" /></el-form-item
        ><el-form-item :label="t('businessLabels.reason')"
          ><el-input
            v-model="transferForm.reason"
            type="textarea" /></el-form-item></el-form
      ><template #footer
        ><el-button @click="transferDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button
        ><el-button type="primary" @click="transfer">{{
          t("dormTemplate.confirmTransfer")
        }}</el-button></template
      ></el-dialog
    >
    <el-dialog
      v-model="checkInDateDialog"
      :title="t('dormTemplate.editCheckInDate')"
      width="440"
      ><el-form label-position="top"
        ><el-form-item :label="t('batchBusiness.student')"
          >{{ editingOccupant?.name }} ·
          {{ editingOccupant?.studentNumber }}</el-form-item
        ><el-form-item :label="t('batchBusiness.checkInDate')"
          ><el-date-picker
            v-model="checkInDateForm.checkInDate"
            type="date"
            value-format="YYYY-MM-DD"
            format="YYYY-MM-DD"
            :placeholder="t('dormTemplate.selectAPastOrFutureDate')"
        /></el-form-item>
        <p class="date-tip">
          {{
            t(
              "dormTemplate.theCorrespondingCheckInOrTransferHistoryDateIsUpdatedAsWell",
            )
          }}
        </p></el-form
      ><template #footer
        ><el-button @click="checkInDateDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button
        ><el-button type="primary" :loading="saving" @click="saveCheckInDate">{{
          t("dormTemplate.saveDate")
        }}</el-button></template
      ></el-dialog
    >
    <el-dialog
      v-model="applicationDialog"
      :title="t('batchBusiness.accommodationRequests')"
      width="500"
      ><el-form label-position="top"
        ><el-form-item :label="t('businessLabels.type')"
          ><el-radio-group v-model="applicationForm.type"
            ><el-radio-button :value="1">{{
              t("dormTemplate.transfer")
            }}</el-radio-button
            ><el-radio-button :value="2">{{
              t("dormTemplate.checkOut")
            }}</el-radio-button></el-radio-group
          ></el-form-item
        ><el-form-item :label="t('businessLabels.reason')"
          ><el-input
            v-model="applicationForm.reason"
            type="textarea"
            :rows="4" /></el-form-item></el-form
      ><template #footer
        ><el-button @click="applicationDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button
        ><el-button type="primary" @click="createApplication">{{
          t("businessLabels.submit")
        }}</el-button></template
      ></el-dialog
    >
    <el-dialog
      v-model="finalDialog"
      :title="t('dormTemplate.dormitoryFinalReview')"
      width="560"
      ><el-form label-position="top"
        ><el-form-item :label="t('businessLabels.result')"
          ><el-radio-group v-model="finalForm.approved"
            ><el-radio-button :value="true">{{
              t("classroomReservation.approve")
            }}</el-radio-button
            ><el-radio-button :value="false">{{
              t("businessLabels.reject")
            }}</el-radio-button></el-radio-group
          ></el-form-item
        ><el-form-item
          v-if="finalForm.approved && appType(finalApplication?.type) === 1"
          :label="t('dormTemplate.destinationBed')"
          ><VacantBedPicker
            v-model="finalForm.targetBedId"
            :buildings="buildings" /></el-form-item
        ><el-form-item :label="t('dormTemplate.comment')"
          ><el-input
            v-model="finalForm.comment"
            type="textarea" /></el-form-item></el-form
      ><template #footer
        ><el-button @click="finalDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button
        ><el-button type="primary" @click="finalReview">{{
          t("businessLabels.submit")
        }}</el-button></template
      ></el-dialog
    >
  </div>
  <CustomExportDialog ref="exportDialog" @export="exportSelected" />
</template>
<style scoped src="../formGrid.css"></style>
<style scoped src="../panel.css"></style>
<style scoped src="../section.css"></style>
<style scoped>
.page {
  display: flex;
  flex-direction: column;
  gap: 18px;
  color: #263630;
}
.building {
  display: flex;
  flex-direction: column;
  text-align: left;
}
.building small,
.block {
  color: #7d8984;
}
.beds {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(175px, 1fr));
  gap: 7px;
}
.bed {
  display: flex;
  flex-direction: column;
  padding: 9px;
  border-radius: var(--radius-control);
  background: #f1f4f3;
}
.bed.used {
  background: #e7f4ed;
  border: 1px solid #c8e0d4;
}
.bed span,
.bed small {
  font-size: 12px;
}
.bed-actions,
.score-tags {
  display: flex;
  gap: 4px;
  margin-top: 2px;
}
.date-tip {
  margin: 0;
  color:var(--muted);
  font-size: 13px;
}
.room-banner {
  display: flex;
  gap: 15px;
  align-items: center;
  padding: 22px;
  background: white;
  border-radius: var(--radius-2xl);
}
.room-banner svg {
  width: 40px;
  color: #26705a;
}
.room-banner h2 {
  margin: 3px 0;
}
.cards {
  display: grid;
  grid-template-columns: repeat(2, 1fr);
  gap: 14px;
}
.cards article {
  padding: 20px;
  background: white;
  border-radius: var(--radius-2xl);
}
.score-head {
  display: flex;
  justify-content: space-between;
}
.score-head h3 {
  margin: 4px 0;
}
@media (max-width: 850px) {
  .cards {
    grid-template-columns: 1fr;
  }
}
</style>
