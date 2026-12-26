export interface AssessmentScheme {
  id: string;
  name: string;
  version: number;
  status: string | number;
  rankingScope: string | number;
  publicityDays: number;
  notes: string | null;
  collegeName: string | null;
  dimensions: {
    id: string;
    code: string;
    name: string;
    sourceType: string | number;
    weight: number;
    maxScore: number;
    isRequired: boolean;
  }[];
  rules: {
    comprehensiveAssessmentDimensionId: string;
    category: string;
    level: string;
    score: number;
    categoryCap: number | null;
  }[];
}

export interface PendingDeclaration {
  id: string;
  status: string | number;
  studentNumber: string;
  name: string;
  className: string;
  title: string;
  category: string;
  level: string;
  claimedScore: number;
  dimensionMaxScore: number;
  evidenceDescription?: string;
  evidenceUrl?: string;
}

export interface AssessmentAppeal {
  id: string;
  status: string | number;
  studentNumber: string;
  name: string;
  className: string;
  dimensionName?: string | null;
  reason: string;
  reviewComment?: string | null;
}
