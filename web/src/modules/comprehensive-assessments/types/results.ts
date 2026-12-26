export type ResultMode = "live" | "final";
export interface ResultBatch { id: string; name: string }
export interface ResultOptions {
  grades: number[];
  colleges: { collegeId: string; name: string }[];
  majors: { id: string; name: string; collegeId: string }[];
  classes: { id: string; name: string; grade: number; majorId: string }[];
}
export interface ResultFilters {
  keyword?: string;
  grade?: number;
  collegeId?: string;
  majorId?: string;
  classId?: string;
}
export interface ResultRow {
  studentNumber: string;
  name: string;
  className: string;
  missingRequiredDimensionCount: number;
  totalScore?: number;
  estimatedTotalScore?: number;
  classRank?: number;
  majorRank?: number;
  collegeRank?: number;
  calculatedAt?: string;
  details?: {
    id: string;
    name: string;
    explanation: string;
    rawScore: number | null;
    weight: number;
    weightedScore: number;
    isLocked: boolean;
    lockVersion: number;
  }[];
}
