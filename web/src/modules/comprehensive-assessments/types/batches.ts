import type { DeclarationBatch } from "./declarations";
import type { AssessmentSchedule } from "../schedule";

export interface AssessmentBatch extends AssessmentSchedule {
  rules: DeclarationBatch["rules"];
  status: string | number;
  academicYear: string;
  schemeVersion: number;
  schemeName: string;
  collegeName?: string;
  resultCount: number;
  declarationCount: number;
  pendingDeclarationCount: number;
  pendingAppealCount: number;
  acceptedAppealCount: number;
  planPublishedAt?: string | null;
  calculatedAt?: string | null;
  liveCalculatedAt?: string | null;
  publishedAt?: string | null;
  publicityStartsAt?: string | null;
  calculationStatus: string | number;
  liveCalculationStatus: string | number;
  calculationError?: string;
  liveCalculationError?: string;
  scheduleNodes?: (NonNullable<AssessmentSchedule["scheduleNodes"]>[number] & {
    id: string;
    scheduledAt: string;
  })[];
  dimensionLocks?: (NonNullable<AssessmentSchedule["dimensionLocks"]>[number] & {
    id: string;
    dimensionName: string;
    lockedAt?: string;
    version: number;
    studentCount: number;
  })[];
}
