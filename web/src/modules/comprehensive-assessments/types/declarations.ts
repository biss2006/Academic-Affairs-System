export interface DeclarationBatch {
  id: string;
  name: string;
  status: string | number;
  scheduleNodes?: { nodeType: string | number; scheduledAt?: string }[];
  rules: { id: string; category: string; level: string; score: number }[];
}

export interface StudentDeclaration {
  id: string;
  comprehensiveAssessmentBatchId: string;
  comprehensiveAssessmentRuleId: string;
  title: string;
  occurredOn: string;
  evidenceDescription?: string | null;
  evidenceUrl?: string | null;
  category: string;
  level: string;
  claimedScore: number;
  status: string | number;
  collegeComment?: string | null;
  counselorComment?: string | null;
}
