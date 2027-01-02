import http from "../../../api/http";

export interface CourseOption {
  teachingTaskId: string;
  courseId: string;
  taskNumber: string;
  courseCode: string;
  courseName: string;
  credits: number;
  academicTermName: string;
  teacherNames: string[];
  hasPublishedSchedule: boolean;
  schedulingMode: "Standard" | "Flexible";
}

export interface GradeOption {
  courseId: string;
  courseCode: string;
  courseName: string;
  credits: number;
  totalScore: number | null;
  gradePoint: number | null;
  examStatus: string;
  academicTermName: string;
  taskNumber: string;
  publishedAt: string | null;
}

export interface GradeRecordOption {
  id: string;
  studentName: string;
  studentNumber: string;
  courseName: string;
  totalScore: number | null;
}

export interface Progress {
  reminder?: {
    deadlineUtc: string;
    lastSentUtc?: string | null;
    nextAllowedUtc: string;
    canSend: boolean;
    missingHolidayYears: number[];
  } | null;
  steps: { kind: string; time: string; comment?: string | null }[];
  historyIncomplete?: boolean;
}

export interface AuditItem {
  id: string;
  type: string;
  secondaryId?: string | null;
  title: string;
  time: string;
  status: string;
}

export interface AuditDetail {
  description?: string | null;
  events: { time: string; actorId: string; actorName?: string; stage?: string; action: string; comment?: string }[];
  progress?: Progress | null;
}

export interface ApprovalPage<T> {
  items: T[];
  total: number;
}

export interface ReviewedApproval {
  id: string;
  type: string;
  title: string;
  time: string;
  approved: boolean | null;
  comment: string | null;
}

interface StudentApplication {
  id: string;
  status: string;
  submittedAt: string;
  reason: string;
  reviewComment: string | null;
}

interface CourseApplication extends StudentApplication {
  courseName: string;
}

interface Substitution extends StudentApplication {
  originalCourseCode: string;
  originalCourseName: string;
  substituteCourseCode: string;
  substituteCourseName: string;
}

export const approvalPageSize = 20;

export async function getReviewed(page: number, signal: AbortSignal) {
  const { data } = await http.get<ApprovalPage<ReviewedApproval>>("/approvals/reviewed", {
    params: { page, pageSize: approvalPageSize }, signal,
  });
  return data;
}

export async function getStudentApplications(signal: AbortSignal) {
  const [courses, grades, exemptions, deferred, substitutions] = await Promise.all([
    http.get<CourseOption[]>("/approvals/my-courses", { signal }),
    http.get<GradeOption[]>("/approvals/my-grades", { signal }),
    http.get<CourseApplication[]>("/approvals/exemptions/mine", { signal }),
    http.get<CourseApplication[]>("/approvals/deferred/mine", { signal }),
    http.get<Substitution[]>("/approvals/substitutions/mine", { signal }),
  ]);
  return {
    courses: courses.data, grades: grades.data, exemptions: exemptions.data,
    deferred: deferred.data, substitutions: substitutions.data,
  };
}

export async function getGradeRecords(signal: AbortSignal) {
  return (await http.get<GradeRecordOption[]>("/approvals/grade-records", { signal })).data;
}
