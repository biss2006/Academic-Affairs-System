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

export type HistoryMetric = "average" | "passRate" | "excellentRate";

export interface ClassReport {
  courseId: string;
  courseName: string;
  courseCode: string;
  taskName: string;
  taskNumber: string;
  termName: string;
  isRefreshing?: boolean;
  universityDelta?: {
    averageScoreDifference: number;
    passRateDifference: number;
    universityAverageScore: number;
    universityPassRate: number;
  };
  summary: {
    studentCount: number;
    averageScore: number;
    medianScore: number;
    standardDeviation: number;
    highestScore: number;
    lowestScore: number;
    passRate: number;
    passedCount: number;
    excellentRate: number;
    excellentCount: number;
    calculatedAt: string;
    scoreBands: { label: string; studentCount: number }[];
  };
  peerTeachingClasses?: {
    taskNumber: string; teacherNames: string; isSelected: boolean; averageScore: number; passRate: number;
  }[];
  scopeBenchmarks?: {
    scope: string; name: string; studentCount: number; highestScore: number;
    lowestScore: number; averageScore: number; passRate: number;
  }[];
  history?: {
    termName: string;
    courseAverageScore: number;
    coursePassRate: number;
    courseExcellentRate: number;
    instructor?: { averageScore: number; passRate: number; excellentRate: number };
  }[];
}
