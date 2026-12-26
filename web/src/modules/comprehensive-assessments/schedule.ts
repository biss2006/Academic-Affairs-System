export interface AssessmentSchedule {
  id: string;
  name: string;
  scheduleNodes?: { nodeType: string | number; status: string | number; scheduledAt?: string }[];
  dimensionLocks?: {
    comprehensiveAssessmentDimensionId: string;
    status: string | number;
    plannedLockAt?: string | null;
  }[];
}

export const enumCode = (v: unknown, map: Record<string, number>) =>
  typeof v === "number" ? v : (map[String(v)] ?? 0);

export const scheduleNodeFields = [
  [1, "planPublishAt"],
  [4, "declarationOpenAt"],
  [5, "declarationCloseAt"],
  [6, "counselorDeadlineAt"],
  [7, "collegeDeadlineAt"],
  [8, "overallFreezeAt"],
  [9, "publicityStartAt"],
  [10, "publicityEndAt"],
  [11, "finalPublishAt"],
] as const;

export const scheduleType = (v: unknown) =>
  enumCode(v, {
    PlanPublish: 1,
    DataStart: 2,
    DataEnd: 3,
    DeclarationOpen: 4,
    DeclarationClose: 5,
    CounselorReviewDeadline: 6,
    CollegeReviewDeadline: 7,
    OverallFreeze: 8,
    PublicityStart: 9,
    PublicityEnd: 10,
    FinalPublish: 11,
    Archive: 12,
  });
export const lockStatus = (v: unknown) =>
  enumCode(v, { Live: 1, Locking: 2, Locked: 3, Failed: 4 });

export const allDimensionsLocked = (batch?: AssessmentSchedule) =>
  !!batch?.dimensionLocks?.length &&
  batch.dimensionLocks.every((x) => lockStatus(x.status) === 3);

type ScheduleForm = Record<(typeof scheduleNodeFields)[number][1], string>;

export function orderedSchedule(form: ScheduleForm) {
  const nodes = scheduleNodeFields
    .filter(([, field]) => form[field])
    .map(([nodeType, field]) => ({
      nodeType,
      scheduledAt: form[field],
      executionMode: 1,
    }));
  return nodes.some((node, index) =>
    index > 0 && new Date(node.scheduledAt) < new Date(nodes[index - 1].scheduledAt),
  ) ? null : nodes;
}
