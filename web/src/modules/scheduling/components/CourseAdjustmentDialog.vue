<script setup lang="ts">
import { useCourseAdjustmentDialog, type CourseAdjustmentDialogProps } from '../composables/useCourseAdjustmentDialog'

const props = defineProps<CourseAdjustmentDialogProps>()
const emit = defineEmits<{ created: [] }>();
const {
  t, dialog, sessionOptions, classrooms, sessionTask, sessionLoading, creating, substituteTeachers,
  substituteTeachersLoading, form, sourceRequired, selectedSession, periodOptions, sessionKey,
  sessionLabel, openCreate, loadSessionOptions, selectSession, submit, loadSubstituteTeachers,
  changeType, showTarget, showSub,
} = useCourseAdjustmentDialog(props, emit)
defineExpose({ open: openCreate });
</script>

<template>
  <el-dialog
    v-model="dialog"
    :title="t('adjustmentBatch.requestASingleClassAdjustment')"
    width="760px"
    top="4vh"
    class="adjustment-dialog"
    :close-on-click-modal="!creating"
    :close-on-press-escape="!creating"
    :show-close="!creating"
  >
    <el-form label-position="top" class="adjustment-form">
      <section class="adjustment-step">
        <header>
          <b>1</b>
          <div>
            <h3>{{ t("adjustmentBatch.selectAdjustmentType") }}</h3>
            <p v-if="sourceRequired">
              {{
                t("adjustmentBatch.eachRequestAppliesToOneSpecificSession")
              }}
            </p>
          </div>
        </header>
        <el-form-item :label="t('statusChanges.type')" required>
          <el-segmented
            v-model="form.type"
            :options="[
              { label: t('adjustmentBatch.reschedule'), value: 'Reschedule' },
              { label: t('adjustmentBatch.cancelClass'), value: 'Cancel' },
              { label: t('adjustmentBatch.makeupClass'), value: 'Makeup' },
              {
                label: t('adjustmentBatch.substituteTeacher'),
                value: 'Substitute',
              },
            ]"
            @change="changeType"
          />
        </el-form-item>
        <el-alert
          :title="
            form.type === 'Reschedule'
              ? t(
                  'adjustmentBatch.moveTheOriginalSessionToADifferentDateAndPeriodTheOriginalTimeIsFreed',
                )
              : form.type === 'Cancel'
                ? t(
                    'adjustmentBatch.cancelOnlyTheSelectedSessionOtherWeeksAreUnaffected',
                  )
                : form.type === 'Makeup'
                  ? t(
                      'adjustmentBatch.keepTheOriginalSessionAndAddAMakeupClass',
                    )
                  : t(
                      'adjustmentBatch.addASubstituteTeacherToTheTeachingClass',
                    )
          "
          type="info"
          :closable="false"
        />
      </section>

      <section class="adjustment-step">
        <header>
          <b>2</b>
          <div>
            <h3>{{ t(sourceRequired ? "adjustmentBatch.selectTheOriginalSession" : "adjustmentBatch.selectATeachingClass") }}</h3>
            <p v-if="sourceRequired">
              {{
                t(
                  "adjustmentBatch.chooseFromThePublishedTimetableInsteadOfEnteringTheWeekAndDayManually",
                )
              }}
            </p>
          </div>
        </header>
        <el-form-item :label="t('adjustmentBatch.teachingClass')" required>
          <el-select
            v-model="form.teachingTaskId"
            filterable
            :placeholder="t('adjustmentBatch.selectATeachingClassYouTeach')"
            @change="loadSessionOptions"
          >
            <el-option
              v-for="t in tasks"
              :key="t.id"
              :label="`${t.taskNumber} · ${t.courseName}`"
              :value="t.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item
          v-if="sourceRequired"
          :label="t('adjustmentBatch.originalSession')"
          required
        >
          <el-select
            v-model="form.sourceKey"
            filterable
            :loading="sessionLoading"
            :placeholder="t('adjustmentBatch.selectAWeekDayAndPeriod')"
            @change="selectSession"
          >
            <el-option
              v-for="session in sessionOptions"
              :key="sessionKey(session)"
              :label="sessionLabel(session)"
              :value="sessionKey(session)"
              :disabled="session.hasExistingAdjustment"
            >
              <span>{{ sessionLabel(session) }}</span>
              <small
                v-if="session.hasExistingAdjustment"
                class="session-used"
                >{{ t("adjustmentBatch.requestExists") }}</small
              >
            </el-option>
          </el-select>
        </el-form-item>
        <el-empty
          v-if="
            form.teachingTaskId &&
            sourceRequired &&
            !sessionLoading &&
            !sessionOptions.length
          "
          :description="
            t(
              'adjustmentBatch.noPublishedSessionsAreAvailableForThisTeachingClass',
            )
          "
          :image-size="56"
        />
      </section>

      <section
        v-if="showTarget(form.type)"
        class="adjustment-step target-step"
      >
        <header>
          <b>3</b>
          <div>
            <h3>
              {{
                form.type === "Reschedule"
                  ? t("adjustmentBatch.scheduleTheRescheduledSession")
                  : t("adjustmentBatch.scheduleTheMakeupSession")
              }}
            </h3>
            <p>
              {{
                t(
                  "adjustmentBatch.theOriginalDurationIsRetainedTeacherClassAndClassroomConflictsAreCheckedDuringReview",
                )
              }}
            </p>
          </div>
        </header>
        <div class="source-target-strip" v-if="selectedSession">
          <div>
            <span>{{ t("adjustmentBatch.originalSession") }}</span
            ><strong>{{ sessionLabel(selectedSession) }}</strong>
          </div>
          <i>→</i>
          <div>
            <span>{{ t("adjustmentBatch.targetSession") }}</span
            ><strong
              >{{ form.targetDate || t("adjustmentBatch.selectADate") }} ·
              {{
                form.startPeriod
                  ? t("adjustmentBatch.fromPeriodNumber", {
                      number: form.startPeriod,
                    })
                  : t("adjustmentBatch.selectAPeriod")
              }}</strong
            >
          </div>
        </div>
        <div class="form-grid two">
          <el-form-item :label="t('adjustmentBatch.targetDate')" required>
            <el-date-picker
              v-model="form.targetDate"
              type="date"
              value-format="YYYY-MM-DD"
              :disabled-date="
                (date: Date) =>
                  sessionTask &&
                  (date < new Date(`${sessionTask.termStartDate}T00:00:00`) ||
                    date > new Date(`${sessionTask.termEndDate}T23:59:59`))
              "
              :placeholder="t('adjustmentBatch.selectADateWithinThisTerm')"
            />
          </el-form-item>
          <el-form-item
            :label="t('adjustmentBatch.targetStartingPeriod')"
            required
          >
            <el-select
              v-model="form.startPeriod"
              :placeholder="t('adjustmentBatch.selectAPeriod2')"
            >
              <el-option
                v-for="o in periodOptions"
                :key="o.value"
                :label="o.label"
                :value="o.value"
              />
            </el-select>
          </el-form-item>
        </div>
        <el-form-item :label="t('adjustmentBatch.targetClassroom')">
          <el-select
            v-model="form.classroomId"
            clearable
            filterable
            :placeholder="
              t('adjustmentBatch.leaveBlankToUseTheOriginalClassroom')
            "
          >
            <el-option
              v-for="room in classrooms"
              :key="room.id"
              :label="`${room.campusName} · ${room.buildingName} ${room.name} · ${t('adjustmentBatch.countPeople', { count: room.capacity })}`"
              :value="room.id"
            />
          </el-select>
        </el-form-item>
      </section>

      <template v-if="showSub(form.type)">
        <section class="adjustment-step">
          <header>
            <b>3</b>
            <div>
              <h3>{{ t("adjustmentBatch.selectASubstituteTeacher") }}</h3>
              <p>
                {{ t("adjustmentBatch.theSubstituteMustBeAnActiveTeacher") }}
              </p>
            </div>
          </header>
          <el-form-item
            :label="t('adjustmentBatch.substituteTeacher3')"
            required
          >
            <el-select
              v-model="form.substituteTeacherId"
              filterable
              :loading="substituteTeachersLoading"
              :placeholder="t('adjustmentBatch.selectASubstituteTeacher')"
              @visible-change="(open: boolean) => {
                if (open && !substituteTeachers.length) loadSubstituteTeachers();
              }"
            >
              <el-option
                v-for="teacher in substituteTeachers"
                :key="teacher.id"
                :label="`${teacher.name} · ${teacher.teacherNumber}`"
                :value="teacher.id"
              />
            </el-select>
          </el-form-item>
        </section>
      </template>

      <el-form-item
        :label="t('adjustmentBatch.reasonForRequest')"
        required
        class="reason-field"
      >
        <el-input
          v-model="form.reason"
          type="textarea"
          :rows="3"
          maxlength="500"
          show-word-limit
          :placeholder="t('adjustmentBatch.explainTheReasonForTheAdjustment')"
        />
      </el-form-item>
      <el-form-item>
        <el-checkbox v-model="form.submit">{{
          t("adjustmentBatch.sendForReviewImmediately")
        }}</el-checkbox>
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button :disabled="creating" @click="dialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" :loading="creating" :disabled="sessionLoading" @click="submit">{{
        t(form.submit ? "statusChanges.submit" : "workflowBatch.saveDraft")
      }}</el-button>
    </template>
  </el-dialog>
</template>
<style scoped src="./CourseAdjustmentDialog.css"></style>
