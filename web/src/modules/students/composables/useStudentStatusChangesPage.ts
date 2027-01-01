import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'
import { useAuthStore } from '../../../stores/auth'
import { useStatusReview } from '../composables/useStatusReview'

export function useStudentStatusChangesPage() {
  const { stepClass, stateTagType, canReview, canReviewReceivingCollege } = useStatusReview()

  const auth = useAuthStore()
  const { locale, t } = useI18n()
  const isStudent = computed(() => auth.user?.roles.includes('Student') ?? false)
  const canApplyForStudent = computed(() => (auth.user?.roles ?? []).some(role => ['Counselor', 'CollegeAdmin', 'AcademicAdmin', 'SuperAdmin'].includes(role)))
  const canCorrect = computed(() => auth.user?.effectiveDataScope === 'All' && (auth.user.roles ?? []).some(role => ['AcademicAdmin', 'SuperAdmin'].includes(role)))
  const changes = ref<any[]>([])
  const options = ref<any | null>(null)
  const proxyOptions = ref<any | null>(null)
  const formOptions = computed(() => proxyApply.value ? proxyOptions.value : options.value)
  const proxyApply = ref(false)
  const proxyStudentId = ref('')
  const studentSearch = ref<any[]>([])
  const studentSearchLoading = ref(false)
  let studentSearchVersion = 0
  const correctionDialog = ref(false)
  const correctionStudentId = ref('')
  const correctionOptions = ref<any | null>(null)
  const correctionForm = reactive({ targetStatus: '', targetClassId: '', reason: '' })
  const dischargeDialog = ref(false)
  const dischargeForProxy = ref(false)
  const dischargeReports = ref<any[]>([])
  const dischargeDeadlines = ref<any[]>([])
  const dischargeForm = reactive({ dischargeDate: '', notes: '' })
  const loading = ref(false)
  const applyDialog = ref(false)
  const reviewDialog = ref(false)
  const selected = ref<any | null>(null)
  const reviewApproved = ref(true)
  const receivingReview = ref(false)
  const applyForm = reactive({ type: '', reason: '', affectedTermId: '', targetClassId: '', serviceStartDate: '', dischargeDate: '' })
  const terms = ref<any[]>([])
  const classes = ref<any[]>([])
  const courseImpact = ref<any[]>([])
  const impactLoading = ref(false)
  const impactError = ref(false)
  const acknowledgeDraftArchive = ref(false)
  const archiveDialog = ref(false)
  const archivedGrades = ref<any[]>([])
  const experimentEffectsDialog = ref(false)
  const experimentEffects = ref<any[]>([])
  const experimentFollowUps = ref<any[]>([])
  const experimentChange = ref<any | null>(null)
  const canCancelExperiment = computed(() => (auth.user?.roles ?? []).some(role => ['CollegeAdmin', 'AcademicAdmin', 'SuperAdmin'].includes(role)))
  const reviewForm = reactive({ comment: '' })
  const page = ref(1)
  const total = ref(0)
  const actionableTotal = ref(0)
  const finishedTotal = ref(0)
  const pageSize = 20
  watch(() => applyForm.type, type => {
    applyForm.targetClassId = ['Demotion', 'ClassTransfer', 'MajorTransfer'].includes(type) ? '' : (formOptions.value?.currentClassId ?? '')
  })
  const targetClasses = computed(() => classes.value.filter(item => {
    if (!item.isEnabled) return false
    if (applyForm.type === 'MajorTransfer') return item.majorId !== formOptions.value?.majorId
    if (item.majorId !== formOptions.value?.majorId) return false
    if (applyForm.type === 'Demotion') return item.grade > formOptions.value?.currentGrade
    if (applyForm.type === 'ClassTransfer') return item.grade === formOptions.value?.currentGrade && item.id !== formOptions.value?.currentClassId
    return true
  }))

  const typeLabel = (value: string) => t(`statusChanges.types.${value}`)
  const statusLabel = (value: string) => t(`statusChanges.statuses.${value}`)
  const stateLabel = (value: string) => t(`statusChanges.states.${value}`)
  const passedLabel = (value: boolean | null) => value == null ? '—' : t(value ? 'studentCurriculum.pass' : 'studentCurriculum.fail')
  const resultLabel = (value: string | null) => value === 'Pass' ? t('studentCurriculum.pass') : value === 'Fail' ? t('studentCurriculum.fail') : value ?? '—'
  const steps = computed(() => ['Submitted', 'CounselorApproved', 'CollegeApproved'].map(state => ({ state, label: t(`statusChanges.steps.${state}`) })))
  function dateText(value?: string) {
    if (!value) return '—'
    return new Intl.DateTimeFormat(locale.value, {
      year: 'numeric', month: '2-digit', day: '2-digit',
      hour: '2-digit', minute: '2-digit', hour12: false,
    }).format(new Date(value))
  }
  async function load(resetPage = false) {
    if (resetPage) page.value = 1
    loading.value = true
    try {
      const requests = [http.get('/student-status-changes', {
        params: { page: page.value, pageSize },
      })]
      if (isStudent.value) requests.push(http.get('/student-status-changes/options'))
      const [changeResponse, optionResponse] = await Promise.all(requests)
      changes.value = changeResponse.data.items
      total.value = changeResponse.data.total
      actionableTotal.value = changeResponse.data.actionableTotal
      finishedTotal.value = changeResponse.data.finishedTotal
      if (optionResponse) options.value = optionResponse.data
      if (canApplyForStudent.value) await loadDischargeDeadlines()
      if (changes.value.length === 0 && page.value > 1) {
        page.value--
        await load()
      }
    } catch (error) {
      ElMessage.error(apiErrorMessage(error))
    } finally {
      loading.value = false
    }
  }
  async function loadDischargeDeadlines() {
    try { dischargeDeadlines.value = (await http.get('/student-status-changes/discharge-deadlines')).data }
    catch (error) { ElMessage.error(apiErrorMessage(error)) }
  }
  function openApply(proxy = false) {
    proxyApply.value = proxy
    proxyStudentId.value = ''
    proxyOptions.value = null
    studentSearch.value = []
    applyForm.type = formOptions.value?.types?.[0] ?? ''
    applyForm.reason = ''
    applyForm.affectedTermId = terms.value.find(x => x.isCurrent)?.id ?? ''
    applyForm.targetClassId = formOptions.value?.currentClassId ?? ''
    applyForm.serviceStartDate = ''
    applyForm.dischargeDate = formOptions.value?.dischargeDate ?? ''
    applyDialog.value = true
  }
  async function searchStudents(keyword: string) {
    const version = ++studentSearchVersion
    if (keyword.trim().length < 2) { studentSearch.value = []; studentSearchLoading.value = false; return }
    studentSearchLoading.value = true
    try {
      const result = await http.get('/student-status-changes/students/search', { params: { keyword } })
      if (version === studentSearchVersion) studentSearch.value = result.data
    } catch (error) { if (version === studentSearchVersion) ElMessage.error(apiErrorMessage(error)) }
    finally { if (version === studentSearchVersion) studentSearchLoading.value = false }
  }
  async function selectProxyStudent(studentId: string) {
    proxyOptions.value = null
    applyForm.type = ''
    if (!studentId) return
    try {
      const result = await http.get(`/student-status-changes/students/${studentId}/options`)
      if (proxyStudentId.value !== studentId) return
      proxyOptions.value = result.data
      applyForm.type = proxyOptions.value?.types?.[0] ?? ''
      applyForm.dischargeDate = proxyOptions.value?.dischargeDate ?? ''
    } catch (error) { if (proxyStudentId.value === studentId) ElMessage.error(apiErrorMessage(error)) }
  }
  async function openDischargeReport(forProxy: boolean) {
    dischargeForProxy.value = forProxy
    const selectedOptions = forProxy ? proxyOptions.value : options.value
    dischargeForm.dischargeDate = selectedOptions?.dischargeDate ?? ''
    dischargeForm.notes = ''
    const path = forProxy ? `/student-status-changes/students/${proxyStudentId.value}/discharge-reports` : '/student-status-changes/discharge-reports'
    try {
      dischargeReports.value = (await http.get(path)).data
      dischargeDialog.value = true
    } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  }
  async function manageDischargeDeadline(row: any) {
    proxyStudentId.value = row.studentId
    await selectProxyStudent(row.studentId)
    if (proxyOptions.value?.requiresDischargeDate) await openDischargeReport(true)
  }
  async function submitDischargeReport() {
    if (!dischargeForm.dischargeDate) { ElMessage.warning(t('statusChangeImpact.dischargeDateRequired')); return }
    const path = dischargeForProxy.value ? `/student-status-changes/students/${proxyStudentId.value}/discharge-reports` : '/student-status-changes/discharge-reports'
    try {
      await http.post(path, dischargeForm)
      dischargeDialog.value = false
      ElMessage.success(t('statusChangeImpact.dischargeRecorded'))
      if (dischargeForProxy.value) {
        await selectProxyStudent(proxyStudentId.value)
        await loadDischargeDeadlines()
      }
      else await load()
    } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  }
  function openCorrection() {
    correctionStudentId.value = ''
    correctionOptions.value = null
    correctionForm.targetStatus = ''
    correctionForm.targetClassId = ''
    correctionForm.reason = ''
    studentSearch.value = []
    correctionDialog.value = true
  }
  async function selectCorrectionStudent(studentId: string) {
    correctionOptions.value = null
    if (!studentId) return
    try {
      const result = await http.get(`/student-status-changes/students/${studentId}/options`)
      if (correctionStudentId.value !== studentId) return
      correctionOptions.value = result.data
      correctionForm.targetStatus = correctionOptions.value.status
      correctionForm.targetClassId = correctionOptions.value.currentClassId
    } catch (error) { if (correctionStudentId.value === studentId) ElMessage.error(apiErrorMessage(error)) }
  }
  async function submitCorrection() {
    if (!correctionStudentId.value || !correctionOptions.value || !correctionForm.targetClassId ||
        !correctionForm.targetStatus || correctionForm.reason.trim().length < 10) {
      ElMessage.warning(t('statusChangeImpact.correctionRequired'))
      return
    }
    try {
      await http.post(`/student-status-changes/students/${correctionStudentId.value}/data-correction`, {
        expectedStatus: correctionOptions.value.status,
        expectedClassId: correctionOptions.value.currentClassId,
        ...correctionForm,
      })
      correctionDialog.value = false
      ElMessage.success(t('statusChangeImpact.correctionSaved'))
      await load(true)
    } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  }
  async function submitApply() {
    if (proxyApply.value && (!proxyStudentId.value || !proxyOptions.value || proxyOptions.value.hasPending)) {
      ElMessage.warning(t('statusChangeImpact.proxyStudentRequired'))
      return
    }
    if (!applyForm.type || applyForm.reason.trim().length < 10) {
      ElMessage.warning(t('statusChanges.messages.invalidApplication'))
      return
    }
    if (!applyForm.affectedTermId) {
      ElMessage.warning(t('statusChangeImpact.affectedTermRequired'))
      return
    }
    if (['Resumption', 'Demotion', 'ClassTransfer', 'MajorTransfer'].includes(applyForm.type) && !applyForm.targetClassId) {
      ElMessage.warning(t('statusChangeImpact.targetClassRequired'))
      return
    }
    if (applyForm.type === 'Enlistment' && !applyForm.serviceStartDate) {
      ElMessage.warning(t('statusChangeImpact.serviceDateRequired'))
      return
    }
    if (applyForm.type === 'Resumption' && formOptions.value?.requiresDischargeDate && !applyForm.dischargeDate) {
      ElMessage.warning(t('statusChangeImpact.dischargeDateRequired'))
      return
    }
    try {
      const path = proxyApply.value ? `/student-status-changes/students/${proxyStudentId.value}` : '/student-status-changes'
      await http.post(path, { ...applyForm, affectedTermId: applyForm.affectedTermId, targetClassId: ['Resumption', 'Demotion', 'ClassTransfer', 'MajorTransfer'].includes(applyForm.type) ? applyForm.targetClassId : null, serviceStartDate: applyForm.type === 'Enlistment' ? applyForm.serviceStartDate : null, dischargeDate: applyForm.type === 'Resumption' && applyForm.dischargeDate ? applyForm.dischargeDate : null })
      applyDialog.value = false
      ElMessage.success(t('statusChanges.messages.submitted'))
      await load(true)
    } catch (error) {
      ElMessage.error(apiErrorMessage(error))
    }
  }
  async function cancel(change: any) {
    try {
      await ElMessageBox.confirm(t('statusChanges.messages.cancelConfirm'), t('statusChanges.messages.cancelTitle'), {
        type: 'warning', confirmButtonText: t('statusChanges.confirmCancel'),
      })
      await http.post(`/student-status-changes/${change.id}/cancel`)
      ElMessage.success(t('statusChanges.messages.cancelled'))
      await load()
    } catch (error: any) {
      if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
    }
  }
  async function openReview(change: any, approved: boolean, receiving = false) {
    selected.value = change
    reviewApproved.value = approved
    receivingReview.value = receiving
    reviewForm.comment = ''
    reviewDialog.value = true
    courseImpact.value = []
    impactError.value = false
    acknowledgeDraftArchive.value = false
    if (approved && ['Suspension', 'Withdrawal', 'Enlistment', 'Demotion', 'ClassTransfer', 'MajorTransfer'].includes(change.type)) {
      impactLoading.value = true
      try {
        const response = await http.get(`/student-status-changes/${change.id}/course-impact`)
        courseImpact.value = response.data.items
      } catch (error) {
        impactError.value = true
        ElMessage.error(apiErrorMessage(error))
      } finally {
        impactLoading.value = false
      }
    }
  }
  async function submitReview() {
    if (!reviewApproved.value && !reviewForm.comment.trim()) {
      ElMessage.warning(t('statusChanges.messages.commentRequired'))
      return
    }
    try {
      await http.post(`/student-status-changes/${selected.value.id}/${receivingReview.value ? 'receiving-college-review' : 'review'}`, {
        approved: reviewApproved.value,
        comment: reviewForm.comment,
        acknowledgeDraftGradeArchive: acknowledgeDraftArchive.value,
      })
      reviewDialog.value = false
      ElMessage.success(t(reviewApproved.value ? 'statusChanges.messages.approved' : 'statusChanges.messages.rejected'))
      await load()
    } catch (error) {
      ElMessage.error(apiErrorMessage(error))
    }
  }
  async function showArchivedGrades(change: any) {
    try {
      archivedGrades.value = (await http.get(`/student-status-changes/${change.id}/archived-grades`)).data
      archiveDialog.value = true
    } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  }
  async function showExperimentEffects(change: any) {
    try {
      const [effectResponse, followUpResponse] = await Promise.all([
        http.get(`/student-status-changes/${change.id}/experiment-effects`),
        http.get(`/student-status-changes/${change.id}/experiment-follow-up`),
      ])
      experimentEffects.value = effectResponse.data
      experimentFollowUps.value = followUpResponse.data
      experimentChange.value = change
      experimentEffectsDialog.value = true
    } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  }
  async function cancelFollowUpExperiment(booking: any) {
    try {
      const result = await ElMessageBox.prompt(t('statusChangeImpact.manualExperimentPrompt'), t('statusChangeImpact.manualExperimentCancel'), {
        inputType: 'textarea',
        inputValidator: (value: string) => value.trim().length >= 10 && value.trim().length <= 500 || t('statusChangeImpact.manualExperimentReasonRequired'),
        confirmButtonText: t('statusChangeImpact.manualExperimentCancel'), cancelButtonText: t('statusChanges.cancel'),
      })
      await http.post(`/student-status-changes/${experimentChange.value.id}/experiment-follow-up/${booking.bookingId}/cancel`, { reason: result.value })
      ElMessage.success(t('statusChangeImpact.manualExperimentCancelled'))
      await showExperimentEffects(experimentChange.value)
    } catch (error: any) {
      if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
    }
  }

  onMounted(async () => {
    if (isStudent.value || canApplyForStudent.value) {
      try {
        const [termResponse, classResponse] = await Promise.all([http.get('/base-data/terms'), http.get('/base-data/classes')])
        terms.value = termResponse.data
        classes.value = classResponse.data
      }
      catch (error) { ElMessage.error(apiErrorMessage(error)) }
    }
    await load()
  })

  return {
    stepClass, stateTagType, canReview, canReviewReceivingCollege, t, isStudent, canApplyForStudent,
    canCorrect, changes, options, proxyOptions, formOptions, proxyApply, proxyStudentId,
    studentSearch, studentSearchLoading, correctionDialog, correctionStudentId, correctionOptions,
    correctionForm, dischargeDialog, dischargeReports, dischargeDeadlines, dischargeForm, loading,
    applyDialog, reviewDialog, selected, reviewApproved, receivingReview, applyForm, terms, classes,
    courseImpact, impactLoading, impactError, acknowledgeDraftArchive, archiveDialog, archivedGrades,
    experimentEffectsDialog, experimentEffects, experimentFollowUps, canCancelExperiment, reviewForm,
    page, total, actionableTotal, finishedTotal, pageSize, targetClasses, typeLabel, statusLabel,
    stateLabel, passedLabel, resultLabel, steps, dateText, load, openApply, searchStudents,
    selectProxyStudent, openDischargeReport, manageDischargeDeadline, submitDischargeReport,
    openCorrection, selectCorrectionStudent, submitCorrection, submitApply, cancel, openReview,
    submitReview, showArchivedGrades, showExperimentEffects, cancelFollowUpExperiment,
  }
}
