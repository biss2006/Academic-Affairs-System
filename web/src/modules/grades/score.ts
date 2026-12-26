export function scoreClass(score: number | null) {
  if (score == null) return "pending";
  if (score < 60) return "failed";
  if (score >= 90) return "excellent";
  return "";
}
