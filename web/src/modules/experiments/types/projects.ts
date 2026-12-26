export interface LabProject {
  id: string;
  name: string;
  code: string;
  teachingTaskId: string;
  scheduleEntryId?: string | null;
  arrangementMode: string;
  description?: string | null;
  requirements?: string | null;
  startDate: string;
  endDate: string;
  selectionStartsAt?: string | null;
  selectionEndsAt?: string | null;
}

interface Course {
  courseCode: string;
  courseName: string;
}
export interface LabTask extends Course {
  id: string;
  academicTermId: string;
  courseId: string;
  termName: string;
  taskNumber: string;
  classNames: string[];
  name: string;
  termStartDate: string;
  termEndDate: string;
}
export interface LabEntry extends Course {
  id: string;
  teachingTaskId: string;
  taskNumber: string;
  classNames: string[];
  dayOfWeek: number;
  startPeriod: number;
  periodCount: number;
  campusName: string;
  buildingName: string;
  classroomName: string;
}
export interface ProjectOptions {
  tasks: LabTask[];
  colleges: { collegeId: string; collegeName: string }[];
  scheduleEntries: LabEntry[];
  tasksTruncated: boolean;
  scheduleEntriesTruncated: boolean;
}
