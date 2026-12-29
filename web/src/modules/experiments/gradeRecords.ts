export interface GradeItem {
  id: string;
  name: string;
  weight: number;
}

export interface GradeRecord {
  id: string;
  name: string;
  studentNumber: string;
  className: string;
  participationStatus: string;
  safetyViolation: boolean;
  attemptNumber: number;
  submissionReference?: string;
  submittedAt?: string;
  isLate: boolean;
  teacherComment?: string;
  itemScores: {
    experimentGradeItemId: string;
    score?: number | null;
    comment?: string;
  }[];
}

export function itemScore(record: GradeRecord, itemId: string) {
  return record.itemScores?.find(
    (score) => score.experimentGradeItemId === itemId,
  );
}

export function previewTotal(record: GradeRecord, items: GradeItem[]): number | null {
  if (record.safetyViolation || record.participationStatus === "Absent")
    return 0;
  if (!["Completed", "Makeup"].includes(record.participationStatus))
    return null;
  let total = 0;
  for (const item of items) {
    const score: unknown = itemScore(record, item.id)?.score;
    if (score == null || score === "") return null;
    total += (Number(score) * Number(item.weight)) / 100;
  }
  return Math.round(total * 10) / 10;
}

export function experimentRecordPayload(records: GradeRecord[]) {
  return records.map((record) => ({
    id: record.id,
    participationStatus: record.participationStatus,
    safetyViolation: record.safetyViolation,
    attemptNumber: record.attemptNumber,
    submissionReference: record.submissionReference,
    submittedAt: record.submittedAt,
    isLate: record.isLate,
    teacherComment: record.teacherComment,
    itemScores: record.itemScores.map((score) => ({
      experimentGradeItemId: score.experimentGradeItemId,
      score: score.score,
      comment: score.comment,
    })),
  }));
}

export interface ExperimentGradeSheet {
  id: string;
  experimentProjectId: string;
  projectCode: string;
  projectName: string;
  arrangementMode: string;
  courseCode: string;
  courseName: string;
  courseCollegeName: string;
  termName: string;
  status: string;
  reviewComment?: string;
  contributionWeight: number;
  passScore: number;
  items: (GradeItem & { kind: string })[];
  records: GradeRecord[];
  recordTotal: number;
  canEdit: boolean;
  canReview: boolean;
  canPublish: boolean;
}
