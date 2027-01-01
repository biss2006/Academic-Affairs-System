<script setup lang="ts">
import { computed, reactive, ref, toRefs } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { Check, Clock, DocumentChecked, Search } from "@element-plus/icons-vue";
import AttachmentPicker from "../../../components/AttachmentPicker.vue";
import type { CourseOption, GradeOption, GradeRecordOption } from "../api/approvalQueries";

const { t } = useI18n();
const props = defineProps<{ enrolledCourses: CourseOption[]; myGrades: GradeOption[]; gradeRecords: GradeRecordOption[] }>();
const { enrolledCourses, myGrades } = toRefs(props);
const emit = defineEmits<{ submitted: [] }>();

interface SubstitutionTarget {
  courseId: string;
  courseCode: string;
  courseName: string;
  credits: number;
  source: "assigned" | "failed";
  detail: string;
}
const submitting = ref(false);
const dialog = ref(false);
const dialogType = ref("");
const courseKeyword = ref("");
const originalKeyword = ref("");
const substituteKeyword = ref("");
const courseAttachments = ref<File[]>([]);
const form = reactive({
  teachingTaskId: "",
  reason: "",
  originalCourseId: "",
  substituteCourseId: "",
  gradeRecordId: "",
  requestedScore: 0,
});

const dialogTitle = computed(
  () =>
    ({
      exemption: t("approvalBatch.requestCourseExemption"),
      deferred: t("approvalBatch.requestADeferredExam"),
      gradeMod: t("approvalBatch.gradeChangeRequest"),
      substitution: t("approvalBatch.requestCourseSubstitution"),
    })[dialogType.value] ?? t("approvalBatch.newRequest"),
);

const selectedCourse = computed(() =>
  enrolledCourses.value.find(
    (course) => course.teachingTaskId === form.teachingTaskId,
  ),
);

const filteredCourses = computed(() => {
  const keyword = courseKeyword.value.trim().toLocaleLowerCase();
  if (!keyword) return enrolledCourses.value;
  return enrolledCourses.value.filter((course) =>
    [
      course.courseCode,
      course.courseName,
      course.taskNumber,
      ...course.teacherNames,
    ].some((value) => value?.toLocaleLowerCase().includes(keyword)),
  );
});

function uniqueGrades(predicate: (grade: GradeOption) => boolean) {
  const result = new Map<string, GradeOption>();
  for (const grade of myGrades.value) {
    if (predicate(grade) && !result.has(grade.courseId))
      result.set(grade.courseId, grade);
  }
  return [...result.values()];
}

const failedGrades = computed(() =>
  uniqueGrades(
    (grade) => grade.totalScore != null && Number(grade.totalScore) < 60,
  ),
);
const passedGrades = computed(() =>
  uniqueGrades(
    (grade) => grade.totalScore != null && Number(grade.totalScore) >= 60,
  ),
);

const substitutionTargets = computed<SubstitutionTarget[]>(() => {
  const result = new Map<string, SubstitutionTarget>();
  for (const course of enrolledCourses.value) {
    result.set(course.courseId, {
      courseId: course.courseId,
      courseCode: course.courseCode,
      courseName: course.courseName,
      credits: course.credits,
      source: "assigned",
      detail: `${course.academicTermName} · ${course.taskNumber}`,
    });
  }
  for (const grade of failedGrades.value) {
    if (!result.has(grade.courseId)) {
      result.set(grade.courseId, {
        courseId: grade.courseId,
        courseCode: grade.courseCode,
        courseName: grade.courseName,
        credits: grade.credits,
        source: "failed",
        detail: `${grade.academicTermName} · ${t("approvalBatch.scorePoints", { score: grade.totalScore })}`,
      });
    }
  }
  return [...result.values()];
});

function matchesCourse(
  item: { courseCode: string; courseName: string },
  keyword: string,
) {
  const normalized = keyword.trim().toLocaleLowerCase();
  return (
    !normalized ||
    item.courseCode.toLocaleLowerCase().includes(normalized) ||
    item.courseName.toLocaleLowerCase().includes(normalized)
  );
}

function selectOriginal(courseId: string) {
  form.originalCourseId = courseId;
  if (form.substituteCourseId === courseId) form.substituteCourseId = "";
}

const filteredOriginalCourses = computed(() =>
  substitutionTargets.value.filter((item) =>
    matchesCourse(item, originalKeyword.value),
  ),
);
const filteredSubstituteCourses = computed(() =>
  passedGrades.value.filter((item) =>
    matchesCourse(item, substituteKeyword.value),
  ),
);

const selectedOriginal = computed(() =>
  substitutionTargets.value.find(
    (item) => item.courseId === form.originalCourseId,
  ),
);
const selectedSubstitute = computed(() =>
  passedGrades.value.find((item) => item.courseId === form.substituteCourseId),
);

function openDialog(type: "exemption" | "deferred" | "substitution" | "gradeMod") {
  if (submitting.value) return;
  dialogType.value = type;
  courseAttachments.value = [];
  courseKeyword.value = "";
  originalKeyword.value = "";
  substituteKeyword.value = "";
  Object.assign(form, {
    teachingTaskId: "",
    reason: "",
    originalCourseId: "",
    substituteCourseId: "",
    gradeRecordId: "",
    requestedScore: 0,
  });
  dialog.value = true;
}

async function submitForm() {
  if (submitting.value) return;
  if (!form.reason.trim()) {
    ElMessage.warning(t("approvalBatch.enterAReasonForTheRequest"));
    return;
  }
  submitting.value = true;
  try {
    if (dialogType.value === "exemption" || dialogType.value === "deferred") {
      const exemption = dialogType.value === "exemption";
      if (!form.teachingTaskId) {
        ElMessage.warning(exemption ? t("approvalBatch.selectACourseForExemption") : t("approvalBatch.selectACourseForADeferredExam"));
        return;
      }
      const body = new FormData();
      body.append("teachingTaskId", form.teachingTaskId);
      body.append("reason", form.reason);
      courseAttachments.value.forEach(file => body.append("files", file));
      const endpoint = exemption ? "/approvals/exemptions-with-attachments" : "/approvals/deferred-with-attachments";
      await http.post(endpoint, body, { timeout: 120000 });
    } else if (dialogType.value === "gradeMod") {
      if (!form.gradeRecordId) {
        ElMessage.warning(t("approvalBatch.selectAGradeRecord"));
        return;
      }
      await http.post("/approvals/grade-modifications", {
        gradeRecordId: form.gradeRecordId,
        requestedScore: form.requestedScore,
        reason: form.reason,
      });
    } else if (dialogType.value === "substitution") {
      if (!form.originalCourseId || !form.substituteCourseId) {
        ElMessage.warning(
          t("approvalBatch.selectBothTheOriginalAndSubstituteCourses"),
        );
        return;
      }
      await http.post("/approvals/substitutions", {
        originalCourseId: form.originalCourseId,
        substituteCourseId: form.substituteCourseId,
        reason: form.reason,
      });
    }
    dialog.value = false;
    ElMessage.success(t("approvalBatch.requestSubmitted"));
    emit("submitted");
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    submitting.value = false;
  }
}

function courseScheduleText(course: CourseOption) {
  if (course.schedulingMode === "Flexible")
    return t("approvalBatch.flexibleCourse");
  return course.hasPublishedSchedule
    ? t("approvalBatch.timetablePublished")
    : t("approvalBatch.awaitingTimetablePublication");
}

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
