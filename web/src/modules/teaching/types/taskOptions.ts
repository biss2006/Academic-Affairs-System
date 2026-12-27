import type { AcademicTermLike } from "../../../utils/academicTerms";

export interface TaskCourse {
  id: string;
  name: string;
  code: string;
  nature: string;
  collegeId: string;
  totalHours: number;
  practiceHours: number;
}

export interface ClassOptions {
  availableClasses: {
    id: string;
    code: string;
    name: string;
    grade: number;
    majorId: string;
    majorName: string;
  }[];
  majors: {
    id: string;
    name: string;
    code: string;
    collegeId: string;
    collegeName: string;
    isEnabled: boolean;
  }[];
}

export interface TaskOptions extends ClassOptions {
  terms: AcademicTermLike[];
  courseColleges: { id: string; name: string }[];
  courses: TaskCourse[];
}
