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
