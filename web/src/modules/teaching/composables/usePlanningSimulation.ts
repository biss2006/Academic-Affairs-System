import { onBeforeUnmount, ref, watch, type Ref } from 'vue'
import http, { apiErrorMessage } from '../../../api/http'

export interface PlanningTerm {
  semester: number
  label: string
  isBeyondStandard: boolean
  courseIds: string[]
}

interface Simulation {
  projected: {
    earnedCredits: number
    planCompletedCredits: number
    creditGap: number
    completionRate: number
    requirementCount: number
    passedRequirementCount: number
    missingRequirements: string[]
    graduationConclusion: string
    estimatedGraduationTerm: string
    isBeyondStandard: boolean
  }
  termSummaries: { semester: number; credits: number }[]
  conflicts: { courseId: string; prerequisiteCourseId: string; message: string; type: string }[]
  warnings: { type: string; message: string }[]
}

export function usePlanningSimulation(terms: Ref<PlanningTerm[]>, initialized: Ref<boolean>) {
  const simulation = ref<Simulation>()
  const simulationLoading = ref(false)
  let simulationRequest = 0
  let simulationTimer: ReturnType<typeof setTimeout> | undefined
  async function simulate() {
    const request = ++simulationRequest
    simulationLoading.value = true
    try {
      const { data } = await http.post<Simulation>('/student/academic-planning/simulate', {
        terms: terms.value.map((term) => ({
          semester: term.semester,
          courseIds: term.courseIds,
        })),
      })
      if (request === simulationRequest) simulation.value = data
    } catch (error) {
      if (request === simulationRequest) ElMessage.error(apiErrorMessage(error))
    } finally {
      if (request === simulationRequest) simulationLoading.value = false
    }
  }

  function scheduleSimulation() {
    if (!initialized.value) return
    ++simulationRequest
    if (simulationTimer) clearTimeout(simulationTimer)
    simulationTimer = setTimeout(simulate, 180)
  }

  function cancelSimulation() {
    ++simulationRequest
    if (simulationTimer) clearTimeout(simulationTimer)
    simulationLoading.value = false
  }

  watch(terms, scheduleSimulation, { deep: true })
  onBeforeUnmount(cancelSimulation)
  return { simulation, simulationLoading, simulate, cancelSimulation }
}
