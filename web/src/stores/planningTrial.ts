import { defineStore } from 'pinia'
import { ref, watch } from 'vue'
import { useAuthStore } from './auth'

export interface PlanCourse {
  courseId: string
  courseName: string
  moduleName: string
  type: string
  status: string
  isSuggested: boolean
  recommendedSemester: number
  substituteCourseIds?: string[]
  prerequisites: { courseName: string; isCompleted: boolean; isInProgress: boolean }[]
}
export interface PlanOverview {
  plan: { id: string; nextSemester: number }
  baseline: { creditGap: number }
  courses: PlanCourse[]
  termMap: { semester: number; academicTermId: string }[]
}

interface Draft {
  planId: string
  semester: number
  terms: { semester: number; courseIds: string[] }[]
  termIds: string[]
}

// Keep only identifiers in memory. The destination reloads the authorized plan and offerings.
export const usePlanningTrial = defineStore('planningTrial', () => {
  const auth = useAuthStore()
  const draft = ref<Draft>()
  watch(() => auth.user?.id, () => { draft.value = undefined }, { flush: 'sync' })
  return { draft }
})
