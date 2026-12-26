export interface TranscriptCourse {
  id: string
  gradeSheetId: string
  termName: string
  taskNumber: string
  courseCode: string
  courseName: string
  credits: number
  regularScore: number | null
  regularWeight: number
  itemScores: { name: string; weight: number; score: number | null }[]
  finalScore: number | null
  finalWeight: number
  totalScore: number | null
  gradePoint: number | null
  evaluationMethod: string
  result: string | null
  isPassed: boolean | null
  examStatus: string
}

export interface Transcript {
  student: { id: string; studentNumber: string; name: string; className: string; majorName: string } | null
  records: TranscriptCourse[]
}

export interface GradeWeights {
  regularWeight: number
  finalWeight: number
  items: { name: string; weight: number }[]
}
