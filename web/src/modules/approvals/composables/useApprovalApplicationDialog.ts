import { computed, reactive, ref, toRefs } from "vue"
import { useI18n } from "vue-i18n"
import { ElMessage } from "element-plus"
import http, { apiErrorMessage } from "../../../api/http"
import type { CourseOption, GradeOption, GradeRecordOption } from "../api/approvalQueries"

interface SubstitutionTarget {
  courseId: string;
  courseCode: string;
  courseName: string;
  credits: number;
  source: "assigned" | "failed";
  detail: string;
}

export type ApprovalApplicationDialogProps = { enrolledCourses: CourseOption[]; myGrades: GradeOption[]; gradeRecords: GradeRecordOption[] }

export function useApprovalApplicationDialog(props: Readonly<ApprovalApplicationDialogProps>, emit: (event: 'submitted') => void) {
  const { t } = useI18n();
  const { enrolledCourses, myGrades } = toRefs(props);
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

  return {
    t, enrolledCourses, submitting, dialog, dialogType, courseKeyword, originalKeyword,
    substituteKeyword, courseAttachments, form, dialogTitle, selectedCourse, filteredCourses,
    passedGrades, selectOriginal, filteredOriginalCourses, filteredSubstituteCourses,
    selectedOriginal, selectedSubstitute, openDialog, submitForm, courseScheduleText,
  }
}
