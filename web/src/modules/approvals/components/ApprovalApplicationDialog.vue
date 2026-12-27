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

<style scoped>
.dialog-lead {
  margin-bottom: 18px;
  padding: 14px;
  display: flex;
  align-items: center;
  gap: 12px;
  background: var(--surface-muted);
  border: 1px solid #e6eaf1;
  border-radius: var(--radius-card);
}
.dialog-lead b {
  display: block;
  margin-bottom: 3px;
  font-size: 13px;
}
.dialog-lead p {
  margin: 0;
  color: var(--muted);
  font-size: 11px;
}
.course-picker {
  width: 100%;
  max-height: 330px;
  margin-top: 10px;
  display: grid;
  gap: 8px;
  overflow: auto;
}
.course-choice {
  width: 100%;
  padding: 13px;
  display: grid;
  grid-template-columns: 68px minmax(0, 1fr) auto 20px;
  align-items: center;
  gap: 12px;
  text-align: left;
  background: var(--surface);
  border: 1px solid #e1e6ee;
  border-radius: var(--radius-card);
  cursor: pointer;
  transition:
    border-color 0.15s,
    background 0.15s;
}
.course-choice:hover {
  border-color: #9aabd4;
}
.course-choice.selected {
  background: #f4f7ff;
  border-color: #4b6fd8;
  box-shadow: inset 3px 0 #4b6fd8;
}
.course-code {
  color: #3651a3;
  font:
    700 11px/1.3 ui-monospace,
    monospace;
}
.course-main {
  display: grid;
  min-width: 0;
  gap: 3px;
}
.course-main b {
  color: #1e293b;
  font-size: 13px;
}
.course-main small,
.course-main em {
  overflow: hidden;
  color: var(--text-subtle);
  font-size: 10px;
  font-style: normal;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.schedule-state {
  padding: 4px 7px;
  color: #8a6116;
  background: #fff4d9;
  border-radius: var(--radius-sm);
  font-size: 9px;
}
.schedule-state.ready {
  color: #006b50;
  background: #e5f7ef;
}
.choice-check {
  display: grid;
  place-items: center;
  width: 18px;
  height: 18px;
  color: transparent;
  border: 1px solid #cfd5df;
  border-radius: 50%;
}
.choice-check svg {
  width: 11px;
}
.course-choice.selected .choice-check {
  color: #fff;
  background: #4b6fd8;
  border-color: #4b6fd8;
}
.empty-explanation {
  max-width: 450px;
  margin: -10px auto 0;
  color: var(--muted);
  font-size: 10px;
  line-height: 1.6;
}

.substitution-flow {
  margin-top: 16px;
  display: grid;
  grid-template-columns: minmax(0, 1fr) 24px minmax(0, 1fr);
  align-items: stretch;
  gap: 10px;
}
.substitution-column {
  min-width: 0;
  padding: 14px;
  background: var(--surface-muted);
  border: 1px solid #e5e9f0;
  border-radius: var(--radius-xl);
}
.substitution-column > header {
  margin-bottom: 12px;
  display: flex;
  align-items: center;
  gap: 9px;
}
.substitution-column > header > span {
  width: 25px;
  height: 25px;
  display: grid;
  place-items: center;
  color: #fff;
  background: #405fb7;
  border-radius: var(--radius-control);
  font:
    700 11px/1 ui-monospace,
    monospace;
}
.substitution-column > header div {
  display: grid;
  gap: 2px;
}
.substitution-column > header b {
  font-size: 12px;
}
.substitution-column > header small {
  color: var(--muted);
  font-size: 9px;
}
.flow-arrow {
  display: grid;
  place-items: center;
  color: #7d8fbf;
  font-size: 18px;
}
.mini-course-list {
  max-height: 255px;
  margin-top: 9px;
  display: grid;
  align-content: start;
  gap: 6px;
  overflow: auto;
}
.mini-course-list button {
  padding: 10px;
  display: flex;
  align-items: center;
  gap: 8px;
  text-align: left;
  background: var(--surface);
  border: 1px solid #e2e7ee;
  border-radius: var(--radius-control);
  cursor: pointer;
}
.mini-course-list button:hover {
  border-color: var(--selection-border);
}
.mini-course-list button.selected {
  color: var(--indigo);
  background: var(--selection-surface);
  border-color: var(--selection-border);
  box-shadow: inset 3px 0 var(--selection-border);
}
.mini-course-list button:disabled {
  color: var(--muted);
  background: var(--surface-muted);
  border-color: var(--line);
  cursor: not-allowed;
}
.mini-course-list button:disabled > strong { color: var(--muted); }
.mini-course-list button > span {
  min-width: 0;
  display: grid;
  flex: 1;
  gap: 3px;
}
.mini-course-list button b {
  overflow: hidden;
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.mini-course-list button span small {
  color: var(--text-subtle);
  font-size: 9px;
}
.mini-course-list button > strong {
  color: #087f5b;
  font-size: 16px;
}
.mini-course-list button > strong small {
  margin-left: 1px;
  font-size: 8px;
  font-weight: 500;
}
.reason-field {
  margin-top: 18px;
}
.dialog-footer {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 8px;
}
.dialog-footer > span {
  margin-right: auto;
  overflow: hidden;
  color: var(--muted);
  font-size: 10px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

@media (max-width: 860px) {
  .substitution-flow {
    grid-template-columns: 1fr;
  }
  .flow-arrow {
    transform: rotate(90deg);
  }
}

@media (max-width: 600px) {
  .course-choice {
    grid-template-columns: 58px minmax(0, 1fr) 18px;
  }
  .schedule-state {
    grid-column: 2;
    justify-self: start;
  }
}
</style>
