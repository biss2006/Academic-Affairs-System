export interface GradeTask {
  id: string;
  courseCode: string;
  courseName: string;
  taskNumber: string;
  teacherNames: string[];
  classNames: string[];
  gradeEvaluationMethod?: string;
  sheet?: {
    id: string;
    status: string;
    isArchived: boolean;
    completedCount: number;
    passedCount: number;
    pendingBatchCount: number;
    approvedBatchCount: number;
    partialPublishedStudentCount: number;
  } | null;
}

export interface TaskFilters {
  termId?: string;
  status?: string;
  archiveFilter?: boolean;
  taskKeyword: string;
  teacherKeyword: string;
  classKeyword: string;
}
