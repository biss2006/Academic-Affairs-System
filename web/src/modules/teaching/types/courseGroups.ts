export interface CourseGroup {
  id: string;
  code: string;
  name: string;
  description?: string;
  courseCount: number;
  courses: {
    courseId: string;
    courseName: string;
    recommendedSemester: number;
  }[];
}
