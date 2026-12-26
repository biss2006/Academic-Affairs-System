type Score = number | string | null;

export interface GradeRecord {
  id: string;
  regularScore: Score;
  finalScore: Score;
  itemScores?: { gradeItemId: string; score: number | "" | null | undefined }[];
  examStatus: string;
  result: string | null;
  notes: string | null;
}

export interface GradeRegister {
  id: string;
  canEdit: boolean;
  records: GradeRecord[];
}

export interface EntryRecord extends GradeRecord {
  name: string;
  studentNumber: string;
  className: string;
  totalScore: number | null;
  isPassed: boolean | null;
  publishedAt?: string | null;
  scoreSubmissions?: {
    componentType: string;
    gradeItemId: string;
    gradeSubmissionBatchId?: string | null;
  }[];
}

export interface EntrySheet extends GradeRegister {
  records: EntryRecord[];
  items: { id: string; name: string; weight: number; sourceType: string }[];
  evaluationMethod: string;
  regularWeight: number;
  finalWeight: number;
  rosterTotal?: number;
  recordTotal: number;
}
