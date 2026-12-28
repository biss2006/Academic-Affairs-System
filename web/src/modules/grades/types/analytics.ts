export interface TeachingClassItem {
  gradeSheetId: string;
  teachingTaskId: string;
  taskNumber: string;
  taskName: string;
  courseCode: string;
  courseName: string;
  termName: string;
  academicTermId: string;
  teacherNames: string[];
  classNames: string[];
  studentCount: number;
  averageScore: number;
  passRate: number;
  excellentRate: number;
  calculatedAt: string;
}

export interface CourseOverviewItem {
  courseId: string;
  courseCode: string;
  courseName: string;
  collegeId: string;
  collegeName: string;
  termCount: number;
  teachingClassCount: number;
  studentCount: number;
  passedCount: number;
  excellentCount: number;
  highestScore: number;
  averageScore: number;
  lowestScore: number;
  passRate: number;
  excellentRate: number;
  calculatedAt: string;
}

interface CourseStatistics {
  studentCount: number;
  averageScore: number;
  passRate: number;
}

export interface CourseReport {
  summary: CourseOverviewItem;
  distribution: { label: string; studentCount: number }[];
  terms: (CourseStatistics & { termName: string })[];
  studentOrigins: (CourseStatistics & { collegeName: string })[];
  teachingClasses: (CourseStatistics & {
    termName: string;
    taskNumber: string;
    teacherNames: string;
    medianScore: number;
    standardDeviation: number;
    excellentRate: number;
  })[];
}
