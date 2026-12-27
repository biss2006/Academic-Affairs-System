import { useI18n } from "vue-i18n";
import type { PendingApproval } from "./api/approvalReviews";

interface ApprovalDefinition {
  label: string;
  path?: string;
  query?: (item: PendingApproval) => Record<string, string> | undefined;
  progress?: "timeline" | "form";
  attachments?: boolean;
  cycle?: "teacher" | "current";
  auditRole?: "DormitoryAdmin" | "StudentAffairsAdmin";
}

// Order is also the manager audit selector order. The API authorizes each operation.
const definitions = new Map<string, ApprovalDefinition>([
  ["CourseExemption", {
    label: "approvalBatch.courseExemption",
    progress: "form",
    attachments: true,
  }],
  ["DeferredExam", {
    label: "approvalBatch.deferredExam",
    progress: "form",
    attachments: true,
  }],
  ["CourseSubstitution", {
    label: "approvalBatch.courseSubstitution",
    progress: "form",
  }],
  ["StudentLeave", {
    label: "approvalCenter.studentLeave",
  }],
  ["StudentStatusChange", {
    label: "approvalBatch.studentStatusChange",
    path: "/student-status-changes",
    progress: "form",
  }],
  ["StudentDiscipline", {
    label: "approvalCenter.studentDiscipline",
    path: "/student-disciplines",
    query: ({ id }) => ({ id }),
    auditRole: "StudentAffairsAdmin",
  }],
  ["DormitoryApplication", {
    label: "approvalCenterExtra.dormitory",
    path: "/dormitory-applications",
    query: ({ id }) => ({ id }),
    progress: "form",
    auditRole: "DormitoryAdmin",
  }],
  ["AssessmentDeclaration", {
    label: "approvalCenterExtra.assessmentDeclaration",
    path: "/comprehensive-assessments",
    query: ({ id }) => ({ tab: "reviews", id }),
    progress: "form",
    attachments: true,
    cycle: "current",
    auditRole: "StudentAffairsAdmin",
  }],
  ["AssessmentAppeal", {
    label: "approvalCenterExtra.assessmentAppeal",
    path: "/comprehensive-assessments",
    query: ({ id }) => ({ tab: "appeals", id }),
    progress: "timeline",
    auditRole: "StudentAffairsAdmin",
  }],
  ["GradeModification", {
    label: "approvalBatch.gradeChange",
    progress: "form",
  }],
  ["CourseAdjustment", {
    label: "approvalCenterAdjustment",
    progress: "form",
  }],
  ["TeacherCourseApplication", {
    label: "approvalCenterExtra.teacherCourse",
    path: "/teaching-preferences",
    progress: "form",
    cycle: "teacher",
  }],
  ["GradeSheet", {
    label: "approvalBatch.gradeReview",
    path: "/grades",
    query: ({ id }) => ({ sheetId: id }),
    progress: "form",
    cycle: "current",
  }],
  ["GradeSubmissionBatch", {
    label: "approvalCenterExtra.gradeBatch",
    path: "/grades",
    query: ({ secondaryId }) => secondaryId ? { sheetId: secondaryId } : undefined,
    progress: "form",
    cycle: "current",
  }],
  ["ExperimentGradeSheet", {
    label: "approvalCenterExtra.experimentGrade",
    path: "/experiment-grades",
    progress: "form",
    cycle: "current",
  }],
  ["GradeAppeal", {
    label: "approvalCenterExtra.gradeAppeal",
    path: "/grades",
    query: ({ id }) => ({ appealId: id }),
  }],
  ["AttendanceAppeal", {
    label: "approvalBatch.attendanceAppeal",
    path: "/teacher-attendance",
  }],
  ["ClassroomReservation", {
    label: "approvalCenterExtra.classroom",
    path: "/classroom-reservations",
    query: () => ({ tab: "review" }),
    progress: "timeline",
  }],
  ["CampusRegistration", {
    label: "approvalCenterExtra.campusRegistration",
    path: "/campus-registrations",
  }],
  ["TeachingImprovement", {
    label: "approvalCenterExtra.teachingImprovement",
    path: "/evaluations",
  }],
  ["GraduationClearance", {
    label: "approvalCenterClearance",
    path: "/graduation-clearance",
  }],
]);

export function approvalDefinition(type: string) {
  return definitions.get(type);
}

export function auditOptions(manager: boolean, roles: readonly string[]) {
  if (manager) return Array.from(definitions.keys());
  const result: string[] = [];
  for (const role of ["DormitoryAdmin", "StudentAffairsAdmin"]) {
    if (!roles.includes(role)) continue;
    for (const [type, definition] of definitions) {
      if (definition.auditRole === role) result.push(type);
    }
  }
  return result;
}

export function approvalRoute(type: string) {
  return definitions.get(type)?.path ?? "";
}

export function useApprovalLabels() {
  const { t } = useI18n();

  function approvalCountLabel(type: string) {
    const definition = definitions.get(type);
    return definition ? t(definition.label) : type;
  }

  function approvalLabel(item: PendingApproval) {
    // The server localizes the actual adjustment subtype in the request language.
    if (item.label && (item.type === "CourseAdjustment" || !definitions.has(item.type))) return item.label;
    return approvalCountLabel(item.type);
  }

  function progressLabel(kind: string) {
    const labels: Record<string, string> = {
      submitted: "submitted",
      started: "started",
      created: "created",
      approved: "approved",
      rejected: "rejected",
      returned: "returned",
      published: "published",
      cancelled: "cancelled",
      counselorApproved: "counselorApproved",
      counselorRejected: "counselorRejected",
      legacyReviewed: "legacyReviewed",
      collegeApproved: "collegeApproved",
      collegeRejected: "collegeRejected",
      receivingCollegeApproved: "receivingCollegeApproved",
      receivingCollegeRejected: "receivingCollegeRejected",
      finalApproved: "finalApproved",
      finalRejected: "finalRejected",
      dormitoryApproved: "dormitoryApproved",
      dormitoryRejected: "dormitoryRejected",
    };
    return t(`approvalProgress.${labels[kind] ?? "submitted"}`);
  }

  return { approvalCountLabel, approvalLabel, progressLabel };
}
