<script setup lang="ts">
import SelectionDemand from "../components/SelectionDemand.vue"
import OfferingRosterDrawer from "../components/OfferingRosterDrawer.vue"
import StudentSelection from "../components/StudentSelection.vue"
import { Clock, Plus, Refresh } from "@element-plus/icons-vue"
import { useCourseSelectionPage } from '../composables/useCourseSelectionPage'
import SelectionRoundDialog from '../components/SelectionRoundDialog.vue'

const {
  planned, noMatchingRound, otherRoundClasses,
  t, isManager, canManageRounds, isStudent, rounds, selectedRound, offerings, enrollments, loading,
  detailLoading, offeringDialog, rosterDrawer, editingOfferingId, previewOfferingId, offeringForm,
  statusLabels, scopeLabels, selectedCredits, creditPercent, selectedCount, selectableTasks,
  formatDateTime, roundGradeLabel, roundLimitLabel, loadRounds, selectRound, openRound,
  deleteRound, openSelection, closeSelection, openOffering, onTaskChanged, saveOffering,
  deleteOffering, refreshRound, selectionRoundDialog,
} = useCourseSelectionPage()
</script>

<template>
  <div class="page-stack selection-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.courseRegistration') }}</span>
        <h2>
          {{
            isStudent
              ? t("selectionTemplate.courseSelection")
              : t("dashboard.admin.actions.selections.label")
          }}
        </h2>
        <p v-if="isStudent">
          {{
            t(
              "selectionTemplate.selectCoursesDuringTheOpenWindowCapacityCreditsAndScheduleConflictsAreCheckedInRealTime",
            )
          }}
        </p>
        <p v-else>
          {{
            t(
              "selectionTemplate.setSelectionWindowsOfferTeachingClassesAndMonitorCapacityUsingLiveRosters",
            )
          }}
        </p>
      </div>
      <el-button
        v-if="canManageRounds"
        type="primary"
        :icon="Plus"
        @click="openRound()"
      >
        {{ t("selectionTemplate.newSelectionRound") }}
      </el-button>
      <el-button v-else :icon="Refresh" @click="loadRounds()">{{
        t("selectionTemplate.refreshAvailability")
      }}</el-button>
    </section>

    <el-alert v-if="isStudent && planned && !loading" :closable="false"
      :type="noMatchingRound ? 'warning' : 'info'">
      {{ t(noMatchingRound ? 'planTrial.noRound' : 'planTrial.guide') }}
      <el-button link type="primary" @click="$router.push('/academic-planning')">{{ t('planTrial.back') }}</el-button>
    </el-alert>
    <section
      v-if="rounds.length"
      class="selection-round-strip"
      v-loading="loading"
    >
      <button
        v-for="round in rounds"
        :key="round.id"
        type="button"
        :class="{
          active: selectedRound?.id === round.id,
          'historical-record': !round.termIsCurrent && !round.termIsArchived,
          'archived-record': round.termIsArchived,
        }"
        @click="selectRound(round)"
      >
        <span>{{ round.termName }}</span>
        <b>{{ round.name }}</b>
        <small
          >{{ formatDateTime(round.startsAt) }} —
          {{ formatDateTime(round.endsAt) }}</small
        >
        <small>{{ roundLimitLabel(round) }}</small>
        <small>{{
          scopeLabels[round.scope] ?? t("selectionTemplate.regularSelection")
        }}</small>
        <i :class="round.status.toLowerCase()">{{
          statusLabels[round.status]
        }}</i>
      </button>
    </section>

    <template v-if="selectedRound">
      <section class="selection-window">
        <div class="window-seal">
          <el-icon><Clock /></el-icon>
          <span>{{
            selectedRound.isAvailableNow
              ? t("selectionTemplate.openNow")
              : statusLabels[selectedRound.status]
          }}</span>
        </div>
        <div class="window-copy">
          <span>{{ t('displayLabels.selectionWindow') }} {{ selectedRound.termName }}</span>
          <h3>{{ selectedRound.name }}</h3>
          <p>
            {{ t("calendar.kinds.course") }}
            {{ formatDateTime(selectedRound.startsAt) }}—{{
              formatDateTime(selectedRound.endsAt)
            }}
            <em>{{
              t("selectionTemplate.withdrawalDeadlineTime", {
                time: formatDateTime(selectedRound.withdrawalEndsAt),
              })
            }}</em>
            <em>{{ roundLimitLabel(selectedRound) }}</em>
            <em>{{
              scopeLabels[selectedRound.scope] ??
              t("selectionTemplate.regularSelection")
            }}</em>
          </p>
        </div>
        <div v-if="isStudent" class="credit-meter">
          <div>
            <span>{{ t("selectionTemplate.selectedCredits") }}</span>
            <b>{{ selectedCredits }}</b>
            <small>/ {{ selectedRound.maxCredits }}</small>
          </div>
          <div class="credit-track">
            <i :style="{ width: `${creditPercent}%` }" />
          </div>
          <p>
            {{
              t("selectionTemplate.selectedMaxCoursesCreditsCreditsRemaining", {
                selected: selectedCount,
                max: selectedRound.maxCourseCount
                  ? ` / ${selectedRound.maxCourseCount}`
                  : "",
                credits: Math.max(
                  0,
                  selectedRound.maxCredits - selectedCredits,
                ),
              })
            }}
          </p>
        </div>
        <div v-else class="round-actions">
          <el-button
            v-if="canManageRounds && selectedRound.status === 'Draft'"
            @click="openRound(selectedRound)"
            >{{ t("selectionTemplate.editRound") }}</el-button
          >
          <el-button
            v-if="canManageRounds && selectedRound.status === 'Draft'"
            type="success"
            @click="openSelection(selectedRound)"
            >{{ t("selectionTemplate.openSelection") }}</el-button
          >
          <el-button
            v-if="canManageRounds && selectedRound.status === 'Open'"
            type="warning"
            @click="closeSelection(selectedRound)"
            >{{ t("selectionTemplate.closeSelection") }}</el-button
          >
          <el-button
            v-if="canManageRounds && selectedRound.status === 'Draft'"
            type="danger"
            plain
            @click="deleteRound(selectedRound)"
            >{{ t("workflowBatch.deleteDraft") }}</el-button
          >
        </div>
      </section>

      <section v-if="isManager" class="data-card" v-loading="detailLoading">
        <div class="selection-ledger-head">
          <div>
            <span>{{ t('displayLabels.offeringLedger') }}</span>
            <h3>{{ t("selectionTemplate.teachingClassesInThisRound") }}</h3>
            <p>
              {{
                t(
                  "selectionTemplate.countTeachingClassesConfigurationLocksAfterOpeningRostersUpdateAsStudentsAddOrDropCourses",
                  { count: offerings.length },
                )
              }}
            </p>
          </div>
          <SelectionDemand
            v-if="selectedRound.status !== 'Draft'"
            :key="selectedRound.id"
            :round-id="selectedRound.id"
            :round-name="selectedRound.name"
          />
          <el-button
            v-if="selectedRound.status === 'Draft'"
            type="primary"
            :icon="Plus"
            @click="openOffering()"
            >{{ t("selectionTemplate.addTeachingClass") }}</el-button
          >
        </div>
        <el-table :data="offerings" class="data-table">
          <el-table-column
            :label="t('batchBusiness.teachingClassCourse')"
            min-width="260"
          >
            <template #default="{ row }">
              <div class="course-name">
                <b>{{ row.taskName }}</b>
                <span
                  >{{ row.taskNumber }} · {{ row.courseCode }}
                  {{ row.courseName }}</span
                >
              </div>
            </template>
          </el-table-column>
          <el-table-column
            :label="t('selectionTemplate.instructorAdministrativeClass')"
            min-width="200"
          >
            <template #default="{ row }">
              <div class="course-name">
                <b>{{
                  row.teacherNames.join(t("academicPlanning.separator")) ||
                  t("selectionTemplate.notAssigned")
                }}</b>
                <span>
                  {{
                    row.isOpenToAll
                      ? t("courseStats.universityStudents")
                      : row.classNames.join(t("academicPlanning.separator"))
                  }}
                  · {{ roundGradeLabel(selectedRound) }}
                </span>
              </div>
            </template>
          </el-table-column>
          <el-table-column
            :label="t('businessLabels.credits')"
            width="75"
            prop="credits"
          />
          <el-table-column
            :label="t('batchBusiness.rosterCapacity')"
            width="145"
          >
            <template #default="{ row }">
              <b class="capacity-number"
                >{{ row.enrolledCount }} / {{ row.capacity }}</b
              >
              <small v-if="row.waitlistedCount" class="waitlist-count">
                {{
                  t("selectionTemplate.countWaitlisted", {
                    count: row.waitlistedCount,
                  })
                }}
              </small>
            </template>
          </el-table-column>
          <el-table-column
            :label="t('businessLabels.actions')"
            width="190"
            fixed="right"
          >
            <template #default="{ row }">
              <el-button link type="primary" @click="rosterDrawer?.showRoster(row.id)">{{
                t("selectionTemplate.manageRoster")
              }}</el-button>
              <el-button
                v-if="selectedRound.status === 'Draft'"
                link
                type="primary"
                @click="openOffering(row)"
                >{{ t("businessLabels.edit") }}</el-button
              >
              <el-button
                v-if="selectedRound.status === 'Draft'"
                link
                type="danger"
                @click="deleteOffering(row)"
                >{{ t("businessLabels.remove") }}</el-button
              >
            </template>
          </el-table-column>
          <template #empty
            ><el-empty
              :description="
                t('batchBusiness.noTeachingClassesAddedToThisRound')
              "
          /></template>
        </el-table>
      </section>

      <StudentSelection
        v-else
        v-model="previewOfferingId"
        :key="selectedRound.id"
        :import-plan="!!planned && selectedRound.status === 'Open' && !selectedRound.termIsArchived && planned.termIds.includes(selectedRound.academicTermId)"
        :other-round-classes="otherRoundClasses"
        :selected-round="selectedRound"
        :offerings="offerings"
        :enrollments="enrollments"
        :selected-credits="selectedCredits"
        :selected-count="selectedCount"
        :detail-loading="detailLoading"
        :refresh-round="refreshRound"
      />
    </template>

    <el-empty
      v-else-if="!loading"
      :description="t('batchBusiness.noCourseSelectionRounds')"
    />

    <SelectionRoundDialog :state="selectionRoundDialog" />

    <el-dialog
      v-model="offeringDialog"
      :title="
        editingOfferingId
          ? t('selectionTemplate.editTeachingClassConfiguration')
          : t('selectionTemplate.addTeachingClass')
      "
      width="620px"
    >
      <el-form label-position="top">
        <el-form-item
          :label="t('batchBusiness.publishedTeachingClasses')"
          required
        >
          <el-select
            v-model="offeringForm.teachingTaskId"
            filterable
            @change="onTaskChanged"
          >
            <el-option
              v-for="task in selectableTasks"
              :key="task.id"
              :label="`${task.taskNumber} · ${task.courseCode} ${task.courseName}${task.schedulingMode === 'Flexible' ? t('selectionTemplate.flexible') : ''}`"
              :value="task.id"
            />
          </el-select>
        </el-form-item>
        <div class="form-grid compact">
          <el-form-item :label="t('batchBusiness.selectionCapacity')">
            <el-input-number v-model="offeringForm.capacity" :min="1" />
          </el-form-item>
          <el-form-item :label="t('batchBusiness.eligibleStudents')">
            <el-switch
              v-model="offeringForm.isOpenToAll"
              :active-text="t('courseStats.universityStudents')"
              :inactive-text="
                t('selectionTemplate.classesAssociatedWithTheTeachingTask')
              "
            />
          </el-form-item>
        </div>
        <el-form-item :label="t('businessLabels.description')">
          <el-input v-model="offeringForm.notes" type="textarea" :rows="2" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="offeringDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="primary" @click="saveOffering">{{
          t("businessLabels.save")
        }}</el-button>
      </template>
    </el-dialog>

    <OfferingRosterDrawer
      v-if="isManager"
      ref="rosterDrawer"
      :format-date-time="formatDateTime"
      :refresh-round="refreshRound"
    />
  </div>
</template>
<style scoped>
.waitlist-count {
  display: block;
  margin-top: 3px;
  color: #b7791f;
}
</style>
