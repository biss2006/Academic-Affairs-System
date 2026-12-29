<script setup lang="ts">
import { computed, onMounted, reactive, ref } from "vue";
import { useI18n } from "vue-i18n";
import { localDateValue } from "../localDateValue";
import type { Building } from "../types/housing";
import { enumCode } from "../enumCode";
import { wait } from "../wait";
import http from "../../../api/http";
import VacantBedPicker from "../../../components/VacantBedPicker.vue";
import { onUnmounted, watch } from "vue";
import { Search } from "@element-plus/icons-vue";
import { ElMessage, type TableInstance } from "element-plus";

const { t, locale } = useI18n();
const { safe, refreshHousing } = defineProps<{
  buildings: Building[];
  gender: (value: string | number) => string;
  safe: (action: () => Promise<void>) => Promise<void>;
  refreshHousing: () => Promise<void>;
}>();
type Student = { id: string; studentNumber: string; name: string };
type Assignment = {
  id?: string; studentId?: string; studentNumber: string; name?: string; studentName?: string;
  bedId: string; bedLabel?: string; buildingName?: string; roomNumber?: string; bedNumber?: string;
};
const saving = ref(false);
const allocationCheckInDate = ref(localDateValue());
const allocationTable = ref<TableInstance>(),
  students = ref<Student[]>([]),
  selectedStudents = ref<Student[]>([]),
  studentKeyword = ref(""),
  studentGradeFilter = ref<number[]>([]),
  studentMajorFilter = ref<string[]>([]),
  studentClassFilter = ref<string[]>([]),
  buildingFilter = ref<string[]>([]),
  assignments = ref<Assignment[]>([]),
  allocationMode = ref(2),
  allocationJobId = ref<string>(),
  allocationJobStatus = ref(""),
  studentTotal = ref(0),
  studentPage = ref(1),
  studentPageSize = ref(50);
const studentFilterOptions = reactive<{
  grades: number[];
  majors: { id: string; name: string }[];
  classes: { id: string; grade: number; majorName: string; name: string }[];
}>({ grades: [], majors: [], classes: [] });
const assignmentPage = ref(1),
  assignmentPageSize = ref(100),
  bedEditDialog = ref(false),
  editingAssignment = ref<Assignment>(),
  editingBedId = ref(""),
  editingBedLabel = ref("");
const pagedAssignments = computed(() =>
  assignments.value.slice(
    (assignmentPage.value - 1) * assignmentPageSize.value,
    assignmentPage.value * assignmentPageSize.value,
  ),
);
const editingExcludeIds = computed(() =>
  assignments.value
    .filter((x) => x !== editingAssignment.value)
    .map((x) => x.bedId)
    .filter(Boolean),
);

let studentRequest = 0;
let disposed = false;
onUnmounted(() => { disposed = true; });
onMounted(() => safe(async () => {
  await Promise.all([loadStudentFilterOptions(), loadStudents()]);
}));

async function loadStudentFilterOptions() {
  const { data } = await http.get(
    "/dormitory-services/unassigned-students/filter-options",
  );
  studentFilterOptions.grades = data.grades ?? [];
  studentFilterOptions.majors = data.majors ?? [];
  studentFilterOptions.classes = data.classes ?? [];
}
async function loadStudents() {
  const request = ++studentRequest;
  const params = new URLSearchParams();
  if (studentKeyword.value) params.set("keyword", studentKeyword.value);
  studentGradeFilter.value.forEach((x) => params.append("grades", String(x)));
  studentMajorFilter.value.forEach((x) => params.append("majorIds", x));
  studentClassFilter.value.forEach((x) => params.append("classIds", x));
  params.set("page", String(studentPage.value));
  params.set("pageSize", String(studentPageSize.value));
  const { data } = await http.get("/dormitory-services/unassigned-students", {
    params,
  });
  if (request !== studentRequest) return;
  students.value = data.items ?? [];
  studentTotal.value = data.total ?? 0;
}
function clearStudentSelection() {
  allocationTable.value?.clearSelection();
  selectedStudents.value = [];
}
async function searchStudents() {
  clearStudentSelection();
  studentPage.value = 1;
  await loadStudents();
}
async function changeStudentPage(page: number) {
  studentPage.value = page;
  await loadStudents();
}
async function changeStudentPageSize(size: number) {
  studentPageSize.value = size;
  studentPage.value = 1;
  await loadStudents();
}
function manual() {
  allocationMode.value = 1;
  allocationJobId.value = undefined;
  allocationJobStatus.value = "";
  assignments.value = selectedStudents.value.map((x) => ({ ...x, bedId: "" }));
}
function assignmentBedLabel(row: Assignment) {
  return (
    row.bedLabel ||
    (row.buildingName && row.roomNumber && row.bedNumber
      ? `${row.buildingName} ${row.roomNumber}-${row.bedNumber}`
      : "")
  );
}
function openBedEdit(row: Assignment) {
  editingAssignment.value = row;
  editingBedId.value = "";
  editingBedLabel.value = "";
  bedEditDialog.value = true;
}
function confirmBedEdit() {
  if (!editingAssignment.value || !editingBedId.value)
    return ElMessage.warning(t("dormScript.selectANewBed"));
  editingAssignment.value.bedId = editingBedId.value;
  editingAssignment.value.bedLabel = editingBedLabel.value;
  bedEditDialog.value = false;
}
function onBedEditPicked(bed: { label: string } | null) {
  if (bed) editingBedLabel.value = bed.label;
}
watch(assignments, () => {
  assignmentPage.value = 1;
});
function changeAssignmentPage(page: number) {
  assignmentPage.value = page;
}
function changeAssignmentPageSize(size: number) {
  assignmentPageSize.value = size;
  assignmentPage.value = 1;
}
async function automatic() {
  if (!selectedStudents.value.length)
    return ElMessage.warning(t("dormScript.selectStudentsFirst"));
  saving.value = true;
  assignments.value = [];
  allocationJobId.value = undefined;
  allocationJobStatus.value = "dormScript.jobQueued";
  await safe(async () => {
    const { data } = await http.post(
      "/dormitory-services/allocations/preview",
      {
        studentIds: selectedStudents.value.map((x) => x.id),
        buildingIds: buildingFilter.value,
      },
    );
    allocationMode.value = 2;
    allocationJobId.value = data.jobId;
    for (let attempt = 0; attempt < 300; attempt++) {
      if (disposed) return;
      const job = (
        await http.get(`/dormitory-services/allocations/jobs/${data.jobId}`)
      ).data;
      if (disposed) return;
      const status = enumCode(job.status, {
        Queued: 1,
        Running: 2,
        PreviewReady: 3,
        Committed: 4,
        Failed: 5,
      });
      allocationJobStatus.value =
        status === 1
          ? "dormScript.jobQueued"
          : status === 2
            ? "dormScript.calculatingInBackground"
            : status === 3
              ? "dormScript.previewGenerated"
              : status === 5
                ? "dormScript.calculationFailed"
                : "";
      if (status === 3) {
        assignments.value = job.assignments ?? [];
        if (job.unassigned?.length)
          ElMessage.warning(
            t("dormScript.unassigned", { count: job.unassigned.length }),
          );
        return;
      }
      if (status === 5)
        throw new Error(
          job.errorMessage || t("dormScript.automaticHousingAllocationFailed"),
        );
      await wait(1000);
    }
    throw new Error(
      t("dormScript.calculationTimedOutReopenThisPageLaterToCheck"),
    );
  });
  saving.value = false;
}
async function commit() {
  if (saving.value) return;
  if (!assignments.value.length || assignments.value.some((x) => !x.bedId))
    return ElMessage.warning(t("dormScript.selectABedForEachStudent"));
  if (!allocationCheckInDate.value)
    return ElMessage.warning(t("dormScript.selectACheckInDate"));
  saving.value = true;
  await safe(async () => {
    await http.post("/dormitory-services/allocations/commit", {
      name: t('businessDefaults.housing.allocationName', { date: new Date().toLocaleDateString(locale.value) }),
      mode: allocationMode.value,
      checkInDate: allocationCheckInDate.value,
      reason:
        allocationMode.value === 2 ? t('businessDefaults.housing.automaticAllocation') : t('businessDefaults.housing.manualAllocation'),
      assignments: assignments.value.map((x) => ({
        studentId: x.id ?? x.studentId,
        bedId: x.bedId,
      })),
      jobId: allocationMode.value === 2 ? allocationJobId.value : undefined,
    });
    ElMessage.success(t("dormScript.housingAllocationApplied"));
    assignments.value = [];
    allocationJobId.value = undefined;
    allocationJobStatus.value = "";
    allocationCheckInDate.value = localDateValue();
    clearStudentSelection();
    await Promise.all([loadStudents(), refreshHousing()]);
  });
  saving.value = false;
}
</script>

<template>
  <section class="panel">
    <div class="title">
      <div>
        <h2>{{ t("dormTemplate.allocateStudentsInBulk") }}</h2>
        <p>
          {{
            t(
              "dormTemplate.filterByMultipleYearsMajorsAndClassesGenderIsRequiredSameMajorAndSameClassAssignmentsArePreferredAutomaticAllocationRunsInTheBackgroundAndSelectionsPersistAcrossPages",
            )
          }}
        </p>
      </div>
      <span>{{
        allocationJobStatus
          ? t(allocationJobStatus)
          : t("dormTemplate.countStudentsAwaitingAllocation", {
              count: studentTotal,
            })
      }}</span>
    </div>
    <div class="filters allocation-filters">
      <el-input
        v-model="studentKeyword"
        :placeholder="t('businessLabels.studentSearch')"
        @keyup.enter="searchStudents"
        ><template #prefix><Search /></template></el-input
      ><el-select
        v-model="studentGradeFilter"
        multiple
        collapse-tags
        collapse-tags-tooltip
        clearable
        :placeholder="t('auth.activation.selectGrade')"
        ><el-option
          v-for="x in studentFilterOptions.grades"
          :key="x"
          :label="t('dormTemplate.enrolledYear', { year: x })"
          :value="x" /></el-select
      ><el-select
        v-model="studentMajorFilter"
        multiple
        filterable
        collapse-tags
        collapse-tags-tooltip
        clearable
        :placeholder="t('auth.activation.selectMajor')"
        ><el-option
          v-for="x in studentFilterOptions.majors"
          :key="x.id"
          :label="x.name"
          :value="x.id" /></el-select
      ><el-select
        v-model="studentClassFilter"
        multiple
        filterable
        collapse-tags
        collapse-tags-tooltip
        clearable
        :placeholder="t('batchBusiness.selectClass')"
        ><el-option
          v-for="x in studentFilterOptions.classes"
          :key="x.id"
          :label="
            t('dormTemplate.enrolledYearMajorName', {
              year: x.grade,
              major: x.majorName,
              name: x.name,
            })
          "
          :value="x.id" /></el-select
      ><el-select
        v-model="buildingFilter"
        multiple
        collapse-tags
        collapse-tags-tooltip
        clearable
        :placeholder="t('batchBusiness.restrictBuilding')"
        ><el-option
          v-for="b in buildings"
          :key="b.id"
          :label="b.name"
          :value="b.id" /></el-select
      ><el-button @click="searchStudents">{{
        t("businessLabels.search")
      }}</el-button
      ><el-button :disabled="saving" @click="manual">{{
        t("dormTemplate.manualAllocation")
      }}</el-button
      ><el-button type="primary" :loading="saving" @click="automatic">{{
        t("dormTemplate.automaticAllocationPreviewCount", {
          count: selectedStudents.length,
        })
      }}</el-button>
    </div>
    <el-table
      ref="allocationTable"
      :data="students"
      row-key="id"
      max-height="420"
      @selection-change="selectedStudents = $event"
      ><el-table-column
        type="selection"
        reserve-selection /><el-table-column
        prop="studentNumber"
        :label="t('businessLabels.studentNumber')" /><el-table-column
        prop="name"
        :label="t('businessLabels.name')" /><el-table-column
        prop="grade"
        :label="t('businessLabels.grade')"
        width="85"
        ><template #default="{ row }">{{
          t("dormTemplate.enrolledYear", { year: row.grade })
        }}</template></el-table-column
      ><el-table-column :label="t('businessLabels.gender')"
        ><template #default="{ row }">{{
          gender(row.gender)
        }}</template></el-table-column
      ><el-table-column
        prop="majorName"
        :label="t('businessLabels.major')" /><el-table-column
        prop="className"
        :label="t('businessLabels.class')" /></el-table
    ><el-pagination
      class="student-pagination"
      background
      :current-page="studentPage"
      :page-size="studentPageSize"
      :page-sizes="[50, 100, 200]"
      :total="studentTotal"
      layout="total, sizes, prev, pager, next, jumper"
      @current-change="changeStudentPage"
      @size-change="changeStudentPageSize"
    />
  </section>
  <section v-if="assignments.length" class="panel">
    <div class="title">
      <div>
        <h2>{{ t("dormTemplate.allocationPreview") }}</h2>
        <p>
          {{
            t(
              "dormTemplate.changeBedsIndividuallyBeforeConfirmingTheCheckInDateCanBeInThePastOrFuture",
            )
          }}
        </p>
      </div>
      <div class="tools">
        <el-date-picker
          v-model="allocationCheckInDate"
          type="date"
          value-format="YYYY-MM-DD"
          format="YYYY-MM-DD"
          :placeholder="t('batchBusiness.checkInDate')"
        /><el-button type="success" :loading="saving" @click="commit">{{
          t("dormTemplateCounts.confirmCheckInForCountStudents", {
            count: assignments.length,
          })
        }}</el-button>
      </div>
    </div>
    <el-table :data="pagedAssignments"
      ><el-table-column
        prop="studentNumber"
        :label="t('businessLabels.studentNumber')"
      /><el-table-column
        :prop="allocationMode === 2 ? 'studentName' : 'name'"
        :label="t('businessLabels.name')"
      /><el-table-column
        prop="majorName"
        :label="t('businessLabels.major')"
      /><el-table-column :label="t('batchBusiness.targetBed')"
        ><template #default="{ $index }"
          ><span>{{
            assignmentBedLabel(pagedAssignments[$index]) || t("dormTemplate.notSelected")
          }}</span
          ><el-button
            link
            type="primary"
            style="margin-left: 8px"
            @click="openBedEdit(pagedAssignments[$index])"
            >{{ t("dormTemplate.edit") }}</el-button
          ></template
        ></el-table-column
      ></el-table
    ><el-pagination
      class="student-pagination"
      background
      :current-page="assignmentPage"
      :page-size="assignmentPageSize"
      :page-sizes="[100, 200, 500]"
      :total="assignments.length"
      layout="total, sizes, prev, pager, next, jumper"
      @current-change="changeAssignmentPage"
      @size-change="changeAssignmentPageSize"
    /></section>
  <el-dialog
    v-model="bedEditDialog"
    :title="t('dormTemplate.changeBed')"
    width="600"
    ><el-form label-position="top"
      ><el-form-item :label="t('batchBusiness.student')"
        ><span
          >{{ editingAssignment?.studentNumber }} ·
          {{
            editingAssignment?.studentName || editingAssignment?.name
          }}</span
        ></el-form-item
      ><el-form-item :label="t('batchBusiness.currentBed')"
        ><span>{{
          editingAssignment && assignmentBedLabel(editingAssignment) ||
          t("dormTemplate.notSelected")
        }}</span></el-form-item
      ><el-form-item :label="t('dormTemplate.newBed')"
        ><VacantBedPicker
          v-model="editingBedId"
          :buildings="buildings"
          :exclude-ids="editingExcludeIds"
          @change="onBedEditPicked" /></el-form-item></el-form
    ><template #footer
      ><el-button @click="bedEditDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="confirmBedEdit">{{
        t("businessLabels.save")
      }}</el-button></template
    ></el-dialog
  >
</template>
<style scoped src="../formGrid.css"></style>
<style scoped src="../panel.css"></style>
<style scoped src="../section.css"></style>
