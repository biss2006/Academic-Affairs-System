<script setup lang="ts">
import { Plus, Search, UserFilled } from "@element-plus/icons-vue"
import { useOfferingRosterDrawer, type OfferingRosterDrawerProps } from '../composables/useOfferingRosterDrawer'
import RosterEnrollmentDialogs from './RosterEnrollmentDialogs.vue'

const props = defineProps<OfferingRosterDrawerProps>()
const {
  t, rosterDrawer, roster, rosterLoading, rosterKeyword, rosterGrade, rosterMajorId, rosterClassId,
  rosterStudentPage, rosterWaitlistPage, rosterPageSize, rosterClasses, showRoster, loadRoster,
  filterRoster, openProxyEnrollment, openForceEnrollment, removeFromRoster, removeFromWaitlist,
  rosterEnrollmentDialogs,
} = useOfferingRosterDrawer(props)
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

  <RosterEnrollmentDialogs :state="rosterEnrollmentDialogs" />
</template>
<style scoped src="./OfferingRosterDrawer.css"></style>
