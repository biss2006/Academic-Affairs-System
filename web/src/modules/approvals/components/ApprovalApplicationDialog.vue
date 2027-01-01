<script setup lang="ts">
import { computed } from "vue"
import { Check, Clock, DocumentChecked, Search } from "@element-plus/icons-vue"
import AttachmentPicker from "../../../components/AttachmentPicker.vue"
import { useApprovalApplicationDialog, type ApprovalApplicationDialogProps } from '../composables/useApprovalApplicationDialog'

const props = defineProps<ApprovalApplicationDialogProps>()
const emit = defineEmits<{ submitted: [] }>();
const {
  t, enrolledCourses, submitting, dialog, dialogType, courseKeyword, originalKeyword,
  substituteKeyword, courseAttachments, form, dialogTitle, selectedCourse, filteredCourses,
  passedGrades, selectOriginal, filteredOriginalCourses, filteredSubstituteCourses,
  selectedOriginal, selectedSubstitute, openDialog, submitForm, courseScheduleText,
} = useApprovalApplicationDialog(props, emit)
defineExpose({ openDialog, passedCount: computed(() => passedGrades.value.length) });
</script>

<template>
  <el-dialog
    v-model="dialog"
    :title="dialogTitle"
    width="min(780px, calc(100vw - 24px))"
    class="application-dialog"
    :show-close="!submitting"
    :close-on-click-modal="!submitting"
    :close-on-press-escape="!submitting"
    destroy-on-close
  >
    <el-form :disabled="submitting" label-position="top">
      <template
        v-if="dialogType === 'exemption' || dialogType === 'deferred'"
      >
        <div class="dialog-lead">
          <span :class="['dialog-lead-icon', dialogType]">
            <DocumentChecked v-if="dialogType === 'exemption'" />
            <Clock v-else />
          </span>
          <div>
            <b>{{
              dialogType === "exemption"
                ? t("approvalBatch.selectATeachingClassForExemption")
                : t("approvalBatch.selectATeachingClassForADeferredExam")
            }}</b>
            <p>
              {{
                t(
                  "approvalBatch.theListIncludesCurrentTermCoursesAndUnarchivedAssignedOrEnrolledCoursesWithPublishedTimetables",
                )
              }}
            </p>
          </div>
        </div>
        <el-form-item :label="t('businessLabels.course')" required>
          <el-input
            v-model="courseKeyword"
            :prefix-icon="Search"
            clearable
            :placeholder="
              t(
                'approvalBatch.searchByCourseNameCodeTeachingClassNumberOrTeacher',
              )
            "
          />
          <div v-if="filteredCourses.length" class="course-picker">
            <button
              v-for="course in filteredCourses"
              :key="course.teachingTaskId"
              type="button"
              :class="[
                'course-choice',
                { selected: form.teachingTaskId === course.teachingTaskId },
              ]"
              @click="form.teachingTaskId = course.teachingTaskId"
            >
              <span class="course-code">{{ course.courseCode }}</span>
              <span class="course-main">
                <b>{{ course.courseName }}</b>
                <small
                  >{{ course.taskNumber }} ·
                  {{ course.academicTermName }}</small
                >
                <em>{{
                  t("approvalBatch.teacherCreditsCredits", {
                    teacher: course.teacherNames.length
                      ? course.teacherNames.join(
                          t("academicPlanning.separator"),
                        )
                      : t("approvalBatch.teacherToBeAssigned"),
                    credits: course.credits,
                  })
                }}</em>
              </span>
              <span
                :class="[
                  'schedule-state',
                  {
                    ready:
                      course.hasPublishedSchedule ||
                      course.schedulingMode === 'Flexible',
                  },
                ]"
              >
                {{ courseScheduleText(course) }}
              </span>
              <span class="choice-check"><Check /></span>
            </button>
          </div>
          <el-empty
            v-else
            :description="
              enrolledCourses.length
                ? t('approvalBatch.noMatchingCourses')
                : t('approvalBatch.noEligibleCourses')
            "
            :image-size="76"
          >
            <p v-if="!enrolledCourses.length" class="empty-explanation">
              {{
                t(
                  "approvalBatch.coursesMustBePublishedTeachingTasksAssignedToYourAdministrativeClassOrSelectedByYouCurrentTermCoursesAndCoursesWithPublishedTimetablesAreShown",
                )
              }}
            </p>
          </el-empty>
        </el-form-item>
      </template>

      <template v-if="dialogType === 'substitution'">
        <el-alert
          :title="t('approvalBatch.bothSubstitutionConditionsMustBeMet')"
          :description="
            t(
              'approvalBatch.theOriginalCourseMustBeACurrentOrScheduledCourseYouTakeOrOneYouFailedTheSubstituteMustHaveAPublishedScoreOfAtLeast60',
            )
          "
          type="info"
          :closable="false"
          show-icon
        />
        <div class="substitution-flow">
          <section class="substitution-column">
            <header>
              <span>1</span>
              <div>
                <b>{{ t("approvalBatch.originalCourse") }}</b
                ><small>{{
                  t("approvalBatch.currentCoursesPreviouslyFailed")
                }}</small>
              </div>
            </header>
            <el-input
              v-model="originalKeyword"
              :prefix-icon="Search"
              clearable
              :placeholder="t('approvalBatch.searchCourses')"
            />
            <div
              v-if="filteredOriginalCourses.length"
              class="mini-course-list"
            >
              <button
                v-for="course in filteredOriginalCourses"
                :key="course.courseId"
                type="button"
                :class="{
                  selected: form.originalCourseId === course.courseId,
                }"
                @click="selectOriginal(course.courseId)"
              >
                <span
                  ><b>{{ course.courseCode }} · {{ course.courseName }}</b
                  ><small
                    >{{ course.detail }} ·
                    {{
                      t("approvalBatch.countCredits", {
                        count: course.credits,
                      })
                    }}</small
                  ></span
                >
                <el-tag
                  size="small"
                  :type="course.source === 'assigned' ? 'primary' : 'danger'"
                >
                  {{
                    course.source === "assigned"
                      ? t("approvalBatch.enrolled")
                      : t("approvalBatch.failed")
                  }}
                </el-tag>
              </button>
            </div>
            <el-empty
              v-else
              :image-size="62"
              :description="t('approvalBatch.noEligibleOriginalCourses')"
            />
          </section>
          <div class="flow-arrow">→</div>
          <section class="substitution-column">
            <header>
              <span>2</span>
              <div>
                <b>{{ t("equivalency.substitute") }}</b
                ><small>{{ t("approvalBatch.publishedPassingGrade") }}</small>
              </div>
            </header>
            <el-input
              v-model="substituteKeyword"
              :prefix-icon="Search"
              clearable
              :placeholder="t('approvalBatch.searchCourses')"
            />
            <div
              v-if="filteredSubstituteCourses.length"
              class="mini-course-list"
            >
              <button
                v-for="course in filteredSubstituteCourses"
                :key="course.courseId"
                type="button"
                :disabled="course.courseId === form.originalCourseId"
                :class="{
                  selected: form.substituteCourseId === course.courseId,
                }"
                @click="form.substituteCourseId = course.courseId"
              >
                <span
                  ><b>{{ course.courseCode }} · {{ course.courseName }}</b
                  ><small
                    >{{ course.academicTermName }} ·
                    {{
                      t("approvalBatch.countCredits", {
                        count: course.credits,
                      })
                    }}</small
                  ></span
                >
                <strong
                  >{{ course.totalScore
                  }}<small>{{ t("approvalBatch.points") }}</small></strong
                >
              </button>
            </div>
            <el-empty
              v-else
              :image-size="62"
              :description="t('approvalBatch.noPassedCourses')"
            >
              <p class="empty-explanation">
                {{
                  t(
                    "approvalBatch.scheduledCoursesWithoutPublishedGradesCannotBeUsedAsSubstitutes",
                  )
                }}
              </p>
            </el-empty>
          </section>
        </div>
      </template>

      <template v-if="dialogType === 'gradeMod'">
        <el-form-item :label="t('approvalBatch.gradeRecord')" required>
          <el-select
            v-model="form.gradeRecordId"
            filterable
            :placeholder="t('approvalBatch.selectAPublishedGrade')"
          >
            <el-option
              v-for="record in gradeRecords"
              :key="record.id"
              :label="`${record.studentName}(${record.studentNumber}) — ${record.courseName} — ${t('approvalBatch.scorePoints', { score: record.totalScore })}`"
              :value="record.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('approvalBatch.changeTo')" required>
          <el-input-number
            v-model="form.requestedScore"
            :min="0"
            :max="100"
          />
        </el-form-item>
      </template>

      <el-form-item
        class="reason-field"
        :label="t('approvalBatch.reasonForRequest')"
        required
      >
        <el-input
          v-model="form.reason"
          type="textarea"
          :rows="4"
          maxlength="500"
          show-word-limit
          :placeholder="
            dialogType === 'deferred'
              ? t('approvalBatch.explainWhyYouCannotAttendTheExamOnTime')
              : dialogType === 'substitution'
                ? t(
                    'approvalBatch.explainHowTheCoursesCorrespondInContentCreditsOrDegreeRequirements',
                  )
                : t(
                    'approvalBatch.explainTheBasisAndCircumstancesOfYourRequest',
                  )
          "
        />
      </el-form-item>
      <el-form-item v-if="dialog && (dialogType === 'exemption' || dialogType === 'deferred')" :label="t('approvalAttachments.title')">
        <AttachmentPicker :key="dialogType" :policy-endpoint="`/approval-attachments/policy/${dialogType === 'exemption' ? 'CourseExemption' : 'DeferredExam'}`" @change="courseAttachments = $event" />
      </el-form-item>
    </el-form>
    <template #footer>
      <div class="dialog-footer">
        <span v-if="selectedCourse"
          >{{ selectedCourse.courseCode }} ·
          {{ selectedCourse.courseName }}</span
        >
        <span v-else-if="selectedOriginal || selectedSubstitute">
          {{
            selectedSubstitute?.courseName ??
            t("approvalBatch.selectASubstituteCourse")
          }}
          →
          {{
            selectedOriginal?.courseName ??
            t("approvalBatch.selectTheOriginalCourse")
          }}
        </span>
        <el-button :disabled="submitting" @click="dialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="primary" :loading="submitting" @click="submitForm">{{
          t("statusChanges.submit")
        }}</el-button>
      </div>
    </template>
  </el-dialog>
</template>
<style scoped src="../approvalCards.css"></style>
<style scoped src="./ApprovalApplicationDialog.css"></style>
