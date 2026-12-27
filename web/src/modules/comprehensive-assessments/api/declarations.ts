import http from "../../../api/http";

interface EvidenceDraft {
  batchId: string;
  ruleId: string;
  title: string;
  occurredOn: string;
  evidenceDescription: string;
  evidenceUrl: string;
}

export function saveDeclaration(id: string, draft: EvidenceDraft, files: File[]) {
  const body = new FormData();
  for (const field of ["batchId", "ruleId", "title", "occurredOn", "evidenceDescription", "evidenceUrl"] as const) {
    body.append(field, draft[field]);
  }
  for (const file of files) body.append("files", file);
  const config = { timeout: 120_000 };
  return id
    ? http.put(`/comprehensive-assessments/declarations/${id}/with-attachments`, body, config)
    : http.post("/comprehensive-assessments/declarations-with-attachments", body, config);
}
