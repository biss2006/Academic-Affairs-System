<script setup lang="ts">
import { computed, ref } from "vue";
import { Plus, Search, UserFilled } from "@element-plus/icons-vue";
import { useI18n } from "vue-i18n";
import type { OfferingRoster, RosterStudent } from "../types/roster";
import http, { apiErrorMessage } from "../../../api/http";

const props = defineProps<{
  formatDateTime: (value: string) => string;
  refreshRound: () => Promise<void>;
}>();
const { t } = useI18n();
const rosterDrawer = ref(false);
const proxyDialog = ref(false);
const roster = ref<OfferingRoster | null>(null);
const rosterLoading = ref(false);
const rosterKeyword = ref("");
const rosterGrade = ref<number | undefined>();
const rosterMajorId = ref<string | undefined>();
const rosterClassId = ref<string | undefined>();
const rosterStudentPage = ref(1);
const rosterWaitlistPage = ref(1);
const rosterPageSize = 20;
const eligibleStudents = ref<RosterStudent[]>([]);
const eligibleTotal = ref(0);
const eligiblePage = ref(1);
const eligibleLoading = ref(false);
const proxySubmitting = ref(false);
const studentKeyword = ref("");
const selectedStudentIds = ref<string[]>([]);
const rosterClasses = computed(() =>
  (roster.value?.filterOptions?.classes ?? []).filter(
    (item) => !rosterMajorId.value || item.majorId === rosterMajorId.value,
  ),
);
async function showRoster(offeringId: string) {
  rosterKeyword.value = "";
  rosterGrade.value = undefined;
  rosterMajorId.value = undefined;
  rosterClassId.value = undefined;
  rosterStudentPage.value = 1;
  rosterWaitlistPage.value = 1;
  roster.value = null;
  rosterDrawer.value = true;
  await loadRoster(offeringId);
}

let rosterVersion = 0;
async function loadRoster(offeringId: string) {
  const version = ++rosterVersion;
  rosterLoading.value = true;
  try {
    const result = (
      await http.get(`/course-selections/offerings/${offeringId}/roster`, {
        params: {
          keyword: rosterKeyword.value.trim() || undefined,
          grade: rosterGrade.value,
          majorId: rosterMajorId.value,
          administrativeClassId: rosterClassId.value,
          studentPage: rosterStudentPage.value,
          studentPageSize: rosterPageSize,
          waitlistPage: rosterWaitlistPage.value,
          waitlistPageSize: rosterPageSize,
        },
      })
    ).data;
    if (version === rosterVersion) roster.value = result;
  } catch (error) {
    if (version !== rosterVersion) return;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    if (version === rosterVersion) rosterLoading.value = false;
  }
}

function filterRoster() {
  rosterStudentPage.value = 1;
  rosterWaitlistPage.value = 1;
  if (roster.value) void loadRoster(roster.value.id);
}

async function openProxyEnrollment() {
  studentKeyword.value = "";
  selectedStudentIds.value = [];
  eligiblePage.value = 1;
  proxyDialog.value = true;
  await loadEligibleStudents();
}

async function loadEligibleStudents(page = eligiblePage.value) {
  if (!roster.value) return;
  eligibleLoading.value = true;
  eligiblePage.value = page;
  try {
    const { data } = await http.get(
      `/course-selections/offerings/${roster.value.id}/eligible-students`,
      {
        params: {
          keyword: studentKeyword.value.trim() || undefined,
          page,
          pageSize: 20,
        },
      },
    );
    eligibleStudents.value = data.items;
    eligibleTotal.value = data.total;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    eligibleLoading.value = false;
  }
}

function onEligibleSelectionChanged(rows: RosterStudent[]) {
  selectedStudentIds.value = rows.map((item) => item.id);
}

async function proxyEnroll() {
  if (!roster.value || selectedStudentIds.value.length === 0) {
    ElMessage.warning(t("courseSelectionScript.selectAtLeastOneStudent"));
    return;
  }
  proxySubmitting.value = true;
  try {
    const { data } = await http.post(
      `/course-selections/offerings/${roster.value.id}/admin-enrollments`,
      { studentIds: selectedStudentIds.value },
    );
    ElMessage.success(
      t("courseSelectionScript.enrolled", { count: data.enrolledCount }),
    );
    proxyDialog.value = false;
    await loadRoster(roster.value.id);
    await props.refreshRound();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    proxySubmitting.value = false;
  }
}

const forceDialog = ref(false);
const forceSubmitting = ref(false);

function openForceEnrollment() {
  studentKeyword.value = "";
  selectedStudentIds.value = [];
  eligiblePage.value = 1;
  forceDialog.value = true;
  loadForceEligibleStudents();
}

async function loadForceEligibleStudents(page = eligiblePage.value) {
  if (!roster.value) return;
  eligibleLoading.value = true;
  eligiblePage.value = page;
  try {
    const { data } = await http.get(
      `/course-selections/offerings/${roster.value.id}/eligible-students`,
      {
        params: {
          keyword: studentKeyword.value.trim() || undefined,
          page,
          pageSize: 20,
          forceMode: true,
        },
      },
    );
    eligibleStudents.value = data.items;
    eligibleTotal.value = data.total;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    eligibleLoading.value = false;
  }
}

async function forceEnrollSubmit() {
  if (!roster.value || selectedStudentIds.value.length === 0) {
    ElMessage.warning(t("courseSelectionScript.selectAtLeastOneStudent"));
    return;
  }
  forceSubmitting.value = true;
  try {
    const { data } = await http.post(
      `/course-selections/offerings/${roster.value.id}/force-enroll`,
      { studentIds: selectedStudentIds.value },
    );
    ElMessage.success(
      t("courseSelectionScript.forced", { count: data.enrolledCount }),
    );
    forceDialog.value = false;
    await loadRoster(roster.value.id);
    await props.refreshRound();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    forceSubmitting.value = false;
  }
}

async function removeFromRoster(studentId: string) {
  const student = roster.value?.students.find(item => item.id === studentId);
  if (!roster.value || !student) return;
  try {
    await ElMessageBox.confirm(
      t("courseSelectionScript.removeStudent", {
        number: student.studentNumber,
        name: student.name,
        course: roster.value.courseName,
      }),
      t("courseSelectionScript.adjustClassRoster"),
      {
        type: "warning",
        confirmButtonText: t("courseSelectionScript.confirmRemoval"),
        cancelButtonText: t("courseSelectionScript.cancel"),
      },
    );
    await http.delete(
      `/course-selections/offerings/${roster.value.id}/admin-enrollments/${student.id}`,
    );
    ElMessage.success(t("courseSelectionScript.removedFromTheClassRoster"));
    await loadRoster(roster.value.id);
    await props.refreshRound();
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function removeFromWaitlist(studentId: string) {
  const student = roster.value?.waitlist.find(item => item.id === studentId);
  if (!roster.value || !student) return;
  try {
    await ElMessageBox.confirm(
      t("courseSelectionScript.removeWaitlist", {
        number: student.studentNumber,
        name: student.name,
        course: roster.value.courseName,
      }),
      t("courseSelectionScript.adjustWaitlist"),
      {
        type: "warning",
        confirmButtonText: t("courseSelectionScript.confirmRemoval"),
        cancelButtonText: t("courseSelectionScript.cancel"),
      },
    );
    await http.delete(
      `/course-selections/offerings/${roster.value.id}/waitlist/${student.id}`,
    );
    ElMessage.success(t("courseSelectionScript.removedFromTheWaitlist"));
    await loadRoster(roster.value.id);
    await props.refreshRound();
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

defineExpose({ showRoster });
</script>

<template>
  <el-drawer
    v-model="rosterDrawer"
    :title="t('batchBusiness.teachingClassRosterManagement')"
    size="720px"
  >
    <template v-if="roster">
      <div class="roster-summary">
        <el-icon><UserFilled /></el-icon>
        <div>
          <span>{{ roster.courseCode }} · {{ roster.taskNumber }}</span>
          <b>{{ roster.taskName }}</b>
          <small>
            {{ t("appUpdates.channels.Production") }}
            {{ roster.enrolledCount }} / {{ roster.capacity }}
            {{ t("graduationAudits.people") }}
            <template v-if="roster.waitlistedCount">{{
              t("selectionTemplate.countWaitlisted2", {
                count: roster.waitlistedCount,
              })
            }}</template>
          </small>
        </div>
        <div class="roster-actions">
          <el-button
            v-if="roster.canProxyEnroll"
            type="primary"
            :icon="Plus"
            @click="openProxyEnrollment"
            >{{ t("selectionTemplate.enrollStudents") }}</el-button
          >
          <el-button
            type="danger"
            plain
            :icon="Plus"
            @click="openForceEnrollment"
            >{{ t("selectionTemplate.forceEnrollment") }}</el-button
          >
        </div>
      </div>
      <el-alert
        v-if="roster.canProxyEnroll"
        class="roster-notice"
        type="info"
        :closable="false"
        :title="
          t(
            'selectionTemplate.universityAcademicStaffMayEnrollStudentsInPublicRequiredCoursesYearEligibilityCapacityCourseAndCreditLimitsDuplicatesAndConflictsAreStillChecked',
          )
        "
      />
      <el-alert

        class="roster-notice force-notice"
        type="warning"
        :closable="false"
        :title="
          t(
            'selectionTemplate.forcedEnrollmentDirectlyAddsStudentsIgnoringCapacityScheduleConflictsCreditLimitsAndDuplicateCourseRestrictions',
          )
        "
      />
      <div class="roster-filter">
        <el-input
          v-model="rosterKeyword"
          clearable
          :placeholder="
            t('batchBusiness.filterByStudentNumberNameOrAdministrativeClass')
          "
          @keyup.enter="filterRoster"
          @clear="filterRoster"
        />
        <el-select
          v-model="rosterGrade"
          clearable
          :placeholder="t('businessLabels.allGrades')"
          @change="filterRoster"
        >
          <el-option
            v-for="grade in roster.filterOptions?.grades"
            :key="grade"
            :label="t('selectionTemplate.enrolledYear', { year: grade })"
            :value="grade"
          />
        </el-select>
        <el-select
          v-model="rosterMajorId"
          clearable
          :placeholder="t('businessLabels.allMajors')"
          @change="
            () => {
              rosterClassId = undefined;
              filterRoster();
            }
          "
        >
          <el-option
            v-for="major in roster.filterOptions?.majors"
            :key="major.majorId"
            :label="major.majorName"
            :value="major.majorId"
          />
        </el-select>
        <el-select
          v-model="rosterClassId"
          clearable
          :placeholder="t('businessLabels.allClasses')"
          @change="filterRoster"
        >
          <el-option
            v-for="item in rosterClasses"
            :key="item.classId"
            :label="item.className"
            :value="item.classId"
          />
        </el-select>
        <el-button :icon="Search" @click="filterRoster">{{
          t("businessLabels.search")
        }}</el-button>
      </div>
      <el-table v-loading="rosterLoading" :data="roster.students">
        <el-table-column
          prop="studentNumber"
          :label="t('businessLabels.studentNumber')"
          width="130"
        />
        <el-table-column
          prop="name"
          :label="t('businessLabels.name')"
          width="90"
        />
        <el-table-column :label="t('businessLabels.grade')" width="80">
          <template #default="{ row }">{{
            t("selectionTemplate.enrolledYear", { year: row.grade })
          }}</template>
        </el-table-column>
        <el-table-column
          prop="className"
          :label="t('businessLabels.administrativeClass')"
          min-width="150"
        />
        <el-table-column
          :label="t('batchBusiness.selectionTime')"
          min-width="130"
        >
          <template #default="{ row }">{{
            formatDateTime(row.enrolledAt)
          }}</template>
        </el-table-column>
        <el-table-column
          v-if="roster.canProxyEnroll"
          :label="t('businessLabels.actions')"
          width="80"
          fixed="right"
        >
          <template #default="{ row }">
            <el-button link type="danger" @click="removeFromRoster(row.id)">{{
              t("selectionTemplate.remove")
            }}</el-button>
          </template>
        </el-table-column>
        <template #empty
          ><el-empty :description="t('batchBusiness.noEnrolledStudents')"
        /></template>
      </el-table>
      <el-pagination
        v-if="roster.studentTotal > rosterPageSize"
        small
        background
        layout="total, prev, pager, next"
        :current-page="rosterStudentPage"
        :page-size="rosterPageSize"
        :total="roster.studentTotal"
        @current-change="
          (page: number) => {
            rosterStudentPage = page;
            if (roster) loadRoster(roster.id);
          }
        "
      />
      <section class="waitlist-panel">
        <div class="waitlist-panel-head">
          <div>
            <span>{{ t('displayLabels.waitlist') }}</span>
            <b>{{ t("selectionTemplate.waitlist2") }}</b>
          </div>
          <small>{{
            t(
              "selectionTemplate.whenASeatIsReleasedWaitlistedStudentsAreRecheckedAndPromotedInOrder",
            )
          }}</small>
        </div>
        <el-table :data="roster.waitlist">
          <el-table-column
            prop="position"
            :label="t('batchBusiness.queuePosition')"
            width="70"
          />
          <el-table-column
            prop="studentNumber"
            :label="t('businessLabels.studentNumber')"
            width="130"
          />
          <el-table-column
            prop="name"
            :label="t('businessLabels.name')"
            width="90"
          />
          <el-table-column :label="t('businessLabels.grade')" width="80">
            <template #default="{ row }">{{
              t("selectionTemplate.enrolledYear", { year: row.grade })
            }}</template>
          </el-table-column>
          <el-table-column
            prop="className"
            :label="t('businessLabels.administrativeClass')"
            min-width="150"
          />
          <el-table-column
            :label="t('batchBusiness.waitlistTime')"
            min-width="130"
          >
            <template #default="{ row }">{{
              formatDateTime(row.waitlistedAt)
            }}</template>
          </el-table-column>
          <el-table-column
            v-if="roster.canManageWaitlist"
            :label="t('businessLabels.actions')"
            width="80"
            fixed="right"
          >
            <template #default="{ row }">
              <el-button
                link
                type="danger"
                @click="removeFromWaitlist(row.id)"
                >{{ t("selectionTemplate.remove") }}</el-button
              >
            </template>
          </el-table-column>
          <template #empty
            ><el-empty :description="t('batchBusiness.noWaitlistedStudents')"
          /></template>
        </el-table>
        <el-pagination
          v-if="roster.waitlistTotal > rosterPageSize"
          small
          background
          layout="total, prev, pager, next"
          :current-page="rosterWaitlistPage"
          :page-size="rosterPageSize"
          :total="roster.waitlistTotal"
          @current-change="
            (page: number) => {
              rosterWaitlistPage = page;
              if (roster) loadRoster(roster.id);
            }
          "
        />
      </section>
    </template>
  </el-drawer>

  <el-dialog
    v-model="proxyDialog"
    :title="t('batchBusiness.enrollStudentsInPublicRequiredCourses')"
    width="760px"
  >
    <template v-if="roster">
      <div class="proxy-course-note">
        <b>{{ roster.courseName }}</b>
        <span
          >{{ roster.taskNumber
          }}{{
            t("selectionTemplate.countCurrently", {
              count: `${roster.enrolledCount} / ${roster.capacity}`,
            })
          }}</span
        >
      </div>
      <div class="proxy-search">
        <el-input
          v-model="studentKeyword"
          clearable
          :placeholder="
            t('batchBusiness.enterStudentNumberNameOrAdministrativeClass')
          "
          @keyup.enter="loadEligibleStudents(1)"
          @clear="loadEligibleStudents(1)"
        />
        <el-button type="primary" @click="loadEligibleStudents(1)">{{
          t("selectionTemplate.searchStudents")
        }}</el-button>
      </div>
      <el-table
        v-loading="eligibleLoading"
        :data="eligibleStudents"
        row-key="id"
        height="360"
        @selection-change="onEligibleSelectionChanged"
      >
        <el-table-column type="selection" width="48" />
        <el-table-column
          prop="studentNumber"
          :label="t('businessLabels.studentNumber')"
          width="130"
        />
        <el-table-column
          prop="name"
          :label="t('businessLabels.name')"
          width="90"
        />
        <el-table-column :label="t('businessLabels.grade')" width="80">
          <template #default="{ row }">{{
            t("selectionTemplate.enrolledYear", { year: row.grade })
          }}</template>
        </el-table-column>
        <el-table-column
          prop="className"
          :label="t('businessLabels.administrativeClass')"
          min-width="150"
        />
        <el-table-column
          prop="majorName"
          :label="t('businessLabels.major')"
          min-width="150"
        />
        <template #empty
          ><el-empty
            :description="t('batchBusiness.noEligibleEnrolledStudents')"
        /></template>
      </el-table>
      <el-pagination
        v-if="eligibleTotal > 20"
        class="proxy-pagination"
        layout="prev, pager, next, total"
        :current-page="eligiblePage"
        :page-size="20"
        :total="eligibleTotal"
        @current-change="loadEligibleStudents"
      />
    </template>
    <template #footer>
      <div class="proxy-dialog-footer">
        <span class="proxy-selected-count"
          >{{ t("notificationBatch.selected") }}
          {{ selectedStudentIds.length }}
          {{ t("graduationAudits.people") }}</span
        >
        <el-button @click="proxyDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button
          type="primary"
          :loading="proxySubmitting"
          :disabled="selectedStudentIds.length === 0"
          @click="proxyEnroll"
          >{{ t("selectionTemplate.confirmEnrollment") }}</el-button
        >
      </div>
    </template>
  </el-dialog>

  <el-dialog
    v-model="forceDialog"
    :title="t('batchBusiness.forceEnrollmentIgnoreAllRestrictions')"
    width="760px"
  >
    <template v-if="roster">
      <div class="proxy-course-note">
        <b>{{ roster.courseName }}</b>
        <span
          >{{ roster.taskNumber
          }}{{
            t("selectionTemplate.countCurrently", {
              count: `${roster.enrolledCount} / ${roster.capacity}`,
            })
          }}</span
        >
      </div>
      <el-alert
        class="roster-notice"
        type="error"
        :closable="false"
        :title="
          t(
            'selectionTemplate.forcedEnrollmentIgnoresAllRestrictionsIncludingCapacityConflictsCreditLimitsAndDuplicateCoursesProceedCarefully',
          )
        "
      />
      <div class="proxy-search" style="margin-top: 12px">
        <el-input
          v-model="studentKeyword"
          clearable
          :prefix-icon="Search"
          :placeholder="t('batchBusiness.studentNumberNameOrClass')"
          @keyup.enter="loadForceEligibleStudents(1)"
          @clear="loadForceEligibleStudents(1)"
        />
        <el-button type="primary" @click="loadForceEligibleStudents(1)">{{
          t("selectionTemplate.searchStudents")
        }}</el-button>
      </div>
      <el-table
        v-loading="eligibleLoading"
        :data="eligibleStudents"
        row-key="id"
        height="360"
        @selection-change="onEligibleSelectionChanged"
      >
        <el-table-column type="selection" width="48" />
        <el-table-column
          prop="studentNumber"
          :label="t('businessLabels.studentNumber')"
          width="130"
        />
        <el-table-column
          prop="name"
          :label="t('businessLabels.name')"
          width="90"
        />
        <el-table-column :label="t('businessLabels.grade')" width="80">
          <template #default="{ row }">{{
            t("selectionTemplate.enrolledYear", { year: row.grade })
          }}</template>
        </el-table-column>
        <el-table-column
          prop="className"
          :label="t('businessLabels.administrativeClass')"
          min-width="150"
        />
        <el-table-column
          prop="collegeName"
          :label="t('businessLabels.college')"
          min-width="120"
        />
        <template #empty
          ><el-empty
            :description="
              t(
                'batchBusiness.noEnrolledStudentsAvailableForForcedEnrollment',
              )
            "
        /></template>
      </el-table>
      <el-pagination
        v-if="eligibleTotal > 20"
        class="proxy-pagination"
        layout="prev, pager, next, total"
        :current-page="eligiblePage"
        :page-size="20"
        :total="eligibleTotal"
        @current-change="loadForceEligibleStudents"
      />
    </template>
    <template #footer>
      <div class="proxy-dialog-footer">
        <span class="proxy-selected-count"
          >{{ t("notificationBatch.selected") }}
          {{ selectedStudentIds.length }}
          {{ t("graduationAudits.people") }}</span
        >
        <el-button @click="forceDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button
          type="danger"
          :loading="forceSubmitting"
          :disabled="selectedStudentIds.length === 0"
          @click="forceEnrollSubmit"
          >{{ t("selectionTemplate.confirmForcedEnrollment") }}</el-button
        >
      </div>
    </template>
  </el-dialog>
</template>

<style scoped>
.roster-actions {
  display: flex;
  gap: 8px;
}
.force-notice {
  margin-top: 8px;
}
.waitlist-panel {
  margin-top: 22px;
  padding-top: 18px;
  border-top: 1px solid var(--line);
}
.roster-filter {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin: 14px 0;
}
.roster-filter .el-input {
  max-width: 260px;
}
.roster-filter .el-select {
  width: 140px;
}
.roster-summary ~ :deep(.el-pagination),
.waitlist-panel :deep(.el-pagination) {
  justify-content: flex-end;
  margin-top: 10px;
}
.waitlist-panel-head {
  display: flex;
  align-items: end;
  justify-content: space-between;
  gap: 16px;
  margin-bottom: 12px;
}
.waitlist-panel-head div {
  display: grid;
  gap: 3px;
}
.waitlist-panel-head span {
  color: #b7791f;
  font:
    700 9px/1 Consolas,
    monospace;
  letter-spacing: 0.16em;
}
.waitlist-panel-head b {
  font-size: 17px;
}
.waitlist-panel-head small {
  color: var(--muted);
  text-align: right;
}

@media (max-width: 640px) {
  .roster-filter {
    align-items: stretch;
    flex-direction: column;
  }
  .roster-filter .el-input,
  .roster-filter .el-select {
    width: 100%;
    max-width: none;
  }
  .waitlist-panel-head {
    align-items: start;
    flex-direction: column;
  }
  .waitlist-panel-head small {
    text-align: left;
  }
}
</style>
