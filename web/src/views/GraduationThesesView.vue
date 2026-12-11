<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import ThesisProposalDialog from '../components/ThesisProposalDialog.vue'
import ThesisWorkflowDialog from '../components/ThesisWorkflowDialog.vue'
import ThesisDefenseBatchDialog from '../components/ThesisDefenseBatchDialog.vue'
import ThesisSelectionDialog from '../components/ThesisSelectionDialog.vue'
import ThesisProcessDialog from '../components/ThesisProcessDialog.vue'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import { useAuthStore } from '../stores/auth'
import type { ProposalStatus, ThesisArchiveStatus, ThesisBatch, ThesisProgress, ThesisProject } from '../types/graduationTheses'

type Mode = 'manage' | 'student' | 'advisor' | 'review' | 'defense'
interface ReferenceItem { id: string; name: string; isEnabled?: boolean; isArchived?: boolean; isCurrent?: boolean }
interface Advisor { id: string; name: string; teacherNumber?: string }
interface ImportRow { studentNumber: string; status: string }
interface ProjectPage { items: ThesisProject[]; page: number; pageSize: number; total: number }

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
const assignment = ref<ThesisProject>()
const advisorOptions = ref<Advisor[]>([])
const advisorsLoading = ref(false)
const assignmentForm = reactive({ title: '', advisorId: '', changeReason: '' })
let advisorRequest = 0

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

function openAssignment(row: ThesisProject) {
  assignment.value = row
  assignmentForm.title = row.title ?? ''
  assignmentForm.advisorId = row.advisorId ?? ''
  assignmentForm.changeReason = ''
  advisorOptions.value = row.advisorId && row.advisorName ? [{ id: row.advisorId, name: row.advisorName }] : []
  void loadAdvisors('')
}

async function loadAdvisors(keyword: string) {
  const project = assignment.value
  if (!project) return
  const request = ++advisorRequest
  advisorsLoading.value = true
  try {
    const { data } = await http.get<Advisor[]>(`${base}/batches/${project.batchId}/advisors`, { params: { keyword } })
    if (request !== advisorRequest || assignment.value?.id !== project.id) return
    const selected = advisorOptions.value.find(item => item.id === assignmentForm.advisorId)
    advisorOptions.value = selected && !data.some(item => item.id === selected.id) ? [selected, ...data] : data
  } catch (cause) {
    if (request === advisorRequest) ElMessage.error(apiErrorMessage(cause))
  } finally {
    if (request === advisorRequest) advisorsLoading.value = false
  }
}

async function saveAssignment() {
  const row = assignment.value
  if (!row) return
  if (!assignmentForm.title.trim() || !assignmentForm.advisorId ||
    (row.title && (row.title !== assignmentForm.title.trim() || row.advisorId !== assignmentForm.advisorId) && !assignmentForm.changeReason.trim())) {
    ElMessage.warning(t('thesis.required'))
    return
  }
  await mutate(async () => {
    await http.put(`${base}/projects/${row.id}/assignment`, { ...assignmentForm, revision: row.revision })
    assignment.value = undefined
    await refresh()
  })
}

async function removeStudent(row: ThesisProject) {
  await mutate(async () => {
    await ElMessageBox.confirm(t('thesis.removeConfirm', { name: row.studentName }), t('thesis.remove'), { type: 'warning' })
    await http.delete(`${base}/projects/${row.id}`, { params: { revision: row.revision } })
    await refresh()
  })
}
</script>

<template>
  <section class="thesis-page">
    <header class="page-intro">
      <div><h1>{{ t('thesis.title') }}</h1></div>
      <div class="thesis-buttons">
        <el-button @click="openSelection">{{ t('thesisSelection.title') }}</el-button>
        <el-button v-if="mode === 'manage'" type="primary" @click="openBatchForm()">{{ t('thesis.create') }}</el-button>
      </div>
    </header>

    <el-tabs v-if="modes.length > 1" :model-value="mode" @tab-change="name => navigate(name as Mode)">
      <el-tab-pane v-for="tab in modes" :key="tab" :name="tab"
        :label="t(tab === 'review' ? 'thesisDefense.reviewTasks' : tab === 'defense' ? 'thesisDefense.defenseTasks' : `thesis.${tab}`)" />
    </el-tabs>

    <div v-if="mode === 'manage'" v-loading="loadingBatches" class="thesis-batch">
      <template v-if="batch">
        <div class="thesis-toolbar">
          <el-select v-model="batchId" :aria-label="t('thesis.batch')" class="thesis-batch-select" @change="applyFilter">
            <el-option v-for="item in batches" :key="item.id" :value="item.id" :label="`${item.name} · ${item.collegeName}`" />
          </el-select>
          <el-tag :type="batch.isOpen ? 'success' : 'info'">{{ t(batch.isOpen ? 'thesis.opened' : 'thesis.draft') }}</el-tag>
          <div class="thesis-buttons">
            <el-button @click="openBatchForm(batch)">{{ t('thesis.edit') }}</el-button>
            <el-button v-if="!batch.isOpen && !batch.studentCount" :disabled="saving" @click="deleteBatch(batch)">{{ t('thesis.delete') }}</el-button>
            <el-button v-if="!batch.isOpen" type="primary" plain :disabled="saving || !batch.studentCount" @click="activateBatch(batch)">{{ t('thesis.open') }}</el-button>
            <el-button type="primary" @click="openImport">{{ t('thesis.import') }}</el-button>
            <el-button v-if="batch.isOpen" @click="openDefenseBatch('panels')">{{ t('thesisDefense.panels') }}</el-button>
            <el-button v-if="batch.isOpen" @click="openDefenseBatch('results')">{{ t('thesisDefense.results') }}</el-button>
            <el-button v-if="batch.isOpen" :loading="exporting" @click="exportArchive">{{ t('thesisArchive.export') }}</el-button>
          </div>
        </div>
        <div class="thesis-batch-meta">
          <div>{{ batch.termName }} · {{ t('thesis.graduationYear') }} {{ batch.graduationYear }}</div>
          <div>{{ t('thesis.viewDeadline', { date: batch.proposalDeadline }) }}</div>
          <div v-if="batch.manuscriptDeadline">{{ t('thesisDefense.manuscriptDeadline') }} {{ batch.manuscriptDeadline }}</div>
          <dl class="thesis-counts">
            <div><dt>{{ t('thesis.students') }}</dt><dd>{{ batch.studentCount }}</dd></div>
            <div><dt>{{ t('thesis.pending') }}</dt><dd>{{ batch.pendingCount }}</dd></div>
            <div><dt>{{ t('thesis.approved') }}</dt><dd>{{ batch.approvedCount }}</dd></div>
          </dl>
        </div>
      </template>
      <el-empty v-else-if="!loadingBatches && !loadError" :description="t('thesis.noBatch')" />
    </div>

    <el-alert v-if="loadError" :title="loadError" type="error" :closable="false" show-icon>
      <el-button link type="primary" @click="initialize">{{ t('common.reload') }}</el-button>
    </el-alert>

    <div v-if="mode !== 'manage' || batch" class="thesis-roster">
      <form v-if="mode !== 'student'" class="thesis-toolbar" @submit.prevent="applyFilter">
        <el-input v-model="keyword" clearable :placeholder="t('thesis.projectSearch')" :aria-label="t('thesis.projectSearch')" class="thesis-search" @clear="applyFilter" />
        <el-select v-if="proposalMode" v-model="status" clearable :placeholder="t('thesis.status')" :aria-label="t('thesis.status')" class="thesis-filter" @change="applyFilter">
          <el-option v-for="value in statuses" :key="value" :value="value" :label="t(`thesis.statuses.${value}`)" />
        </el-select>
        <el-select v-model="progress" clearable :placeholder="t('thesisDefense.workflow')" :aria-label="t('thesisDefense.workflow')"
          class="thesis-filter" @change="applyFilter">
          <el-option v-for="value in progressOptions" :key="value" :value="value" :label="t(`thesisDefense.progress.${value}`)" />
        </el-select>
        <el-select v-if="mode === 'manage'" v-model="archiveStatus" clearable :placeholder="t('thesisArchive.statusLabel')"
          :aria-label="t('thesisArchive.statusLabel')" class="thesis-filter" @change="applyFilter">
          <el-option v-for="value in archiveStatuses" :key="value" :value="value" :label="t(`thesisArchive.status.${value}`)" />
        </el-select>
        <el-button native-type="submit">{{ t('thesis.search') }}</el-button>
        <el-button @click="resetFilters">{{ t('thesis.resetFilters') }}</el-button>
      </form>
      <el-table v-loading="loading" :data="projects" row-key="id" :empty-text="t('thesis.noProjects')">
        <el-table-column v-if="mode === 'manage'" prop="studentNumber" :label="t('thesis.studentNumber')" min-width="110" />
        <el-table-column v-if="mode !== 'student'" prop="studentName" :label="t('thesis.studentName')" min-width="110" />
        <el-table-column v-if="mode === 'student'" prop="batchName" :label="t('thesis.batch')" min-width="130" />
        <el-table-column :label="t('thesis.thesisTitle')" min-width="180">
          <template #default="{ row }">{{ row.title || t('thesis.unassigned') }}</template>
        </el-table-column>
        <el-table-column v-if="mode !== 'advisor'" :label="t('thesis.supervisor')" min-width="100">
          <template #default="{ row }">{{ row.advisorName || '—' }}</template>
        </el-table-column>
        <el-table-column v-if="proposalMode" :label="t('thesis.status')" min-width="120">
          <template #default="{ row }">
            <el-tag :type="row.proposalStatus === 'Approved' ? 'success' : row.proposalStatus === 'Returned' ? 'warning' : row.proposalStatus === 'Pending' ? 'primary' : 'info'">
              {{ t(`thesis.statuses.${row.proposalStatus}`) }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column :label="t('thesisDefense.workflow')" min-width="150">
          <template #default="{ row }">
            <el-tag v-if="row.proposalStatus === 'Approved' && row.progress" effect="plain">{{ t(`thesisDefense.progress.${row.progress}`) }}</el-tag>
            <span v-else>—</span>
          </template>
        </el-table-column>
        <el-table-column v-if="mode === 'manage' || mode === 'student' || mode === 'advisor'" :label="t('thesisArchive.statusLabel')" min-width="130">
          <template #default="{ row }">
            <el-tag v-if="row.archiveStatus" :type="row.archiveStatus === 'Locked' ? 'success' : row.archiveStatus === 'Returned' ? 'warning' : 'info'">
              {{ t(`thesisArchive.status.${row.archiveStatus}`) }}
            </el-tag>
            <span v-else>—</span>
          </template>
        </el-table-column>
        <el-table-column :label="t('thesis.rowActions')" :min-width="mode === 'manage' ? 300 : 160">
          <template #default="{ row }">
            <div class="thesis-buttons">
              <el-button v-if="proposalMode" link type="primary" @click="navigate(mode, row.id)">
                {{ t(mode === 'advisor' && row.proposalStatus === 'Pending' ? 'thesis.review' : 'thesis.view') }}
              </el-button>
              <el-button v-if="proposalMode && row.title" link type="primary" @click="openProcess(row.id)">{{ t('thesisProcess.title') }}</el-button>
              <el-button v-if="row.proposalStatus === 'Approved' || !proposalMode" link type="primary" @click="navigate(mode, undefined, row.id)">
                {{ row.archiveStatus ? t(`thesisArchive.status.${row.archiveStatus}`) : t('thesisDefense.workflow') }}
              </el-button>
              <template v-if="mode === 'manage'">
                <el-button v-if="row.proposalStatus === 'NotSubmitted' || row.proposalStatus === 'Returned'" link type="primary" @click="openAssignment(row as ThesisProject)">
                  {{ t(row.title ? 'thesis.reassign' : 'thesis.assign') }}
                </el-button>
                <el-button v-if="row.proposalStatus === 'NotSubmitted'" link type="danger" :disabled="saving" @click="removeStudent(row as ThesisProject)">{{ t('thesis.remove') }}</el-button>
              </template>
            </div>
          </template>
        </el-table-column>
      </el-table>
      <el-pagination v-if="total > pageSize" v-model:current-page="page" :total="total" :page-size="pageSize" :disabled="loading" layout="total, prev, pager, next" @current-change="loadProjects" />
    </div>

    <el-dialog v-model="batchDialog" :title="t(editingBatch ? 'thesis.edit' : 'thesis.create')" width="min(540px, 94vw)"
      :close-on-click-modal="false" :show-close="!saving" :close-on-press-escape="!saving">
      <el-form :disabled="saving" label-position="top" @submit.prevent="saveBatch">
        <el-form-item :label="t('thesis.batchName')" required>
          <el-input v-model="batchForm.name" maxlength="120" />
        </el-form-item>
        <template v-if="!editingBatch">
          <el-form-item :label="t('thesis.college')" required>
            <el-select v-model="batchForm.collegeId" filterable>
              <el-option v-for="item in colleges" :key="item.id" :value="item.id" :label="item.name" />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('thesis.term')" required>
            <el-select v-model="batchForm.academicTermId" filterable>
              <el-option v-for="item in terms" :key="item.id" :value="item.id" :label="item.name" />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('thesis.graduationYear')" required>
            <el-input-number v-model="batchForm.graduationYear" :min="2000" :max="2200" :precision="0" />
          </el-form-item>
        </template>
        <el-form-item :label="t('thesis.deadline')" required>
          <el-input v-model="batchForm.proposalDeadline" type="date" />
          <small>{{ t('thesis.deadlineHint') }}</small>
        </el-form-item>
        <el-form-item v-if="!editingBatch" :label="t('thesisSelection.enabled')">
          <el-switch v-model="batchForm.selectionEnabled" />
        </el-form-item>
        <el-form-item v-if="!editingBatch" :label="t('thesisProcess.enabled')"><el-switch v-model="batchForm.processManagementEnabled" /></el-form-item>
        <el-form-item v-if="!editingBatch" :label="t('thesisQuality.enabled')"><el-switch v-model="batchForm.qualityManagementEnabled" /></el-form-item>
        <template v-if="batchForm.qualityManagementEnabled">
          <p>{{ t('thesisQuality.weightsHint') }}</p>
          <el-form-item :label="t('thesisQuality.advisorWeight')" required><el-input-number v-model="batchForm.advisorWeight" :disabled="Boolean(editingBatch)" :min="0" :max="100" :precision="0" /></el-form-item>
          <el-form-item :label="t('thesisQuality.reviewerWeight')" required><el-input-number v-model="batchForm.reviewerWeight" :disabled="Boolean(editingBatch)" :min="0" :max="100" :precision="0" /></el-form-item>
          <el-form-item :label="t('thesisQuality.defenseWeight')" required><el-input-number v-model="batchForm.defenseWeight" :disabled="Boolean(editingBatch)" :min="0" :max="100" :precision="0" /></el-form-item>
        </template>
        <el-form-item v-if="batchForm.selectionEnabled" :label="t('thesisSelection.deadline')" required>
          <el-input v-model="batchForm.selectionDeadline" type="date" />
        </el-form-item>
        <el-form-item :label="t('thesisDefense.manuscriptDeadline')">
          <el-input v-model="batchForm.manuscriptDeadline" type="date" />
          <small>{{ t('thesisDefense.thesisDeadlineHint') }}</small>
        </el-form-item>
        <div class="thesis-dialog-actions">
          <el-button @click="batchDialog = false">{{ t('thesis.cancel') }}</el-button>
          <el-button type="primary" native-type="submit" :loading="saving">{{ t('thesis.save') }}</el-button>
        </div>
      </el-form>
    </el-dialog>

    <el-dialog v-model="importDialog" :title="t('thesis.import')" width="min(580px, 94vw)"
      :close-on-click-modal="false" :show-close="!saving" :close-on-press-escape="!saving">
      <el-form :disabled="saving" label-position="top" @submit.prevent="importStudents">
        <el-form-item :label="t('thesis.studentNumber')" required>
          <el-input v-model="studentNumbers" type="textarea" :rows="5" maxlength="19600" :placeholder="t('thesis.importHint')" />
        </el-form-item>
        <div class="thesis-dialog-actions">
          <el-button @click="importDialog = false">{{ t('thesis.close') }}</el-button>
          <el-button type="primary" native-type="submit" :disabled="!studentNumbers.trim()" :loading="saving">{{ t('thesis.import') }}</el-button>
        </div>
      </el-form>
      <div v-if="importRows.length" class="thesis-import-results" aria-live="polite">
        <p>{{ t('thesis.importSummary', { imported: importCount, total: importRows.length }) }}</p>
        <el-table :data="importRows" max-height="260">
          <el-table-column prop="studentNumber" :label="t('thesis.studentNumber')" min-width="120" />
          <el-table-column :label="t('thesis.status')" min-width="200">
            <template #default="{ row }">{{ t(`thesis.importStatuses.${row.status}`) }}</template>
          </el-table-column>
        </el-table>
      </div>
    </el-dialog>

    <el-dialog :model-value="Boolean(assignment)" :title="t(assignment?.title ? 'thesis.reassign' : 'thesis.assign')"
      width="min(540px, 94vw)" @close="assignment = undefined">
      <p v-if="assignment">{{ assignment.studentName }}（{{ assignment.studentNumber }}）</p>
      <el-form label-position="top" @submit.prevent="saveAssignment">
        <el-form-item :label="t('thesis.thesisTitle')" required>
          <el-input v-model="assignmentForm.title" maxlength="200" />
        </el-form-item>
        <el-form-item :label="t('thesis.supervisor')" required>
          <el-select v-model="assignmentForm.advisorId" filterable remote :remote-method="loadAdvisors"
            :loading="advisorsLoading" :placeholder="t('thesis.searchAdvisor')">
            <el-option v-for="item in advisorOptions" :key="item.id" :value="item.id"
              :label="item.teacherNumber ? `${item.name} · ${item.teacherNumber}` : item.name" />
          </el-select>
        </el-form-item>
        <el-form-item v-if="assignment?.title" :label="t('thesis.reason')">
          <el-input v-model="assignmentForm.changeReason" type="textarea" :rows="3" maxlength="500" />
        </el-form-item>
        <div class="thesis-dialog-actions">
          <el-button @click="assignment = undefined">{{ t('thesis.cancel') }}</el-button>
          <el-button type="primary" native-type="submit" :loading="saving">{{ t('thesis.save') }}</el-button>
        </div>
      </el-form>
    </el-dialog>

    <ThesisProposalDialog v-if="proposalMode" :project-id="projectId" :mode="proposalMode" @close="navigate(mode)" @changed="refresh" />
    <ThesisWorkflowDialog :project-id="workflowId" @close="navigate(mode)" @changed="refresh" />
    <ThesisProcessDialog :project-id="processProjectId" @close="navigate(mode)" @changed="refresh" />
    <ThesisSelectionDialog v-if="selectionDialog" :key="selectionBatchId" :preferred-batch="selectionBatchId" @close="navigate(mode)" @changed="refresh" />
    <ThesisDefenseBatchDialog :batch-id="defenseBatchId" :tab="defenseBatchTab" @close="defenseBatchId = null" @changed="refresh" />
  </section>
</template>

<style scoped>
.thesis-page { display: grid; gap: 16px; min-width: 0; }
.thesis-toolbar, .thesis-buttons, .thesis-batch-meta, .thesis-counts { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; }
.thesis-batch, .thesis-roster { min-width: 0; padding: 14px; border: 1px solid var(--line); border-radius: var(--radius-card, 12px); background: var(--surface, var(--el-bg-color)); }
.thesis-batch { min-height: 64px; }
.thesis-batch-meta { margin-top: 12px; color: var(--muted); }
.thesis-counts { margin: 0; margin-inline-start: auto; }
.thesis-counts div { display: flex; gap: 5px; align-items: baseline; }
.thesis-counts dd { margin: 0; color: var(--text); font-weight: 650; font-variant-numeric: tabular-nums; }
.thesis-batch-select, .thesis-search { width: min(100%, 320px); }
.thesis-filter { width: min(100%, 160px); }
.thesis-roster .thesis-toolbar { margin-bottom: 10px; }
.thesis-buttons .el-button + .el-button { margin-left: 0; }
.thesis-dialog-actions { display: flex; justify-content: flex-end; gap: 8px; }
.thesis-dialog-actions .el-button + .el-button { margin-left: 0; }
.thesis-import-results { margin-top: 12px; }
.thesis-roster .el-pagination { margin-top: 12px; justify-content: flex-end; }
@media (max-width: 640px) {
  .thesis-counts { width: 100%; margin-inline-start: 0; }
}
</style>
