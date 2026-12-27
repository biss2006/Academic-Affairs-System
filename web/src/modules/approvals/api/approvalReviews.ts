import http from "../../../api/http";

export interface PendingApproval {
  type: string;
  id: string;
  title: string;
  desc: string;
  time: string;
  college: string;
  label?: string;
  stage?: string | null;
  secondaryId?: string | null;
  deadlineUtc?: string | null;
  missingHolidayYears?: number[] | null;
}

const coursePaths = new Map([
  ["CourseExemption", "exemptions"],
  ["DeferredExam", "deferred"],
  ["CourseSubstitution", "substitutions"],
]);

export function acceptsApprovalComment(type: string) {
  return coursePaths.has(type);
}

function reviewRequest(item: PendingApproval, approved: boolean, comment: string) {
  const { type, id, stage, secondaryId } = item;
  const action = approved ? "approve" : "reject";
  const decision = { approved, comment: comment || null };
  const course = coursePaths.get(type);
  if (course) return { path: `/approvals/${course}/${id}/${action}`, body: { comment } };
  switch (type) {
    case "StudentStatusChange": {
      const step = stage === "receivingCollege" ? "receiving-college-review" : "review";
      return { path: `/student-status-changes/${id}/${step}`, body: decision };
    }
    case "TeacherCourseApplication":
      return {
        path: `/teacher-course-applications/${id}/review`,
        body: { status: approved ? "Approved" : "Rejected", reviewComment: comment || null },
      };
    case "ClassroomReservation":
      return { path: `/classroom-reservations/${id}/${action}`, body: { comment: comment || null } };
    case "CampusRegistration":
      return { path: `/campus-registrations/applications/${id}/review`, body: decision };
    case "AttendanceAppeal":
      if (!secondaryId) return;
      return {
        path: `/attendance/appeals/${secondaryId}/${id}/review`,
        body: { approve: approved, comment: comment || null },
      };
    case "DormitoryApplication":
      if (stage !== "counselor") return;
      return { path: `/dormitory-services/applications/${id}/counselor-review`, body: decision };
    case "AssessmentDeclaration":
      if (stage !== "counselor") return;
      return { path: `/comprehensive-assessments/declarations/${id}/review`, body: decision };
    case "CourseAdjustment":
      return { path: `/course-adjustments/${id}/${action}`, body: approved ? undefined : { comment } };
    case "GradeModification": {
      const step = approved && stage === "college" ? "college-approve" : action;
      return { path: `/approvals/grade-modifications/${id}/${step}`, body: approved ? undefined : { comment } };
    }
  }
}

export function isActionable(item: PendingApproval) {
  return !!reviewRequest(item, true, "");
}

export async function submitReview(item: PendingApproval, approved: boolean, comment: string) {
  const request = reviewRequest(item, approved, comment);
  if (!request) return false;
  await http.post(request.path, request.body);
  return true;
}
