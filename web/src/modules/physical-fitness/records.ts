export type EnumValue = number | string | null | undefined;
export type Item = {
  itemCode: EnumValue;
  value: number;
  unit: string;
  score?: number;
  bonusScore: number;
  weight: number;
  weightedScore?: number;
};
export type RecordRow = {
  id: string;
  studentNumber: string;
  name: string;
  gender: EnumValue;
  collegeName: string;
  className: string;
  gradeLevel: number;
  status: EnumValue;
  specialReason?: string;
  standardScore?: number;
  bonusScore?: number;
  totalScore?: number;
  grade?: EnumValue;
  notes?: string;
  items: Item[];
};

const enumMaps = {
  batch: { Draft: 1, Published: 2 },
  status: { Normal: 1, Missing: 2, Deferred: 3, Exempt: 4 },
  grade: { Fail: 1, Pass: 2, Good: 3, Excellent: 4 },
  item: {
    Height: 1,
    Weight: 2,
    Bmi: 3,
    VitalCapacity: 4,
    Sprint50M: 5,
    SitAndReach: 6,
    StandingLongJump: 7,
    Strength: 8,
    EnduranceRun: 9,
  },
  gender: { Unknown: 0, Male: 1, Female: 2 },
} as const;

function enumCode(value: EnumValue, map: Record<string, number>) {
  if (typeof value === "number") return Number.isFinite(value) ? value : 0;
  if (typeof value !== "string") return 0;
  const normalized = value.trim();
  const mapped = map[normalized];
  if (mapped != null) return mapped;
  const numeric = Number(normalized);
  return Number.isFinite(numeric) ? numeric : 0;
}
export function batchCode(value: EnumValue) {
  return enumCode(value, enumMaps.batch);
}
export function statusCode(value: EnumValue) {
  return enumCode(value, enumMaps.status);
}
export function gradeCode(value: EnumValue) {
  return enumCode(value, enumMaps.grade);
}
export function itemCode(value: EnumValue) {
  return enumCode(value, enumMaps.item);
}
export function genderCode(value: EnumValue) {
  return enumCode(value, enumMaps.gender);
}
export function itemValue(row: { items?: Item[] }, code: number) {
  return row.items?.find((item) => itemCode(item.itemCode) === code)?.value;
}

type Distribution = { status?: EnumValue; grade?: EnumValue; count: number };
export type BatchSummary = {
  totalCount: number;
  scoredCount: number;
  averageScore?: number;
  highestScore?: number;
  passCount: number;
  passRate?: number;
  statusDistribution: Distribution[];
  gradeDistribution: Distribution[];
};

export function scoreText(value: number | undefined) {
  return value == null ? "—" : Number(value).toFixed(1);
}

export function specialRecordCount(summary?: BatchSummary) {
  return (summary?.statusDistribution ?? [])
    .filter((item) => statusCode(item.status) !== 1)
    .reduce((sum, item) => sum + item.count, 0);
}
