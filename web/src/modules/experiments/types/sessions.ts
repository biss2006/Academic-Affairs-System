export interface SessionTime {
  sessionDate: string;
  startPeriod: number;
  periodCount: number;
}

export interface SessionProject {
  id: string;
  academicTermId: string;
  courseCode: string;
  taskNumber: string;
  name: string;
  classNames: string[];
  startDate: string;
  arrangementMode: string;
  status: string;
}

export interface BatchSession {
  rowKey: string;
  projectId: string;
  classroomId: string;
  sessionDate: string;
  startPeriod?: number;
  periodCount: number;
  capacity: number;
  notes: string;
  instructorTeacherIds: string[];
}

export interface StudentRow {
  studentId: string;
  studentNumber: string;
  name: string;
  className: string;
}

export interface LabSession extends SessionTime {
  id: string;
  campusName: string;
  buildingName: string;
  classroomName: string;
  capacity: number;
  reservedCount: number;
  remainingCount: number;
  instructorNames: string[];
}

export interface StudentProject extends SessionProject {
  code: string;
  endDate: string;
  description?: string;
  requirements?: string;
  teacherNames: string[];
  teachingTaskStatus: string;
  sessions: LabSession[];
  myBooking?: { id: string; experimentSessionId: string } | null;
  scheduleEntry?: {
    projectWeek?: number;
    startWeek: number;
    endWeek: number;
    dayOfWeek: number;
    startPeriod: number;
    periodCount: number;
    campusName: string;
    buildingName: string;
    classroomName: string;
  } | null;
}
