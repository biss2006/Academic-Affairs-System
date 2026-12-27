export interface OtherExamResult {
  examName: string
  examCode: string
  examDate: string
  attemptNumber: number
  metricKind: string | number
  score?: number | null
  maxScore?: number | null
  level?: string | null
  isPassed?: boolean | null
  notes?: string | null
  publishedAt?: string
}

export interface StudentExamResults {
  best: OtherExamResult[]
  history: OtherExamResult[]
}

export function metricKindValue(kind: unknown) {
  if (typeof kind === 'string') return ({ PassFail: 1, Level: 2, Score: 3 } as Record<string, number>)[kind] ?? Number(kind)
  return Number(kind)
}
