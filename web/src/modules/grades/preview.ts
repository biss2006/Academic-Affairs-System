import type { EntryRecord, EntrySheet } from "./types/register";

/** Client-side preview calculation — mirrors backend GradeCalculator.CalculateTotal */
export function previewTotal(detail: EntrySheet, record: EntryRecord): number | null {
  if (!["Normal", "Deferred"].includes(record.examStatus)) return null;

  const { regularWeight, finalWeight, items } = detail;
  const itemWeightById: Record<string, number> = {};
  for (const item of items ?? []) itemWeightById[item.id] = item.weight;

  // Check required scores are present
  if (
    regularWeight > 0 &&
    (record.regularScore == null || record.regularScore === "")
  )
    return null;
  if (
    finalWeight > 0 &&
    (record.finalScore == null || record.finalScore === "")
  )
    return null;
  for (const itemScore of record.itemScores ?? []) {
    const weight = itemWeightById[itemScore.gradeItemId];
    if (weight > 0 && (itemScore.score == null || itemScore.score === ""))
      return null;
  }

  let total = ((Number(record.regularScore) || 0) * regularWeight) / 100;
  for (const itemScore of record.itemScores ?? []) {
    const weight = itemWeightById[itemScore.gradeItemId] || 0;
    total += ((Number(itemScore.score) || 0) * weight) / 100;
  }
  total += ((Number(record.finalScore) || 0) * finalWeight) / 100;
  return Math.round(total * 10) / 10;
}
