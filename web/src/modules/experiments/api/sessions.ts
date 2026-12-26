import http from "../../../api/http";
import type { BatchSession, StudentRow } from "../types/sessions";

export function listParticipants(sessionId: string) {
  return http.get<(StudentRow & { participationType: string })[]>(`/experiments/sessions/${sessionId}/participants`);
}

export function eligibleStudents(sessionId: string, keyword: string, page: number, pageSize: number) {
  return http.get<{ items: StudentRow[]; total: number }>(`/experiments/sessions/${sessionId}/eligible-students`, {
    params: { keyword: keyword || undefined, page, pageSize },
  });
}

export function bookForStudents(sessionId: string, studentIds: string[]) {
  return http.post<{ bookedCount: number }>(`/experiments/sessions/${sessionId}/proxy-bookings/batch`, { studentIds });
}

export function scheduleSessions(items: BatchSession[]) {
  return http.post("/experiments/sessions/batch", { items });
}
