interface ScoreDetail {
  id: string;
  name: string;
  weight: number;
  rawScore: number | null;
  weightedScore: number;
  explanation?: string | null;
}

interface StudentScore {
  id: string;
  batchId: string;
  batchName: string;
  academicYear: string;
  status: string | number;
  missingRequiredDimensionCount: number;
}

export interface StudentResult extends StudentScore {
  totalScore: number;
  classRank: number | null;
  majorRank: number | null;
  collegeRank: number | null;
  details: ScoreDetail[];
}

export interface LiveResult extends StudentScore {
  estimatedTotalScore: number;
  calculatedAt: string;
  scheduleNodes: { nodeType: string | number; scheduledAt: string }[];
  details: (ScoreDetail & { isLocked: boolean; lockVersion: number })[];
}
