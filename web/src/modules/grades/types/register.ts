type Score = number | string | null;

export interface GradeRecord {
  id: string;
  regularScore: Score;
  finalScore: Score;
  itemScores?: { gradeItemId: string; score: Score }[];
  examStatus: string;
  result: string | null;
  notes: string | null;
}

export interface GradeRegister {
  id: string;
  canEdit: boolean;
  records: GradeRecord[];
}
