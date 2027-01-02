import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'
import { usePlanningTrial, type PlanOverview } from '../../../stores/planningTrial'
import { usePluginStore } from '../../../stores/plugins'
import { schedulesOverlap } from '../scheduleConflict'
import type { StudentSelectionProps } from './useStudentSelection'
import type { StudentOffering } from '../types/student'

export function usePlanTrial(props: Readonly<StudentSelectionProps>) {
  const { t } = useI18n()
  const store = usePlanningTrial()
  const plugins = usePluginStore()
  const enabled = computed(() => plugins.isEnabled('mingxu.graduation'))
  const active = ref(props.importPlan)
  const retry = ref(0)
  const busy = ref(false)
  const error = ref('')
  const overview = ref<PlanOverview>()
  const choices = ref<Record<string, string>>({})
  const onlyPlan = ref(true)
  watch([active, enabled, retry], async (_, __, cleanup) => {
    overview.value = undefined
    error.value = ''
    busy.value = false
    if (!active.value || !enabled.value) return
    const controller = new AbortController()
    cleanup(() => controller.abort())
    busy.value = true
    try {
      const { data } = await http.get<PlanOverview>('/student/academic-planning', { signal: controller.signal })
      if (!controller.signal.aborted) overview.value = data
    } catch (cause) {
      if (!controller.signal.aborted) error.value = apiErrorMessage(cause)
    } finally {
      if (!controller.signal.aborted) busy.value = false
    }
  }, { immediate: true })

  const semester = computed(() => overview.value?.termMap?.find(x =>
    x.academicTermId === props.selectedRound.academicTermId)?.semester)
  const imported = computed(() => {
    const draft = store.draft
    if (!props.importPlan || !draft || draft.planId !== overview.value?.plan.id ||
        draft.semester !== semester.value) return undefined
    return draft.terms.find(x => x.semester === draft.semester)?.courseIds
  })
  const rows = computed(() => {
    const plan = overview.value
    const term = semester.value
    if (!plan || !term || (props.importPlan && !imported.value)) return []
    const selected = new Set([...props.otherRoundClasses, ...props.offerings.filter(o =>
      o.enrollmentStatus === 'Enrolled')].map(o => o.courseId))
    const byCourse = new Map<string, StudentOffering[]>()
    for (const option of props.offerings) {
      const list = byCourse.get(option.courseId) ?? []
      list.push(option)
      byCourse.set(option.courseId, list)
    }
    return plan.courses.flatMap(course => {
      const direct = byCourse.get(course.courseId) ?? []
      const retake = direct.some(item => item.isRetake)
      const required = course.type === 'Required' && course.recommendedSemester <= term
      const suggested = course.isSuggested && term === plan.plan.nextSemester
      if (imported.value ? !imported.value.includes(course.courseId)
        : ['Completed', 'Retaking', 'InProgress'].includes(course.status) || !(required || suggested || retake)) return []
      const alternatives = (course.substituteCourseIds ?? []).flatMap(id => byCourse.get(id) ?? [])
      const options = [...direct, ...alternatives]
      const enrolled = selected.has(course.courseId)
      const choice = choices.value[course.courseId]
      const pick = enrolled || course.status === 'Completed' ? undefined
        : choice === undefined && direct.length === 1 ? direct[0] : options.find(x => x.id === choice)
      const missing = course.prerequisites.filter(p => !p.isCompleted && !p.isInProgress).map(p => p.courseName)
      return [{ course, options, pick, enrolled, missing, retake, required, suggested }]
    }).sort((a, b) => Number(b.retake) - Number(a.retake) || Number(b.required) - Number(a.required))
  })
  const missingDraft = computed(() => {
    const requested = imported.value
    if (!requested) return 0
    const known = new Set(rows.value.map(row => row.course.courseId))
    return requested.filter(id => !known.has(id)).length
  })
  const allowedIds = computed(() => new Set(rows.value.flatMap(row => row.options.map(o => o.id))))
  const trial = computed(() => {
    const chosen = new Map<string, StudentOffering>()
    for (const { pick } of rows.value) {
      if (pick && pick.enrollmentStatus !== 'Enrolled') chosen.set(pick.id, pick)
    }
    return [...chosen.values()]
  })
  function conflicts(item: StudentOffering) {
    return trial.value.filter(other => other.id !== item.id && (other.courseId === item.courseId ||
      item.schedules.some(a => other.schedules.some(b => schedulesOverlap(a, b))))).map(o => o.taskNumber)
  }
  const credits = computed(() => trial.value.reduce((sum, o) => sum + Number(o.credits), props.selectedCredits))
  const exceeds = computed(() => credits.value > props.selectedRound.maxCredits ||
    Boolean(props.selectedRound.maxCourseCount && trial.value.length + props.selectedCount > props.selectedRound.maxCourseCount))
  const summary = computed(() => t('planTrial.summary', { count: trial.value.length, credits: credits.value,
    gap: overview.value?.baseline.creditGap ?? 0 }))
  return { semester, missingDraft, active, busy, enabled, error, retry, rows, choices, trial, onlyPlan, conflicts, summary, exceeds,
    matches: (id: string) => !onlyPlan.value || !rows.value.length || allowedIds.value.has(id) }
}
