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
