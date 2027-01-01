<script setup lang="ts">
import { academicTermLabel, academicTermOptionClass } from "../../../utils/academicTerms"
import type { useCourseSelectionPage } from '../composables/useCourseSelectionPage'

const { state } = defineProps<{ state: ReturnType<typeof useCourseSelectionPage>['selectionRoundDialog'] }>()
const { t, terms, gradeOptions, roundDialog, editingRoundId, roundForm, saveRound } = state
</script>

<template>
  <el-dialog
    v-model="roundDialog"
    :title="
      editingRoundId
        ? t('selectionTemplate.editSelectionRound')
        : t('selectionTemplate.newSelectionRound')
    "
    width="720px"
  >
    <el-form label-position="top">
      <div class="form-grid">
        <el-form-item :label="t('batchBusiness.offeringTerm')" required>
          <el-select v-model="roundForm.academicTermId">
            <el-option
              v-for="term in terms"
              :key="term.id"
              :label="academicTermLabel(term)"
              :value="term.id"
              :class="academicTermOptionClass(term)"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('businessLabels.batchName')" required>
          <el-input
            v-model="roundForm.name"
            :placeholder="
              t('selectionTemplate.forExampleFirstSelectionRound')
            "
          />
        </el-form-item>
      </div>
      <el-form-item :label="t('batchBusiness.selectionType')" required>
        <el-radio-group v-model="roundForm.scope">
          <el-radio value="All">{{
            t("selectionTemplate.regularSelection")
          }}</el-radio>
          <el-radio value="RetakeOnly">{{
            t("selectionTemplate.retakeOnly")
          }}</el-radio>
        </el-radio-group>
        <div class="form-hint">
          {{
            t(
              "selectionTemplate.retakeOnlyRoundsOpenAndCloseOnTheirOwnScheduleAndAreVisibleOnlyToStudentsWhoPreviouslyFailedAndHaveNotYetPassed",
            )
          }}
        </div>
      </el-form-item>
      <div class="form-grid">
        <el-form-item :label="t('batchBusiness.selectionStartTime')" required>
          <el-date-picker
            v-model="roundForm.startsAt"
            type="datetime"
            value-format="YYYY-MM-DD HH:mm:ss"
          />
        </el-form-item>
        <el-form-item :label="t('batchBusiness.selectionEndTime')" required>
          <el-date-picker
            v-model="roundForm.endsAt"
            type="datetime"
            value-format="YYYY-MM-DD HH:mm:ss"
          />
        </el-form-item>
      </div>
      <div class="form-grid">
        <el-form-item
          :label="t('batchBusiness.courseWithdrawalDeadline')"
          required
        >
          <el-date-picker
            v-model="roundForm.withdrawalEndsAt"
            type="datetime"
            value-format="YYYY-MM-DD HH:mm:ss"
          />
        </el-form-item>
        <el-form-item :label="t('batchBusiness.creditLimitForThisRound')">
          <el-input-number
            v-model="roundForm.maxCredits"
            :min="0.5"
            :max="99"
            :step="0.5"
          />
        </el-form-item>
      </div>
      <div class="form-grid">
        <el-form-item :label="t('equivalency.grade')">
          <el-select
            v-model="roundForm.eligibleGrades"
            multiple
            collapse-tags
            collapse-tags-tooltip
            clearable
            :placeholder="t('batchBusiness.leaveEmptyForAllEnrollmentYears')"
          >
            <el-option
              v-for="grade in gradeOptions"
              :key="grade"
              :label="t('selectionTemplate.enrolledYear', { year: grade })"
              :value="grade"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('batchBusiness.maximumCourses')">
          <el-input-number
            v-model="roundForm.maxCourseCount"
            :min="1"
            :max="100"
            :placeholder="t('batchBusiness.noLimit')"
          />
        </el-form-item>
      </div>
      <el-alert
        type="info"
        :closable="false"
        :title="
          t(
            'selectionTemplate.eligibleEnrollmentYearsRestrictRoundVisibilitySelfSelectionWaitlistsAdministrativeEnrollmentAndAutomaticPromotionLeaveEmptyForAllYears',
          )
        "
      />
      <el-form-item :label="t('businessLabels.description')">
        <el-input v-model="roundForm.notes" type="textarea" :rows="3" />
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="roundDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" @click="saveRound">{{
        t("workflowBatch.saveDraft")
      }}</el-button>
    </template>
  </el-dialog>
</template>
