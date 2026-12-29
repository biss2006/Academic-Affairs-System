import type { DashboardGreeting } from './dashboard'

export interface TimetableSlot {
  periodNumber: number
  startsAt: string
  endsAt: string
}

export interface TimetableEntry {
  id: string
  courseCode: string
  courseName: string
  teacherNames: string[]
  classroomName: string
  buildingName?: string
  campusName?: string
  dayOfWeek: number
  startPeriod: number
  periodCount: number
  startWeek: number
  endWeek: number
  weekPattern: 'All' | 'Odd' | 'Even'
}

export interface TimetableData {
  term: {
    name: string
    startDate: string
    endDate: string
  }
  slots: TimetableSlot[]
  entries: TimetableEntry[]
}

export interface NotificationItem {
  id: string
  title: string
  content: string
  category: string
  isRead: boolean
  linkUrl?: string
  senderName: string
  createdAt: string
}

export interface ExamItem {
  id: string
  examDate: string
  startsAt: string
  endsAt: string
  courseCode: string
  courseName: string
  buildingName?: string
  classroomName?: string
}

export interface GradeItem {
  id: string
  termName: string
  courseCode: string
  courseName: string
  totalScore?: number
  gradePoint?: number
  examStatus: string
  publishedAt?: string
}

export interface WarningItem {
  id: string
  type: number
  status: number
  detail: string
  createdAt: string
}

export type StudentGreeting = Omit<DashboardGreeting, 'role'>
export interface GraduationProgress {
  baseline?: { planCompletedCredits?: number; creditGap?: number }
}
