<script setup lang="ts">
import { Search } from "@element-plus/icons-vue"
import type { useOfferingRosterDrawer } from '../composables/useOfferingRosterDrawer'

const { state } = defineProps<{ state: ReturnType<typeof useOfferingRosterDrawer>['rosterEnrollmentDialogs'] }>()
const {
  t, proxyDialog, roster, eligibleStudents, eligibleTotal, eligiblePage, eligibleLoading,
  proxySubmitting, studentKeyword, selectedStudentIds, loadEligibleStudents,
  onEligibleSelectionChanged, proxyEnroll, forceDialog, forceSubmitting, loadForceEligibleStudents,
  forceEnrollSubmit,
} = state
</script>

<template>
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
