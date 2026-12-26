import http from "../../../api/http";
import type { GradeWeights, Transcript } from "../types/grades";

export async function loadTranscript(academicTermId?: string) {
  const { data } = await http.get<Transcript>("/grades/student/transcript", { params: { academicTermId } });
  return data;
}

export function createGradeSheet(teachingTaskId: string, weights: GradeWeights) {
  return http.post("/grades/sheets", { teachingTaskId, ...weights });
}
