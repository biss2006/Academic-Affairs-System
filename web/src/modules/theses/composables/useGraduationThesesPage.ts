import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import ThesisAssignmentDialog from '../components/ThesisAssignmentDialog.vue'
import http, { apiErrorMessage } from '../../../api/http'
import { downloadApiFile } from '../../../api/excel'
import { useAuthStore } from '../../../stores/auth'
import type { ProposalStatus, ThesisArchiveStatus, ThesisBatch, ThesisProgress, ThesisProject } from '../types/graduationTheses'

export type Mode = 'manage' | 'student' | 'advisor' | 'review' | 'defense'

interface ReferenceItem { id: string; name: string; isEnabled?: boolean; isArchived?: boolean; isCurrent?: boolean }

interface ImportRow { studentNumber: string; status: string }

interface ProjectPage { items: ThesisProject[]; page: number; pageSize: number; total: number }

export function useGraduationThesesPage() {
  const base = '/graduation-theses'
  const { t } = useI18n()
  const auth = useAuthStore()
  const route = useRoute()
  const router = useRouter()
  const modes = computed<Mode[]>(() => {
    const roles = auth.user?.roles ?? []
    const allowed: Mode[] = []
    if (roles.some(role => ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'].includes(role))) allowed.push('manage')
    if (roles.includes('Student')) allowed.push('student')
    if (roles.includes('Teacher')) allowed.push('advisor', 'review', 'defense')
    return allowed
  })
  const mode = computed(() => modes.value.find(value => value === route.query.tab) ?? modes.value[0] ?? 'student')
  const projectId = computed(() => typeof route.query.project === 'string' ? route.query.project : null)
  const workflowId = computed(() => typeof route.query.workflow === 'string' ? route.query.workflow : null)
  const proposalMode = computed(() => mode.value === 'manage' || mode.value === 'student' || mode.value === 'advisor' ? mode.value : null)
  const defenseBatchTab = ref<'panels' | 'results'>('panels')
  const defenseBatchId = ref<string | null>(null)
  const batches = ref<ThesisBatch[]>([])
  const batchId = ref('')
  const batch = computed(() => batches.value.find(item => item.id === batchId.value))
  const projects = ref<ThesisProject[]>([])
  const keyword = ref('')
  const status = ref<ProposalStatus>()
  const progress = ref<ThesisProgress>()
  const archiveStatus = ref<ThesisArchiveStatus>()
  const archiveStatuses: ThesisArchiveStatus[] = ['AdvisorPending', 'Pending', 'Returned', 'Locked']
  const exporting = ref(false)
  const selectionBatchId = computed(() => typeof route.query.selection === 'string' ? route.query.selection : undefined)
  const selectionDialog = computed(() => Boolean(selectionBatchId.value))
  const processProjectId = computed(() => typeof route.query.process === 'string' ? route.query.process : null)
  const statuses: ProposalStatus[] = ['NotSubmitted', 'Pending', 'Returned', 'Approved']
  const progressOptions: ThesisProgress[] = [
    'AwaitingManuscript', 'AdvisorReview', 'AdvisorReturned', 'AwaitingReviewer', 'ReviewerReview',
    'ReviewerReturned', 'ReadyForDefense', 'DefenseScheduled', 'RevisionRequired', 'RevisionReview',
    'RedefenseRequired', 'ReadyToPublish', 'Published',
  ]
  const page = ref(1)
  const total = ref(0)
  const pageSize = ref(20)
  const loading = ref(false)
  const loadingBatches = ref(false)
  const saving = ref(false)
  const loadError = ref('')
  let listRequest = 0
  let batchRequest = 0
  let initializationRequest = 0

  const colleges = ref<ReferenceItem[]>([])
  const terms = ref<ReferenceItem[]>([])
  const batchDialog = ref(false)
  const editingBatch = ref<ThesisBatch>()
  const batchForm = reactive({
    name: '', collegeId: '', academicTermId: '', graduationYear: new Date().getFullYear(),
    proposalDeadline: '', manuscriptDeadline: '',
    selectionEnabled: true, selectionDeadline: '',
    processManagementEnabled: true,
    qualityManagementEnabled: true, advisorWeight: undefined as number | undefined, reviewerWeight: undefined as number | undefined, defenseWeight: undefined as number | undefined,
  })
  const importDialog = ref(false)
  const studentNumbers = ref('')
  const importRows = ref<ImportRow[]>([])
  const importCount = computed(() => importRows.value.filter(row => row.status === 'Imported').length)
  const assignmentEditor = ref<InstanceType<typeof ThesisAssignmentDialog>>()

  async function navigate(tab: Mode, project?: string, workflow?: string) {
    await router.replace({ query: { ...route.query, tab, project, workflow, selection: undefined, process: undefined } })
  }

  async function openSelection() {
    await router.replace({ query: { ...route.query, tab: mode.value, selection: mode.value === 'manage' && batchId.value ? batchId.value : 'all', process: undefined, project: undefined, workflow: undefined } })
  }

  async function openProcess(id: string) {
    await router.replace({ query: { ...route.query, tab: mode.value, process: id, selection: undefined, project: undefined, workflow: undefined } })
  }

  function openDefenseBatch(tab: 'panels' | 'results') {
    defenseBatchTab.value = tab
    defenseBatchId.value = batchId.value
  }

  async function exportArchive() {
    const current = batch.value
    if (!current || exporting.value) return
    exporting.value = true
    try {
      await downloadApiFile(`${base}/batches/${current.id}/archive-export`, `${current.name}.xlsx`)
    } catch (error) {
      ElMessage.error(apiErrorMessage(error))
    } finally {
      exporting.value = false
    }
  }

  async function loadBatches(preferredId = batchId.value) {
    const request = ++batchRequest
    loadingBatches.value = true
    try {
      const { data } = await http.get<ThesisBatch[]>(`${base}/batches`)
      if (request !== batchRequest || mode.value !== 'manage') return
      batches.value = data
      batchId.value = data.find(item => item.id === preferredId)?.id ?? data[0]?.id ?? ''
    } catch (cause) {
      if (request === batchRequest && mode.value === 'manage') {
        batches.value = []
        batchId.value = ''
        loadError.value = apiErrorMessage(cause)
      }
    } finally {
      if (request === batchRequest) loadingBatches.value = false
    }
  }

  async function loadProjects() {
    const request = ++listRequest
    loadError.value = ''
    projects.value = []
    total.value = 0
    const path = mode.value === 'manage' && batchId.value ? `batches/${batchId.value}/projects`
      : mode.value === 'advisor' ? 'advisees' : mode.value === 'student' ? 'my-projects'
        : mode.value === 'review' ? 'review-tasks' : mode.value === 'defense' ? 'defense-tasks' : null
    if (!path) {
      projects.value = []
      total.value = 0
      loading.value = false
      return
    }
    loading.value = true
    try {
      const { data } = await http.get<ProjectPage>(`${base}/${path}`, {
        params: {
          keyword: keyword.value.trim() || undefined, status: status.value, progress: progress.value,
          archiveStatus: mode.value === 'manage' ? archiveStatus.value : undefined, page: page.value,
        },
      })
      if (request !== listRequest) return
      projects.value = data.items
      page.value = data.page
      pageSize.value = data.pageSize
      total.value = data.total
    } catch (cause) {
      if (request === listRequest) loadError.value = apiErrorMessage(cause)
    } finally {
      if (request === listRequest) loading.value = false
    }
  }

  async function applyFilter() {
    page.value = 1
    await loadProjects()
  }

  async function initialize() {
    const request = ++initializationRequest
    projects.value = []
    total.value = 0
    keyword.value = ''
    status.value = undefined
    archiveStatus.value = undefined
    progress.value = mode.value === 'review' ? 'ReviewerReview' : mode.value === 'defense' ? 'DefenseScheduled' : undefined
    page.value = 1
    listRequest++
    loading.value = false
    loadError.value = ''
    if (mode.value === 'manage') await loadBatches()
    if (request !== initializationRequest) return
    if (mode.value !== 'manage' || batchId.value) await loadProjects()
  }

  async function resetFilters() {
    keyword.value = ''
    status.value = undefined
    progress.value = undefined
    archiveStatus.value = undefined
    await applyFilter()
  }

  async function refresh() {
    if (mode.value === 'manage') await loadBatches()
    if (loadError.value && mode.value === 'manage' && !batchId.value) return
    await loadProjects()
  }

  onMounted(initialize)
  watch(mode, initialize)

  async function openBatchForm(current?: ThesisBatch) {
    editingBatch.value = current
    if (!current) {
      try {
        const [collegeResponse, termResponse] = await Promise.all([
          http.get<ReferenceItem[]>('/base-data/colleges'),
          http.get<ReferenceItem[]>('/base-data/terms'),
        ])
        const scope = auth.user?.effectiveDataScope
        colleges.value = collegeResponse.data.filter(item =>
          item.isEnabled !== false && (scope === 'All' || item.id === auth.user?.collegeId))
        terms.value = termResponse.data.filter(item => item.isEnabled !== false && !item.isArchived)
      } catch (cause) {
        ElMessage.error(apiErrorMessage(cause))
        return
      }
    }
    Object.assign(batchForm, {
      name: current?.name ?? '',
      collegeId: current?.collegeId ?? (colleges.value.length === 1 ? colleges.value[0]?.id : '') ?? '',
      academicTermId: current?.academicTermId ?? terms.value.find(item => item.isCurrent)?.id ?? '',
      graduationYear: current?.graduationYear ?? new Date().getFullYear(),
      proposalDeadline: current?.proposalDeadline ?? '',
      manuscriptDeadline: current?.manuscriptDeadline ?? '',
      selectionEnabled: current?.selectionEnabled ?? true, selectionDeadline: current?.selectionDeadline ?? '',
      processManagementEnabled: current?.processManagementEnabled ?? true,
      qualityManagementEnabled: current?.qualityManagementEnabled ?? true,
      advisorWeight: current?.advisorWeight, reviewerWeight: current?.reviewerWeight, defenseWeight: current?.defenseWeight,
    })
    batchDialog.value = true
  }

  async function mutate(action: () => Promise<void>, message = 'thesis.saved') {
    if (saving.value) return
    saving.value = true
    try {
      await action()
      if (message) ElMessage.success(t(message))
    } catch (cause) {
      if (cause !== 'cancel' && cause !== 'close') ElMessage.error(apiErrorMessage(cause))
    } finally {
      saving.value = false
    }
  }

  async function saveBatch() {
    const current = editingBatch.value
    if (!current && batchForm.qualityManagementEnabled &&
      (batchForm.advisorWeight == null || batchForm.reviewerWeight == null || batchForm.defenseWeight == null ||
        batchForm.advisorWeight + batchForm.reviewerWeight + batchForm.defenseWeight !== 100)) {
      ElMessage.warning(t('thesisQuality.weightsHint'))
      return
    }
    if (!batchForm.name.trim() || !batchForm.proposalDeadline ||
      (batchForm.selectionEnabled && !batchForm.selectionDeadline) ||
      (!current && (!batchForm.collegeId || !batchForm.academicTermId || !batchForm.graduationYear))) {
      ElMessage.warning(t('thesis.required'))
      return
    }
    await mutate(async () => {
      const payload = {
        name: batchForm.name.trim(), proposalDeadline: batchForm.proposalDeadline,
        manuscriptDeadline: batchForm.manuscriptDeadline || null,
        selectionDeadline: batchForm.selectionEnabled ? batchForm.selectionDeadline : null,
      }
      let selected = current?.id
      if (current) {
        await http.put(`${base}/batches/${current.id}`, {
          ...payload, revision: current.revision, clearManuscriptDeadline: !payload.manuscriptDeadline,
        })
      } else {
        const { data } = await http.post<{ id: string }>(`${base}/batches`, { ...batchForm, ...payload })
        selected = data.id
      }
      batchDialog.value = false
      await loadBatches(selected)
      await applyFilter()
    })
  }

  async function activateBatch(current: ThesisBatch) {
    await mutate(async () => {
      await ElMessageBox.confirm(t('thesis.openConfirm'), t('thesis.open'), { type: 'info' })
      await http.post(`${base}/batches/${current.id}/open`, { revision: current.revision })
      await refresh()
    })
  }

  async function deleteBatch(current: ThesisBatch) {
    await mutate(async () => {
      await ElMessageBox.confirm(t('thesis.deleteConfirm', { name: current.name }), t('thesis.delete'), { type: 'warning' })
      await http.delete(`${base}/batches/${current.id}`, { params: { revision: current.revision } })
      await refresh()
    })
  }

  function openImport() {
    studentNumbers.value = ''
    importRows.value = []
    importDialog.value = true
  }

  async function importStudents() {
    const numbers = studentNumbers.value.split(/[\s,，;；]+/u).filter(Boolean)
    const id = batchId.value
    if (!id || !numbers.length || numbers.length > 300) {
      ElMessage.warning(t('thesis.importHint'))
      return
    }
    await mutate(async () => {
      const { data } = await http.post<ImportRow[]>(`${base}/batches/${id}/students`, { studentNumbers: numbers })
      importRows.value = data
      await refresh()
    }, '')
  }

  async function removeStudent(row: ThesisProject) {
    await mutate(async () => {
      await ElMessageBox.confirm(t('thesis.removeConfirm', { name: row.studentName }), t('thesis.remove'), { type: 'warning' })
      await http.delete(`${base}/projects/${row.id}`, { params: { revision: row.revision } })
      await refresh()
    })
  }

  return {
    t, modes, mode, projectId, workflowId, proposalMode, defenseBatchTab, defenseBatchId, batches,
    batchId, batch, projects, keyword, status, progress, archiveStatus, archiveStatuses, exporting,
    selectionBatchId, selectionDialog, processProjectId, statuses, progressOptions, page, total,
    pageSize, loading, loadingBatches, saving, loadError, colleges, terms, batchDialog, editingBatch,
    batchForm, importDialog, studentNumbers, importRows, importCount, assignmentEditor, navigate,
    openSelection, openProcess, openDefenseBatch, exportArchive, loadProjects, applyFilter,
    initialize, resetFilters, refresh, openBatchForm, mutate, saveBatch, activateBatch, deleteBatch,
    openImport, importStudents, removeStudent,
  }
}
