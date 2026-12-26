import http from "../../../api/http";
import type { ResultFilters, ResultMode, ResultOptions, ResultRow } from "../types/results";

export const pageSize = 30;
const batchPath = (id: string) => `/comprehensive-assessments/batches/${id}`;

export async function fetchOptions(id: string, signal: AbortSignal) {
  return (await http.get<ResultOptions>(`${batchPath(id)}/result-filter-options`, { signal })).data;
}

export async function fetchResults(id: string, mode: ResultMode, page: number, filters: ResultFilters, signal: AbortSignal) {
  const path = mode === "live" ? "live-results" : "results";
  return (await http.get<{ items: ResultRow[]; total: number }>(`${batchPath(id)}/${path}`, {
    params: { ...filters, page, pageSize }, signal,
  })).data;
}

export function exportUrl(id: string, mode: ResultMode) {
  return batchPath(id) + (mode === "live" ? "/live-results/export.xlsx" : "/export.xlsx");
}
