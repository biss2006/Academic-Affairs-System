import type { CourseSchedule } from "../scheduleConflict";

export interface StudentSchedule extends CourseSchedule {
  classroomName: string;
}

export interface OtherRoundClass {
  courseId: string;
  courseName: string;
  taskNumber: string;
  schedules: StudentSchedule[];
}

export interface StudentOffering extends OtherRoundClass {
  id: string;
  courseCode: string;
  credits: number;
  teacherNames: string[];
  enrollmentStatus: string;
  capacity: number;
  enrolledCount: number;
  isRetake: boolean;
  isFlexible: boolean;
  waitlistPosition?: number;
  waitlistedCount: number;
}

export interface PreviewEntry extends StudentSchedule {
  courseName: string;
  taskNumber: string;
  isPreview: boolean;
  hasConflict: boolean;
  tone: number;
}

export interface PreviewGroup {
  key: string;
  dayOfWeek: number;
  startPeriod: number;
  endPeriod: number;
  periodCount: number;
  entries: PreviewEntry[];
}
