import type { EntrySheet } from "./register";
import type { useGradeReview } from "../composables/useGradeReview";
import type { useGradeRegister } from "../composables/useGradeRegister";

export type GradeReview = ReturnType<typeof useGradeReview>;
export type RegisterAction = ReturnType<typeof useGradeRegister>["withGradeRegister"];

export interface OperationalSheet extends EntrySheet {
  courseCode: string;
  taskNumber: string;
  status: string;
  needsCollegeReview?: string;
  canReview: boolean;
  canPublish: boolean;
  canReviewBatches: boolean;
  canPublishBatches: boolean;
  submissionBatches?: {
    id: string;
    status: string;
    studentCount: number;
    students: { name: string }[];
    reviewComment?: string;
  }[];
}
