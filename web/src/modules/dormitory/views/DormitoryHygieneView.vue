<script setup lang="ts">
import StudentHygieneCalculator from "../components/StudentHygieneCalculator.vue"
import HygieneCalculationPanel from "../components/HygieneCalculationPanel.vue"
import CustomExportDialog from "../../../components/CustomExportDialog.vue"
import HousingOverviewPanel from "../components/HousingOverviewPanel.vue"
import { Download, HomeFilled, Plus, Upload } from "@element-plus/icons-vue"
import VacantBedPicker from "../../../components/VacantBedPicker.vue"
import HousingDialogs from "../components/HousingDialogs.vue"
import HousingAllocationPanel from "../components/HousingAllocationPanel.vue"
import HygieneScoresPanel from "../components/HygieneScoresPanel.vue"
import { useDormitoryHygienePage, type DormitoryHygieneViewProps } from '../composables/useDormitoryHygienePage'

const props = defineProps<DormitoryHygieneViewProps>()
const {
  t, router, targetApplicationId, housing, isStudent, canManage, canCounselor, loading, saving,
  activeTab, overview, buildings, applications, myApplications, applicationPage,
  applicationPageSize, applicationTotal, mine, transferDialog, checkInDateDialog,
  applicationDialog, finalDialog, transferStudent, editingOccupant, finalApplication, transferForm,
  checkInDateForm, applicationForm, finalForm, terms, housingFile, pageTitle, pageDescription,
  gender, appStatus, appType, appStatusLabel, gradeLabel, fmt, safe, loadApps, refreshHousing,
  downloadHousingTemplate, openHousingExport, exportSelected, importHousing,
  openTransfer, transfer, openCheckInDate, saveCheckInDate, createApplication, cancelApp,
  counselorReview, openFinal, finalReview,
} = useDormitoryHygienePage(props)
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
<style scoped src="./DormitoryHygieneView.css"></style>
