<script setup lang="ts">
import { getDisplayLocale } from '../i18n'
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
import { computed, onMounted, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { Clock, DataAnalysis, Lock, Plus, Refresh, Stamp, Trophy, Unlock } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import { useAuthStore } from '../stores/auth'

const auth = useAuthStore()
const roles = computed(() => auth.user?.roles ?? [])
const isStudent = computed(() => roles.value.includes('Student') && !roles.value.some(x => ['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'CollegeAdmin', 'Counselor'].includes(x)))
const canEdit = computed(() => roles.value.some(x => ['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'CollegeAdmin'].includes(x)))
const canPublish = computed(() => roles.value.some(x => ['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin'].includes(x)))
const activeTab = ref('batches')
const loading = ref(false)
const saving = ref(false)
const schemes = ref<any[]>([])
const batches = ref<any[]>([])
const terms = ref<any[]>([])
const pending = ref<any[]>([])
const pendingTotal = ref(0)
const pendingPage = ref(1)
const pendingKeyword = ref('')
const appeals = ref<any[]>([])
const appealTotal = ref(0)
const appealPage = ref(1)
const appealKeyword = ref('')
const myResults = ref<any[]>([])
const myLiveResults = ref<any[]>([])
const myDeclarations = ref<any[]>([])
const selectedBatch = ref<any>()
const resultMode = ref<'live' | 'final'>('final')
const results = ref<any[]>([])
const resultTotal = ref(0)
const resultPage = ref(1)
const resultKeyword = ref('')
const resultFilterBatchId = ref('')
const resultFilterOptions = ref<any>({ grades: [], colleges: [], majors: [], classes: [] })
const resultFilters = reactive<any>({ grade: '', collegeId: '', majorId: '', classId: '' })
const schemeDialog = ref(false)
const editingSchemeId = ref('')
const batchDialog = ref(false)
const scheduleDialog = ref(false)
const scheduleTarget = ref<any>()
const declarationDialog = ref(false)
const editingDeclarationId = ref('')
const appealDialog = ref(false)
const reviewTarget = ref<any>()

const sourceOptions = computed(() => [{ value: 1, label: t('assessmentScript.k0') }, { value: 2, label: t('assessmentScript.k1') }, { value: 3, label: t('assessmentScript.k2') }, { value: 4, label: t('assessmentScript.k3') }, { value: 5, label: t('assessmentScript.k4') }])
const batchStatusLabels = computed<Record<string | number, string>>(() => ({ 1: t('assessmentScript.k5'), 2: t('assessmentScript.k6'), 3: t('assessmentScript.k7'), 4: t('assessmentScript.k8'), 5: t('assessmentScript.k9'), Draft: t('assessmentScript.k5'), Collecting: t('assessmentScript.k6'), Reviewing: t('assessmentScript.k7'), Publicizing: t('assessmentScript.k8'), Published: t('assessmentScript.k9') }))
const declarationStatusLabels = computed<Record<string | number, string>>(() => ({ 1: t('assessmentScript.k5'), 2: t('assessmentScript.k10'), 3: t('assessmentScript.k11'), 4: t('assessmentScript.k12'), 5: t('assessmentScript.k13'), 6: t('assessmentScript.k14'), Draft: t('assessmentScript.k5'), Submitted: t('assessmentScript.k10'), CounselorApproved: t('assessmentScript.k11'), Approved: t('assessmentScript.k12'), Rejected: t('assessmentScript.k13'), Withdrawn: t('assessmentScript.k14') }))
const enumCode = (v: any, map: Record<string, number>) => typeof v === 'number' ? v : map[String(v)] ?? 0
const batchStatus = (v: any) => enumCode(v, { Draft: 1, Collecting: 2, Reviewing: 3, Publicizing: 4, Published: 5 })
const calculationStatus = (v: any) => enumCode(v, { NotStarted: 0, Queued: 1, Running: 2, Succeeded: 3, Failed: 4 })
const declarationStatus = (v: any) => enumCode(v, { Draft: 1, Submitted: 2, CounselorApproved: 3, Approved: 4, Rejected: 5, Withdrawn: 6 })

const schemeForm = reactive<any>({
  name: '本科生综合测评方案', version: 1, rankingScope: 1, publicityDays: 7, notes: '',
  dimensions: [
    { code: 'academic', name: '学业表现', sourceType: 1, weight: 60, maxScore: 100, sortOrder: 1, isRequired: true },
    { code: 'fitness', name: '体育健康', sourceType: 2, weight: 10, maxScore: 100, sortOrder: 2, isRequired: false },
    { code: 'dormitory', name: '宿舍卫生', sourceType: 3, weight: 10, maxScore: 100, sortOrder: 3, isRequired: false },
    { code: 'attendance', name: '日常考勤', sourceType: 4, weight: 10, maxScore: 100, sortOrder: 4, isRequired: true },
    { code: 'honors', name: '荣誉实践', sourceType: 5, weight: 10, maxScore: 100, sortOrder: 5, isRequired: false },
  ],
  rules: [
    { dimensionCode: 'honors', category: '学科竞赛', level: '国家级', score: 20, categoryCap: 40, sortOrder: 1 },
    { dimensionCode: 'honors', category: '学科竞赛', level: '省级', score: 12, categoryCap: 40, sortOrder: 2 },
    { dimensionCode: 'honors', category: '志愿服务', level: '校级', score: 5, categoryCap: 20, sortOrder: 3 },
  ],
})
const batchForm = reactive<any>({
  schemeId: '', name: '', academicYear: '', academicTermId: '', notes: '', liveEstimationEnabled: true,
  planPublishAt: '', declarationOpenAt: '', declarationCloseAt: '', counselorDeadlineAt: '',
  collegeDeadlineAt: '', overallFreezeAt: '', publicityStartAt: '', publicityEndAt: '', finalPublishAt: '',
})
const scheduleForm = reactive<any>({ planPublishAt: '', declarationOpenAt: '', declarationCloseAt: '', counselorDeadlineAt: '', collegeDeadlineAt: '', overallFreezeAt: '', publicityStartAt: '', publicityEndAt: '', finalPublishAt: '' })
const scheduleNodeFields: Array<[number, string]> = [[1, 'planPublishAt'], [4, 'declarationOpenAt'], [5, 'declarationCloseAt'], [6, 'counselorDeadlineAt'], [7, 'collegeDeadlineAt'], [8, 'overallFreezeAt'], [9, 'publicityStartAt'], [10, 'publicityEndAt'], [11, 'finalPublishAt']]
const declarationForm = reactive({ batchId: '', ruleId: '', title: '', occurredOn: '', evidenceDescription: '', evidenceUrl: '' })
const appealForm = reactive({ batchId: '', resultDetailId: '', reason: '' })

const scheduleType = (v: any) => enumCode(v, { PlanPublish: 1, DataStart: 2, DataEnd: 3, DeclarationOpen: 4, DeclarationClose: 5, CounselorReviewDeadline: 6, CollegeReviewDeadline: 7, OverallFreeze: 8, PublicityStart: 9, PublicityEnd: 10, FinalPublish: 11, Archive: 12 })
const lockStatus = (v: any) => enumCode(v, { Live: 1, Locking: 2, Locked: 3, Failed: 4 })
const scheduleLabels = computed<Record<number, string>>(() => ({ 1: t('assessmentScript.k15'), 4: t('assessmentScript.k16'), 5: t('assessmentScript.k17'), 6: t('assessmentScript.k18'), 7: t('assessmentScript.k19'), 8: t('assessmentScript.k20'), 9: t('assessmentScript.k21'), 10: t('assessmentScript.k22'), 11: t('assessmentScript.k23') }))
const formatDate = (value?: string) => value ? new Date(value).toLocaleString(getDisplayLocale(), { month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hour12: false }) : t('assessmentScript.k24')
const allDimensionsLocked = (batch: any) => Boolean(batch?.dimensionLocks?.length) && batch.dimensionLocks.every((x: any) => lockStatus(x.status) === 3)
const resultMajors = computed(() => resultFilterOptions.value.majors.filter((x: any) => !resultFilters.collegeId || x.collegeId === resultFilters.collegeId))
const resultClasses = computed(() => resultFilterOptions.value.classes.filter((x: any) =>
  (!resultFilters.grade || x.grade === resultFilters.grade) &&
  (!resultFilters.majorId ? !resultFilters.collegeId || resultMajors.value.some((m: any) => m.id === x.majorId) : x.majorId === resultFilters.majorId)))
function isDeclarationOpen(batch: any) {
  const nodes = batch.scheduleNodes ?? []
  const open = nodes.find((x: any) => scheduleType(x.nodeType) === 4)?.scheduledAt
  const close = nodes.find((x: any) => scheduleType(x.nodeType) === 5)?.scheduledAt
  const now = Date.now()
  return open || close ? (!open || now >= new Date(open).getTime()) && (!close || now <= new Date(close).getTime()) : batchStatus(batch.status) === 2
}
const collectingBatches = computed(() => batches.value.filter(isDeclarationOpen))
const declarationRules = computed(() => batches.value.find(x => x.id === declarationForm.batchId)?.rules ?? [])
const selectedScheme = computed(() => schemes.value.find(x => x.id === batchForm.schemeId))
const weightTotal = computed(() => schemeForm.dimensions.reduce((sum: number, x: any) => sum + Number(x.weight || 0), 0))

async function safe(action: () => Promise<void>) { try { await action() } catch (error) { ElMessage.error(apiErrorMessage(error)) } }
async function load() {
  loading.value = true
  await safe(async () => {
    const requests: Promise<any>[] = [http.get('/comprehensive-assessments/batches')]
    if (isStudent.value) requests.push(http.get('/comprehensive-assessments/mine'), http.get('/comprehensive-assessments/mine/live'), http.get('/comprehensive-assessments/declarations/mine'), http.get('/comprehensive-assessments/appeals', { params: { pageSize: 100 } }))
    else {
      if (canEdit.value) requests.push(http.get('/comprehensive-assessments/schemes'))
      requests.push(
        http.get('/comprehensive-assessments/declarations/pending', { params: { page: pendingPage.value, pageSize: 30, keyword: pendingKeyword.value || undefined } }),
        http.get('/comprehensive-assessments/appeals', { params: { page: appealPage.value, pageSize: 30, keyword: appealKeyword.value || undefined } }),
      )
    }
    const response = await Promise.all(requests)
    batches.value = response[0].data ?? []
    if (isStudent.value) { myResults.value = response[1].data ?? []; myLiveResults.value = response[2].data ?? []; myDeclarations.value = response[3].data ?? []; appeals.value = response[4].data?.items ?? [] }
    else {
      let index = 1
      if (canEdit.value) schemes.value = response[index++].data ?? []
      const pendingPageData = response[index++].data ?? {}
      const appealPageData = response[index].data ?? {}
      pending.value = pendingPageData.items ?? []
      pendingTotal.value = pendingPageData.total ?? 0
      appeals.value = appealPageData.items ?? []
      appealTotal.value = appealPageData.total ?? 0
    }
  })
  loading.value = false
}
async function loadTerms() { if (!canEdit.value) return; await safe(async () => { terms.value = (await http.get('/base-data/terms')).data ?? [] }) }
async function createScheme() {
  if (weightTotal.value !== 100) return ElMessage.warning(t('assessmentScript.k25'))
  saving.value = true
  await safe(async () => { editingSchemeId.value ? await http.put(`/comprehensive-assessments/schemes/${editingSchemeId.value}`, schemeForm) : await http.post('/comprehensive-assessments/schemes', schemeForm); schemeDialog.value = false; ElMessage.success(editingSchemeId.value ? t('assessmentScript.k26') : t('assessmentScript.k27')); await load() })
  saving.value = false
}
function newScheme() { editingSchemeId.value = ''; schemeDialog.value = true }
function editScheme(row: any) {
  editingSchemeId.value = row.id
  Object.assign(schemeForm, { name: row.name, version: row.version, rankingScope: enumCode(row.rankingScope, { AdministrativeClass: 1, Major: 2, College: 3 }), publicityDays: row.publicityDays, notes: row.notes ?? '', dimensions: row.dimensions.map((x: any, index: number) => ({ code: x.code, name: x.name, sourceType: enumCode(x.sourceType, { Academic: 1, PhysicalFitness: 2, DormitoryHygiene: 3, Attendance: 4, Declaration: 5 }), weight: x.weight, maxScore: x.maxScore, sortOrder: index + 1, isRequired: x.isRequired })), rules: row.rules.map((x: any, index: number) => ({ dimensionCode: row.dimensions.find((d: any) => d.id === x.comprehensiveAssessmentDimensionId)?.code ?? 'honors', category: x.category, level: x.level, score: x.score, categoryCap: x.categoryCap, sortOrder: index + 1 })) })
  schemeDialog.value = true
}
function addDimension() { const index = schemeForm.dimensions.length + 1; schemeForm.dimensions.push({ code: `custom-${index}`, name: '自定义维度', sourceType: 5, weight: 0, maxScore: 100, sortOrder: index, isRequired: false }) }
function removeDimension(index: number) { const [removed] = schemeForm.dimensions.splice(index, 1); schemeForm.rules = schemeForm.rules.filter((x: any) => x.dimensionCode !== removed.code) }
function addRule() { const dimension = schemeForm.dimensions.find((x: any) => Number(x.sourceType) === 5); if (!dimension) return ElMessage.warning(t('assessmentScript.k28')); schemeForm.rules.push({ dimensionCode: dimension.code, category: '新类别', level: '校级', score: 0, categoryCap: 20, sortOrder: schemeForm.rules.length + 1 }) }
async function publishScheme(row: any) { await safe(async () => { await http.post(`/comprehensive-assessments/schemes/${row.id}/publish`); ElMessage.success(t('assessmentScript.k29')); await load() }) }
async function deleteScheme(row: any) { try { await ElMessageBox.confirm(t('assessmentScript.deleteScheme', { name: row.name, version: row.version }), t('assessmentScript.k30'), { type: 'warning', confirmButtonText: t('assessmentScript.k31'), confirmButtonClass: 'el-button--danger' }); await http.delete(`/comprehensive-assessments/schemes/${row.id}`); ElMessage.success(t('assessmentScript.k32')); await load() } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) } }
async function createBatch() {
  const scheduleNodes = scheduleNodeFields.filter(([, field]) => batchForm[field]).map(([nodeType, field]) => ({ nodeType, scheduledAt: batchForm[field], executionMode: 1 }))
  if (scheduleNodes.some((x, index) => index && new Date(x.scheduledAt) < new Date(scheduleNodes[index - 1].scheduledAt))) return ElMessage.warning(t('assessmentScript.k33'))
  saving.value = true
  await safe(async () => {
    await http.post('/comprehensive-assessments/batches', {
      schemeId: batchForm.schemeId, name: batchForm.name, academicYear: batchForm.academicYear,
      academicTermId: batchForm.academicTermId || null, notes: batchForm.notes || null,
      liveEstimationEnabled: batchForm.liveEstimationEnabled, scheduleNodes,
      dimensionLocks: (selectedScheme.value?.dimensions ?? []).map((x: any) => ({ dimensionId: x.id, plannedLockAt: batchForm.overallFreezeAt || null })),
    })
    batchDialog.value = false; ElMessage.success(t('assessmentScript.k34')); await load()
  })
  saving.value = false
}
function openSchedule(row: any) {
  scheduleTarget.value = row
  for (const [nodeType, field] of scheduleNodeFields) scheduleForm[field] = row.scheduleNodes?.find((x: any) => scheduleType(x.nodeType) === nodeType)?.scheduledAt ?? ''
  scheduleForm.overallFreezeAt ||= row.dimensionLocks?.find((x: any) => x.plannedLockAt)?.plannedLockAt ?? ''
  scheduleDialog.value = true
}
const scheduleNodeCompleted = (nodeType: number) => Boolean(scheduleTarget.value?.scheduleNodes?.some((x: any) => scheduleType(x.nodeType) === nodeType && (x.status === 'Completed' || x.status === 2)))
async function saveSchedule() {
  if (!scheduleTarget.value) return
  const nodes = scheduleNodeFields.filter(([, field]) => scheduleForm[field]).map(([nodeType, field]) => ({ nodeType, scheduledAt: scheduleForm[field], executionMode: 1 }))
  if (nodes.some((x, index) => index && new Date(x.scheduledAt) < new Date(nodes[index - 1].scheduledAt))) return ElMessage.warning(t('assessmentScript.k33'))
  saving.value = true
  await safe(async () => {
    await http.put(`/comprehensive-assessments/batches/${scheduleTarget.value.id}/schedule`, {
      nodes,
      dimensionLocks: (scheduleTarget.value.dimensionLocks ?? []).map((x: any) => ({
        dimensionId: x.comprehensiveAssessmentDimensionId,
        plannedLockAt: scheduleForm.overallFreezeAt || x.plannedLockAt || null,
      })),
    })
    scheduleDialog.value = false; ElMessage.success(t('assessmentScript.k35')); await load()
  })
  saving.value = false
}
function newBatch() {
  Object.assign(batchForm, { schemeId: schemes.value.find(x => x.status === 'Published' || x.status === 2)?.id ?? '', name: '', academicYear: '', academicTermId: '', notes: '', liveEstimationEnabled: true, planPublishAt: '', declarationOpenAt: '', declarationCloseAt: '', counselorDeadlineAt: '', collegeDeadlineAt: '', overallFreezeAt: '', publicityStartAt: '', publicityEndAt: '', finalPublishAt: '' })
  batchDialog.value = true
}
async function changeStatus(row: any, status: number) { await safe(async () => { await http.post(`/comprehensive-assessments/batches/${row.id}/status`, { status }); ElMessage.success(status === 2 ? t('assessmentScript.k36') : t('assessmentScript.k37')); await load() }) }
async function calculateLive(row: any) { await safe(async () => { await http.post(`/comprehensive-assessments/batches/${row.id}/calculate-live`); ElMessage.success(t('assessmentScript.k38')); await load() }) }
async function calculate(row: any) { await safe(async () => { await http.post(`/comprehensive-assessments/batches/${row.id}/calculate`); ElMessage.success(t('assessmentScript.k39')); await load() }) }
async function lockDimension(row: any, dimension: any) {
  try {
    await ElMessageBox.confirm(t('assessmentScript.lock', { name: dimension.dimensionName }), t('assessmentScript.k40'), { type: 'warning', confirmButtonText: t('assessmentScript.k41') })
    await http.post(`/comprehensive-assessments/batches/${row.id}/dimensions/${dimension.comprehensiveAssessmentDimensionId}/lock`, {})
    ElMessage.success(t('assessmentScript.locked', { name: dimension.dimensionName })); await load()
  } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
async function unlockDimension(row: any, dimension: any) {
  try {
    const { value } = await ElMessageBox.prompt(t('assessmentScript.k42'), t('assessmentScript.unlock', { name: dimension.dimensionName }), { inputType: 'textarea', inputValidator: v => Boolean(v?.trim()) || t('assessmentScript.k43') })
    await http.post(`/comprehensive-assessments/batches/${row.id}/dimensions/${dimension.comprehensiveAssessmentDimensionId}/unlock`, { reason: value })
    ElMessage.success(t('assessmentScript.unlocked', { name: dimension.dimensionName })); await load()
  } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
async function publicize(row: any) { await safe(async () => { await http.post(`/comprehensive-assessments/batches/${row.id}/publicize`, { note: '综合测评结果公示' }); ElMessage.success(t('assessmentScript.k44')); await load() }) }
async function publish(row: any) {
  try { await ElMessageBox.confirm(t('assessmentScript.k45'), t('assessmentScript.k23'), { type: 'warning' }); await http.post(`/comprehensive-assessments/batches/${row.id}/publish`, { note: '综合测评正式结果', force: false }); ElMessage.success(t('assessmentScript.k46')); await load() } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
async function loadResultPage(row: any, page: number, mode: 'live' | 'final') {
  await safe(async () => {
    if (resultFilterBatchId.value !== row.id) {
      Object.assign(resultFilters, { grade: '', collegeId: '', majorId: '', classId: '' })
      resultKeyword.value = ''
      resultFilterOptions.value = (await http.get(`/comprehensive-assessments/batches/${row.id}/result-filter-options`)).data ?? { grades: [], colleges: [], majors: [], classes: [] }
      resultFilterBatchId.value = row.id
    }
    selectedBatch.value = row; resultMode.value = mode; resultPage.value = page
    const path = mode === 'live' ? 'live-results' : 'results'
    const { data } = await http.get(`/comprehensive-assessments/batches/${row.id}/${path}`, { params: resultRequestParams(page) })
    results.value = data.items ?? []; resultTotal.value = data.total ?? 0; activeTab.value = 'results'
  })
}
function resultRequestParams(page?: number) {
  return {
    page, pageSize: page ? 30 : undefined, keyword: resultKeyword.value || undefined,
    grade: resultFilters.grade || undefined, collegeId: resultFilters.collegeId || undefined,
    majorId: resultFilters.majorId || undefined, classId: resultFilters.classId || undefined,
  }
}
function onResultGradeChange() { resultFilters.classId = '' }
function onResultCollegeChange() { resultFilters.majorId = ''; resultFilters.classId = '' }
function onResultMajorChange() { resultFilters.classId = '' }
async function resetResultFilters() { Object.assign(resultFilters, { grade: '', collegeId: '', majorId: '', classId: '' }); resultKeyword.value = ''; await reloadResults(1) }
async function openResults(row: any, page = 1) { await loadResultPage(row, page, 'final') }
async function openLiveResults(row: any, page = 1) { await loadResultPage(row, page, 'live') }
async function reloadResults(page = 1) { if (selectedBatch.value) await loadResultPage(selectedBatch.value, page, resultMode.value) }
async function exportResults() {
  if (!selectedBatch.value) return
  await safe(async () => {
    const path = resultMode.value === 'live' ? 'live-results/export.xlsx' : 'export.xlsx'
    const suffix = resultMode.value === 'live' ? t('assessmentScript.k47') : t('assessmentScript.k48')
    await downloadApiFile(`/comprehensive-assessments/batches/${selectedBatch.value.id}/${path}`, `${selectedBatch.value.name}-${suffix}.xlsx`, { params: resultRequestParams() })
    ElMessage.success(t('assessmentScript.k49'))
  })
}
function openDeclaration(row?: any) {
  editingDeclarationId.value = row?.id ?? ''
  Object.assign(declarationForm, row ? {
    batchId: row.comprehensiveAssessmentBatchId,
    ruleId: row.comprehensiveAssessmentRuleId,
    title: row.title,
    occurredOn: row.occurredOn,
    evidenceDescription: row.evidenceDescription ?? '',
    evidenceUrl: row.evidenceUrl ?? '',
  } : {
    batchId: collectingBatches.value[0]?.id ?? '', ruleId: '', title: '', occurredOn: '',
    evidenceDescription: '', evidenceUrl: '',
  })
  declarationDialog.value = true
}
async function createDeclaration() {
  if (!declarationForm.evidenceDescription.trim() && !declarationForm.evidenceUrl.trim()) return ElMessage.warning(t('assessmentScript.k50'))
  saving.value = true
  await safe(async () => {
    if (editingDeclarationId.value) await http.put(`/comprehensive-assessments/declarations/${editingDeclarationId.value}`, declarationForm)
    else await http.post('/comprehensive-assessments/declarations', declarationForm)
    declarationDialog.value = false
    ElMessage.success(editingDeclarationId.value ? t('assessmentScript.k51') : t('assessmentScript.k52'))
    await load()
  })
  saving.value = false
}
async function submitDeclaration(row: any) { await safe(async () => { await http.post(`/comprehensive-assessments/declarations/${row.id}/submit`); ElMessage.success(t('assessmentScript.k53')); await load() }) }
async function withdrawDeclaration(row: any) { try { await ElMessageBox.confirm(t('assessmentScript.k54'), t('assessmentScript.k55'), { type: 'warning' }); await http.post(`/comprehensive-assessments/declarations/${row.id}/withdraw`); ElMessage.success(t('assessmentScript.k56')); await load() } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) } }
async function deleteDeclaration(row: any) { try { await ElMessageBox.confirm(t('assessmentScript.k57'), t('assessmentScript.k58'), { type: 'warning' }); await http.delete(`/comprehensive-assessments/declarations/${row.id}`); ElMessage.success(t('assessmentScript.k59')); await load() } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) } }
async function review(row: any, approved: boolean) {
  reviewTarget.value = row
  try {
    let approvedScore = row.claimedScore
    if (approved && declarationStatus(row.status) === 3) {
      const scoreResult = await ElMessageBox.prompt(t('assessmentScript.scorePrompt', { score: row.claimedScore, maximum: row.dimensionMaxScore }), t('assessmentScript.k60'), {
        inputType: 'number', inputValue: String(row.claimedScore),
        inputValidator: value => Number.isFinite(Number(value)) && Math.abs(Number(value)) <= Number(row.dimensionMaxScore) || t('assessmentScript.scoreValidation', { maximum: row.dimensionMaxScore }),
      })
      approvedScore = Number(scoreResult.value)
    }
    const { value } = await ElMessageBox.prompt(approved ? t('assessmentScript.k61') : t('assessmentScript.k62'), approved ? t('assessmentScript.k63') : t('assessmentScript.k64'), { inputType: 'textarea', inputValidator: v => approved || Boolean(v?.trim()) || t('assessmentScript.k65') })
    await http.post(`/comprehensive-assessments/declarations/${row.id}/review`, { approved, approvedScore: approved ? approvedScore : null, comment: value })
    ElMessage.success(t('assessmentScript.k66')); await load()
  } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
function openAppeal(result: any, detail?: any) { Object.assign(appealForm, { batchId: result.batchId, resultDetailId: detail?.id ?? '', reason: '' }); appealDialog.value = true }
async function submitAppeal() { saving.value = true; await safe(async () => { await http.post('/comprehensive-assessments/appeals', { ...appealForm, resultDetailId: appealForm.resultDetailId || null }); appealDialog.value = false; ElMessage.success(t('assessmentScript.k67')); await load() }); saving.value = false }
async function reviewAppeal(row: any, approved: boolean) { try { const { value } = await ElMessageBox.prompt(approved ? t('assessmentScript.k68') : t('assessmentScript.k69'), approved ? t('assessmentScript.k70') : t('assessmentScript.k71'), { inputType: 'textarea', inputValidator: v => Boolean(v?.trim()) || t('assessmentScript.k72') }); await http.post(`/comprehensive-assessments/appeals/${row.id}/review`, { approved, comment: value }); ElMessage.success(approved ? t('assessmentScript.k73') : t('assessmentScript.k74')); await load() } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) } }

onMounted(async () => { await Promise.all([load(), loadTerms()]) })
</script>

<template>
  <main class="assessment-page" v-loading="loading">
    <header class="hero">
      <div><span>STUDENT DEVELOPMENT</span><h1>{{ isStudent ? t('assessmentTemplate.k0') : t('assessmentTemplate.k1') }}</h1><p>{{ isStudent ? t('assessmentTemplate.k2') : t('assessmentTemplate.k3') }}</p></div>
      <div class="hero-score"><Trophy /><b>{{ isStudent ? (myResults[0]?.totalScore ?? myLiveResults[0]?.estimatedTotalScore ?? '—') : batches.length }}</b><small>{{ isStudent ? (myResults[0] ? t('assessmentTemplate.k4') : t('assessmentTemplate.k5')) : t('batchBusiness.k46') }}</small></div>
    </header>

    <template v-if="isStudent">
      <section class="toolbar"><el-button type="primary" :icon="Plus" :disabled="!collectingBatches.length" @click="openDeclaration()">{{ t('assessmentTemplate.k6') }}</el-button><el-button :icon="Refresh" @click="load">{{ t('businessLabels.refresh') }}</el-button></section>
      <section v-if="myLiveResults.length" class="result-grid live-grid">
        <article v-for="result in myLiveResults" :key="result.id" class="result-card live-card">
          <div class="result-head"><div><div class="eyebrow"><span class="pulse-dot"></span>{{ t('assessmentTemplate.k7') }}</div><h2>{{ result.batchName }}</h2><small>{{ t('assessmentTemplate.k75', { date: formatDate(result.calculatedAt) }) }}</small></div><strong>{{ result.estimatedTotalScore }}</strong></div>
          <div class="next-node" v-if="result.scheduleNodes?.find((x:any)=>new Date(x.scheduledAt)>new Date())"><Clock/>{{ t('assessmentTemplate.k76', { name: scheduleLabels[scheduleType(result.scheduleNodes.find((x:any)=>new Date(x.scheduledAt)>new Date()).nodeType)], date: formatDate(result.scheduleNodes.find((x:any)=>new Date(x.scheduledAt)>new Date()).scheduledAt) }) }}</div>
          <div v-for="detail in result.details" :key="detail.id" class="dimension-row">
            <div><b>{{ detail.name }} <el-tag size="small" :type="detail.isLocked?'success':'info'">{{ detail.isLocked ? t('assessmentTemplate.k77', { version: detail.lockVersion }) : t('assessmentTemplate.k25') }}</el-tag></b><small>{{ detail.explanation }}</small></div><span>{{ detail.rawScore ?? '—' }} × {{ detail.weight }}%</span><strong>{{ detail.weightedScore }}</strong>
          </div>
          <el-alert type="info" :closable="false" :title="t('assessmentTemplate.k8')" />
        </article>
      </section>
      <section v-if="myResults.length" class="result-grid">
        <article v-for="result in myResults" :key="result.id" class="result-card">
          <div class="result-head"><div><small>{{ result.academicYear }} · {{ batchStatusLabels[result.status] }}</small><h2>{{ result.batchName }}</h2></div><strong>{{ result.totalScore }}</strong></div>
          <div class="rank-row"><span>{{ t('assessmentTemplate.k78', { rank: result.classRank ?? '—' }) }}</span><span>{{ t('assessmentTemplate.k79', { rank: result.majorRank ?? '—' }) }}</span><span>{{ t('assessmentTemplate.k80', { rank: result.collegeRank ?? '—' }) }}</span></div>
          <div v-for="detail in result.details" :key="detail.id" class="dimension-row">
            <div><b>{{ detail.name }}</b><small>{{ detail.explanation }}</small></div><span>{{ detail.rawScore ?? '—' }} × {{ detail.weight }}%</span><strong>{{ detail.weightedScore }}</strong>
            <el-button v-if="batchStatus(result.status)===4" link type="primary" @click="openAppeal(result,detail)">{{ t('assessmentTemplate.k9') }}</el-button>
          </div>
          <el-alert v-if="result.missingRequiredDimensionCount" type="warning" :closable="false" :title="t('assessmentTemplate.k81', { count: result.missingRequiredDimensionCount })" />
        </article>
      </section>
      <el-empty v-if="!myResults.length&&!myLiveResults.length" :description="t('assessmentTemplate.k10')" />
      <section class="panel"><div class="title"><div><h2>{{ t('assessmentTemplate.k11') }}</h2><p>{{ t('assessmentTemplate.k12') }}</p></div></div><el-table :data="myDeclarations"><el-table-column prop="title" :label="t('batchBusiness.k43')" min-width="180"/><el-table-column prop="category" :label="t('batchBusiness.k9')"/><el-table-column prop="level" :label="t('batchBusiness.k44')"/><el-table-column prop="claimedScore" :label="t('batchBusiness.k45')" width="90"/><el-table-column :label="t('businessLabels.status')" width="140"><template #default="{row}">{{ declarationStatusLabels[row.status] }}</template></el-table-column><el-table-column :label="t('businessLabels.reviewComment')" min-width="180"><template #default="{row}">{{ row.collegeComment || row.counselorComment || '—' }}</template></el-table-column><el-table-column :label="t('businessLabels.actions')" width="260"><template #default="{row}"><el-button link type="primary" @click="$router.push({ path: '/approvals', query: { progressType: 'AssessmentDeclaration', progressId: row.id } })">{{ t('approvalProgress.title') }}</el-button><template v-if="declarationStatus(row.status)===1"><el-button link @click="openDeclaration(row)">{{ t('businessLabels.edit') }}</el-button><el-button link type="primary" @click="submitDeclaration(row)">{{ t('businessLabels.submit') }}</el-button><el-button link type="danger" @click="deleteDeclaration(row)">{{ t('businessLabels.delete') }}</el-button></template><el-button v-else-if="declarationStatus(row.status)===2" link type="warning" @click="withdrawDeclaration(row)">{{ t('teachingPreferences.withdraw') }}</el-button><el-button v-else-if="declarationStatus(row.status)===5" link type="primary" @click="openDeclaration(row)">{{ t('assessmentTemplate.k13') }}</el-button></template></el-table-column></el-table></section>
    </template>

    <template v-else>
      <el-tabs v-model="activeTab" class="workbench-tabs">
        <el-tab-pane :label="t('batchBusiness.k46')" name="batches" />
        <el-tab-pane v-if="canEdit" :label="t('batchBusiness.k47')" name="schemes" />
        <el-tab-pane :label="t('batchBusiness.k48')" name="reviews" />
        <el-tab-pane :label="t('batchBusiness.k49')" name="results" />
        <el-tab-pane :label="t('batchBusiness.k50')" name="appeals" />
      </el-tabs>
      <section v-if="activeTab==='batches'" class="panel">
        <div class="title"><div><h2>{{ t('assessmentTemplate.k14') }}</h2><p>{{ t('assessmentTemplate.k15') }}</p></div><el-button v-if="canEdit" type="primary" :icon="Plus" :disabled="!schemes.some(x => x.status==='Published'||x.status===2)" @click="newBatch">{{ t('evaluationBatch.k55') }}</el-button></div>
        <div class="batch-grid"><article v-for="row in batches" :key="row.id">
          <div class="batch-top"><el-tag>{{ batchStatusLabels[row.status] }}</el-tag><small>{{ row.academicYear }}</small></div>
          <h3>{{ row.name }}</h3><p>{{ row.schemeName }} v{{ row.schemeVersion }} · {{ row.collegeName }}</p>
          <div class="stage-track" :data-stage="batchStatus(row.status)"><span>{{ t('assessmentTemplate.k16') }}</span><span>{{ t('assessmentTemplate.k17') }}</span><span>{{ t('assessmentTemplate.k18') }}</span><span>{{ t('assessmentTemplate.k19') }}</span><span>{{ t('businessLabels.publish') }}</span></div>
          <div v-if="row.scheduleNodes?.length" class="schedule-strip">
            <div v-for="node in row.scheduleNodes" :key="node.id"><i :class="{done:node.status==='Completed'||node.status===2}"></i><span>{{ scheduleLabels[scheduleType(node.nodeType)] ?? t('assessmentTemplate.k20') }}</span><b>{{ formatDate(node.scheduledAt) }}</b></div>
          </div>
          <div class="metrics"><span><b>{{ row.resultCount }}</b>{{ t('businessLabels.result') }}</span><span><b>{{ row.declarationCount }}</b>{{ t('assessmentTemplate.k21') }}</span><span :class="{urgent:row.pendingDeclarationCount}"><b>{{ row.pendingDeclarationCount }}</b>{{ t('assessmentTemplate.k22') }}</span><span :class="{urgent:row.pendingAppealCount}"><b>{{ row.pendingAppealCount }}</b>{{ t('attendanceBatch.k13') }}</span></div>
          <div v-if="row.dimensionLocks?.length&&row.planPublishedAt" class="lock-board">
            <div class="lock-board-title"><span><Lock/>{{ t('assessmentTemplate.k23') }}</span><small>{{ row.dimensionLocks.filter((x:any)=>lockStatus(x.status)===3).length }}/{{ row.dimensionLocks.length }} {{ t('workflowBatch.k165') }}</small></div>
            <div v-for="dimension in row.dimensionLocks" :key="dimension.id" class="lock-row">
              <div><b>{{ dimension.dimensionName }}</b><small>{{ lockStatus(dimension.status)===3 ? t('assessmentTemplate.k82', { version: dimension.version, date: formatDate(dimension.lockedAt), count: dimension.studentCount }) : dimension.plannedLockAt ? t('assessmentTemplate.k83', { date: formatDate(dimension.plannedLockAt) }) : t('assessmentTemplate.k24') }}</small></div>
              <el-tag :type="lockStatus(dimension.status)===3?'success':lockStatus(dimension.status)===4?'danger':'info'">{{ lockStatus(dimension.status)===3?t('workflowBatch.k165'):lockStatus(dimension.status)===4?t('dataQuality.statuses.Failed'):t('assessmentTemplate.k25') }}</el-tag>
              <el-button v-if="canEdit&&lockStatus(dimension.status)!==3" link type="primary" :icon="Lock" :disabled="calculationStatus(row.liveCalculationStatus)!==3" @click="lockDimension(row,dimension)">{{ t('assessmentTemplate.k26') }}</el-button>
              <el-button v-else-if="canPublish" link type="warning" :icon="Unlock" @click="unlockDimension(row,dimension)">{{ t('assessmentTemplate.k27') }}</el-button>
            </div>
          </div>
          <el-alert v-if="row.acceptedAppealCount && calculationStatus(row.calculationStatus)!==3" class="workflow-alert" type="warning" :closable="false" :title="t('assessmentTemplate.k28')" />
          <div class="actions">
            <el-button v-if="canEdit&&batchStatus(row.status)===1" type="primary" @click="changeStatus(row,2)">{{ t('assessmentTemplate.k29') }}</el-button>
            <el-button v-if="canEdit&&batchStatus(row.status)===2" type="warning" @click="changeStatus(row,3)">{{ t('assessmentTemplate.k30') }}</el-button>
            <el-button v-if="canEdit&&row.planPublishedAt&&![1,2].includes(calculationStatus(row.liveCalculationStatus))" :icon="Refresh" @click="calculateLive(row)">{{ t('assessmentTemplate.k31') }}</el-button>
            <el-button v-if="canEdit" :icon="Clock" @click="openSchedule(row)">{{ t('assessmentTemplate.k32') }}</el-button>
            <el-tooltip :disabled="!row.planPublishedAt||allDimensionsLocked(row)" :content="t('assessmentTemplate.k33')"><span><el-button v-if="canEdit&&batchStatus(row.status)>=3&&![1,2].includes(calculationStatus(row.calculationStatus))" :disabled="Boolean(row.planPublishedAt)&&!allDimensionsLocked(row)" @click="calculate(row)">{{batchStatus(row.status)===5?t('assessmentTemplate.k34'):batchStatus(row.status)===4?t('assessmentTemplate.k35'):t('assessmentTemplate.k36')}}</el-button></span></el-tooltip>
            <el-button v-if="canEdit&&calculationStatus(row.calculationStatus)===3&&(batchStatus(row.status)===3||(batchStatus(row.status)===4&&new Date(row.calculatedAt)>new Date(row.publicityStartsAt))||(batchStatus(row.status)===5&&new Date(row.calculatedAt)>new Date(row.publishedAt)))" type="success" @click="publicize(row)">{{batchStatus(row.status)===4?t('assessmentTemplate.k37'):batchStatus(row.status)===5?t('assessmentTemplate.k38'):t('assessmentTemplate.k39')}}</el-button>
            <el-button v-if="canPublish&&batchStatus(row.status)===4&&calculationStatus(row.calculationStatus)===3" type="success" :icon="Stamp" @click="publish(row)">{{ t('batchBusiness.k80') }}</el-button>
            <el-button v-if="row.liveCalculatedAt" :icon="DataAnalysis" @click="openLiveResults(row)">{{ t('assessmentTemplate.k40') }}</el-button>
            <el-button v-if="row.resultCount" :icon="DataAnalysis" @click="openResults(row)">{{ t('assessmentTemplate.k41') }}</el-button>
          </div>
          <el-alert v-if="row.calculationError" type="error" :closable="false" :title="row.calculationError" />
          <el-alert v-if="row.liveCalculationError" type="error" :closable="false" :title="t('assessmentTemplate.k84', { error: row.liveCalculationError })" />
        </article></div>
      </section>
      <section v-if="activeTab==='schemes'" class="panel"><div class="title"><div><h2>{{ t('batchBusiness.k47') }}</h2><p>{{ t('assessmentTemplate.k42') }}</p></div><el-button type="primary" :icon="Plus" @click="newScheme">{{ t('workflowBatch.k3') }}</el-button></div><el-table :data="schemes"><el-table-column prop="name" :label="t('batchBusiness.k51')" min-width="200"/><el-table-column prop="version" :label="t('appUpdates.version')" width="80"/><el-table-column prop="collegeName" :label="t('equivalency.scope')"/><el-table-column :label="t('batchBusiness.k52')" min-width="300"><template #default="{row}"><el-tag v-for="x in row.dimensions" :key="x.id" class="dimension-tag">{{ x.name }} {{ x.weight }}%</el-tag></template></el-table-column><el-table-column :label="t('businessLabels.status')" width="100"><template #default="{row}">{{ row.status==='Published'||row.status===2?t('teachingMonitoring.published'):t('adjustmentBatch.k4') }}</template></el-table-column><el-table-column :label="t('businessLabels.actions')" width="190"><template #default="{row}"><template v-if="row.status==='Draft'||row.status===1"><el-button link @click="editScheme(row)">{{ t('businessLabels.edit') }}</el-button><el-button link type="primary" @click="publishScheme(row)">{{ t('businessLabels.publish') }}</el-button><el-button link type="danger" @click="deleteScheme(row)">{{ t('businessLabels.delete') }}</el-button></template></template></el-table-column></el-table></section>
      <section v-if="activeTab==='reviews'" class="panel">
        <div class="title"><div><h2>{{ t('assessmentTemplate.k43') }}</h2><p>{{ t('assessmentTemplate.k44') }}</p></div><div class="search"><el-input v-model="pendingKeyword" :placeholder="t('batchBusiness.k53')" clearable @keyup.enter="pendingPage=1;load()"/><el-button @click="pendingPage=1;load()">{{ t('businessLabels.search') }}</el-button></div></div>
        <el-table :data="pending"><el-table-column prop="studentNumber" :label="t('businessLabels.studentNumber')"/><el-table-column prop="name" :label="t('businessLabels.name')"/><el-table-column prop="className" :label="t('businessLabels.class')"/><el-table-column prop="title" :label="t('batchBusiness.k54')" min-width="180"/><el-table-column :label="t('batchBusiness.k55')"><template #default="{row}">{{row.category}} · {{row.level}}</template></el-table-column><el-table-column prop="claimedScore" :label="t('batchBusiness.k45')" width="80"/><el-table-column :label="t('businessLabels.status')" width="140"><template #default="{row}">{{declarationStatusLabels[row.status]}}</template></el-table-column><el-table-column :label="t('batchBusiness.k56')" width="80"><template #default="{row}"><el-popover trigger="click" width="340"><template #reference><el-button link type="primary">{{ t('dashboard.admin.view') }}</el-button></template><p class="evidence-copy">{{row.evidenceDescription || t('assessmentTemplate.k45')}}</p><el-link v-if="row.evidenceUrl" :href="row.evidenceUrl" target="_blank" type="primary">{{ t('assessmentTemplate.k46') }}</el-link></el-popover></template></el-table-column><el-table-column :label="t('businessLabels.actions')" width="200"><template #default="{row}"><el-button link type="primary" @click="$router.push({ path: '/approvals', query: { progressType: 'AssessmentDeclaration', progressId: row.id } })">{{ t('approvalProgress.title') }}</el-button><el-button link type="success" @click="review(row,true)">{{ t('businessLabels.approve') }}</el-button><el-button link type="danger" @click="review(row,false)">{{ t('businessLabels.reject') }}</el-button></template></el-table-column></el-table>
        <el-pagination v-model:current-page="pendingPage" :page-size="30" :total="pendingTotal" layout="prev, pager, next, total" @current-change="load"/>
      </section>
      <section v-if="activeTab==='results'" class="panel result-review">
        <div class="title"><div><h2>{{ selectedBatch?.name || t('batchBusiness.k49') }} <el-tag v-if="selectedBatch" :type="resultMode==='live'?'warning':'success'">{{ resultMode==='live'?t('assessmentTemplate.k47'):t('assessmentTemplate.k48') }}</el-tag></h2><p>{{ resultMode==='live'?t('assessmentTemplate.k49'):t('assessmentTemplate.k50') }}</p></div><div class="search"><el-input v-model="resultKeyword" :placeholder="t('batchBusiness.k57')" clearable @keyup.enter="reloadResults(1)"/><el-button :disabled="!selectedBatch" @click="reloadResults(1)">{{ t('businessLabels.search') }}</el-button><el-button :disabled="!selectedBatch" @click="exportResults">{{ t('businessLabels.exportFiltered') }}</el-button></div></div>
        <el-empty v-if="!selectedBatch" :description="t('assessmentTemplate.k51')"/>
        <template v-else>
          <div class="result-filter-bar">
            <el-select v-model="resultFilters.grade" clearable :placeholder="t('businessLabels.allGrades')" @change="onResultGradeChange"><el-option v-for="x in resultFilterOptions.grades" :key="x" :label="t('assessmentTemplate.k85', { year: x })" :value="x"/></el-select>
            <el-select v-model="resultFilters.collegeId" clearable :placeholder="t('businessLabels.allColleges')" @change="onResultCollegeChange"><el-option v-for="x in resultFilterOptions.colleges" :key="x.collegeId" :label="x.name" :value="x.collegeId"/></el-select>
            <el-select v-model="resultFilters.majorId" clearable :placeholder="t('businessLabels.allMajors')" @change="onResultMajorChange"><el-option v-for="x in resultMajors" :key="x.id" :label="x.name" :value="x.id"/></el-select>
            <el-select v-model="resultFilters.classId" clearable :placeholder="t('businessLabels.allClasses')"><el-option v-for="x in resultClasses" :key="x.id" :label="x.name" :value="x.id"/></el-select>
            <el-button type="primary" @click="reloadResults(1)">{{ t('assessmentTemplate.k52') }}</el-button><el-button @click="resetResultFilters">{{ t('businessLabels.reset') }}</el-button>
          </div>
          <el-alert v-if="resultMode==='live'" class="workflow-alert" type="warning" :closable="false" :title="t('assessmentTemplate.k53')"/>
          <el-table :data="results">
            <el-table-column v-if="resultMode==='live'" type="expand" width="48"><template #default="{row}"><div class="live-detail-list"><div v-for="detail in row.details" :key="detail.id"><span><b>{{ detail.name }}</b><small>{{ detail.explanation }}</small></span><span>{{ detail.rawScore ?? '—' }} × {{ detail.weight }}%</span><strong>{{ detail.weightedScore }}</strong><el-tag size="small" :type="detail.isLocked?'success':'info'">{{ detail.isLocked?t('assessmentTemplate.k77', { version: detail.lockVersion }):t('assessmentTemplate.k25') }}</el-tag></div></div></template></el-table-column>
            <el-table-column prop="studentNumber" :label="t('businessLabels.studentNumber')"/><el-table-column prop="name" :label="t('businessLabels.name')"/><el-table-column prop="className" :label="t('businessLabels.class')"/>
            <el-table-column :prop="resultMode==='live'?'estimatedTotalScore':'totalScore'" :label="resultMode==='live'?t('assessmentTemplate.k5'):t('batchBusiness.k166')"/>
            <template v-if="resultMode==='final'"><el-table-column prop="classRank" :label="t('academicOverview.columns.classRank')"/><el-table-column prop="majorRank" :label="t('academicOverview.columns.majorRank')"/><el-table-column prop="collegeRank" :label="t('academicOverview.columns.collegeRank')"/></template>
            <el-table-column v-else :label="t('batchBusiness.k58')" min-width="135"><template #default="{row}">{{ formatDate(row.calculatedAt) }}</template></el-table-column>
            <el-table-column :label="t('batchBusiness.k59')"><template #default="{row}"><el-tag :type="row.missingRequiredDimensionCount?'warning':'success'">{{row.missingRequiredDimensionCount?t('assessmentTemplate.k86', { count: row.missingRequiredDimensionCount }):t('assessmentTemplate.k54')}}</el-tag></template></el-table-column>
          </el-table>
          <el-pagination v-model:current-page="resultPage" :page-size="30" :total="resultTotal" layout="prev, pager, next, total" @current-change="reloadResults"/>
        </template>
      </section>
      <section v-if="activeTab==='appeals'" class="panel">
        <div class="title"><div><h2>{{ t('batchBusiness.k50') }}</h2><p>{{ t('assessmentTemplate.k55') }}</p></div><div class="search"><el-input v-model="appealKeyword" :placeholder="t('batchBusiness.k60')" clearable @keyup.enter="appealPage=1;load()"/><el-button @click="appealPage=1;load()">{{ t('businessLabels.search') }}</el-button></div></div>
        <el-table :data="appeals"><el-table-column prop="studentNumber" :label="t('businessLabels.studentNumber')"/><el-table-column prop="name" :label="t('businessLabels.name')"/><el-table-column prop="className" :label="t('businessLabels.class')"/><el-table-column prop="dimensionName" :label="t('batchBusiness.k61')"/><el-table-column prop="reason" :label="t('batchBusiness.k62')" min-width="260"/><el-table-column :label="t('businessLabels.status')"><template #default="{row}">{{row.status==='Submitted'||row.status===1?t('assessmentTemplate.k56'):row.status==='Approved'||row.status===2?t('assessmentTemplate.k57'):t('businessLabels.rejected')}}</template></el-table-column><el-table-column prop="reviewComment" :label="t('gradeAppeal.response')" min-width="180"/><el-table-column :label="t('businessLabels.actions')" width="220"><template #default="{row}"><el-button link type="primary" @click="$router.push({ path: '/approvals', query: { progressType: 'AssessmentAppeal', progressId: row.id } })">{{ t('approvalProgress.title') }}</el-button><template v-if="row.status==='Submitted'||row.status===1"><el-button link type="success" @click="reviewAppeal(row,true)">{{ t('assessmentTemplate.k57') }}</el-button><el-button link type="danger" @click="reviewAppeal(row,false)">{{ t('businessLabels.reject') }}</el-button></template></template></el-table-column></el-table>
        <el-pagination v-model:current-page="appealPage" :page-size="30" :total="appealTotal" layout="prev, pager, next, total" @current-change="load"/>
      </section>
    </template>

    <el-dialog v-model="schemeDialog" :title="editingSchemeId?t('assessmentTemplate.k58'):t('assessmentTemplate.k59')" width="980px"><el-form label-width="100px"><div class="form-grid"><el-form-item :label="t('batchBusiness.k8')"><el-input v-model="schemeForm.name"/></el-form-item><el-form-item :label="t('appUpdates.version')"><el-input-number v-model="schemeForm.version" :min="1"/></el-form-item><el-form-item :label="t('batchBusiness.k63')"><el-input-number v-model="schemeForm.publicityDays" :min="1" :max="30"/></el-form-item><el-form-item :label="t('batchBusiness.k64')"><el-tag :type="weightTotal===100?'success':'danger'">{{weightTotal}}%</el-tag></el-form-item></div><div class="subhead"><h3>{{ t('assessmentTemplate.k60') }}</h3><el-button link type="primary" @click="addDimension">{{ t('evaluationBatch.k43') }}</el-button></div><el-table :data="schemeForm.dimensions"><el-table-column :label="t('baseData.code')" width="130"><template #default="{row}"><el-input v-model="row.code"/></template></el-table-column><el-table-column :label="t('batchBusiness.k65')"><template #default="{row}"><el-input v-model="row.name"/></template></el-table-column><el-table-column :label="t('batchBusiness.k66')"><template #default="{row}"><el-select v-model="row.sourceType"><el-option v-for="x in sourceOptions" :key="x.value" :label="x.label" :value="x.value"/></el-select></template></el-table-column><el-table-column :label="t('batchBusiness.k67')" width="130"><template #default="{row}"><el-input-number v-model="row.weight" :min="0" :max="100"/></template></el-table-column><el-table-column :label="t('businessLabels.maxScore')" width="130"><template #default="{row}"><el-input-number v-model="row.maxScore" :min="1"/></template></el-table-column><el-table-column :label="t('batchBusiness.k68')" width="70"><template #default="{row}"><el-switch v-model="row.isRequired"/></template></el-table-column><el-table-column width="60"><template #default="{$index}"><el-button link type="danger" @click="removeDimension($index)">{{ t('assessmentTemplate.k61') }}</el-button></template></el-table-column></el-table><div class="subhead"><h3>{{ t('assessmentTemplate.k62') }}</h3><el-button link type="primary" @click="addRule">{{ t('assessmentTemplate.k63') }}</el-button></div><el-table :data="schemeForm.rules"><el-table-column :label="t('batchBusiness.k69')"><template #default="{row}"><el-select v-model="row.dimensionCode"><el-option v-for="x in schemeForm.dimensions.filter((d:any)=>Number(d.sourceType)===5)" :key="x.code" :label="x.name" :value="x.code"/></el-select></template></el-table-column><el-table-column :label="t('batchBusiness.k9')"><template #default="{row}"><el-input v-model="row.category"/></template></el-table-column><el-table-column :label="t('batchBusiness.k44')"><template #default="{row}"><el-input v-model="row.level"/></template></el-table-column><el-table-column :label="t('batchBusiness.k70')"><template #default="{row}"><el-input-number v-model="row.score"/></template></el-table-column><el-table-column :label="t('batchBusiness.k71')"><template #default="{row}"><el-input-number v-model="row.categoryCap" :min="0"/></template></el-table-column><el-table-column width="60"><template #default="{$index}"><el-button link type="danger" @click="schemeForm.rules.splice($index,1)">{{ t('assessmentTemplate.k61') }}</el-button></template></el-table-column></el-table></el-form><template #footer><el-button @click="schemeDialog=false">{{ t('businessLabels.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="createScheme">{{ t('workflowBatch.k0') }}</el-button></template></el-dialog>
    <el-dialog v-model="batchDialog" :title="t('assessmentTemplate.k64')" width="820px">
      <el-form label-width="118px">
        <div class="form-grid">
          <el-form-item :label="t('batchBusiness.k47')"><el-select v-model="batchForm.schemeId" style="width:100%"><el-option v-for="x in schemes.filter(s=>s.status==='Published'||s.status===2)" :key="x.id" :label="`${x.name} v${x.version}`" :value="x.id"/></el-select></el-form-item>
          <el-form-item :label="t('batchBusiness.k4')"><el-input v-model="batchForm.name"/></el-form-item>
          <el-form-item :label="t('baseData.academicYear')"><el-input v-model="batchForm.academicYear" :placeholder="t('assessmentTemplate.k65')"/></el-form-item>
          <el-form-item :label="t('businessLabels.term')"><el-select v-model="batchForm.academicTermId" clearable style="width:100%"><el-option v-for="x in terms" :key="x.id" :label="x.name" :value="x.id"/></el-select></el-form-item>
        </div>
        <div class="subhead"><h3>{{ t('assessmentTemplate.k66') }}</h3><el-switch v-model="batchForm.liveEstimationEnabled" :active-text="t('assessmentTemplate.k67')"/></div>
        <div class="schedule-form">
          <el-form-item :label="t('batchBusiness.k72')"><el-date-picker v-model="batchForm.planPublishAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ" :placeholder="t('assessmentTemplate.k68')"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k73')"><el-date-picker v-model="batchForm.declarationOpenAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k74')"><el-date-picker v-model="batchForm.declarationCloseAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k75')"><el-date-picker v-model="batchForm.counselorDeadlineAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k76')"><el-date-picker v-model="batchForm.collegeDeadlineAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k77')"><el-date-picker v-model="batchForm.overallFreezeAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k78')"><el-date-picker v-model="batchForm.publicityStartAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k79')"><el-date-picker v-model="batchForm.publicityEndAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k80')"><el-date-picker v-model="batchForm.finalPublishAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
        </div>
        <el-alert v-if="selectedScheme" type="info" :closable="false" :title="t('assessmentTemplate.k87', { name: selectedScheme.name, version: selectedScheme.version })"/>
      </el-form>
      <template #footer><el-button @click="batchDialog=false">{{ t('businessLabels.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="createBatch">{{ t('assessmentTemplate.k69') }}</el-button></template>
    </el-dialog>
    <el-dialog v-model="scheduleDialog" :title="t('assessmentTemplate.k88', { name: scheduleTarget?.name ?? '' })" width="820px">
      <el-alert type="info" :closable="false" :title="t('assessmentTemplate.k70')"/>
      <el-form class="schedule-edit-form" label-width="118px">
        <div class="schedule-form">
          <el-form-item :label="t('batchBusiness.k72')"><el-date-picker v-model="scheduleForm.planPublishAt" :disabled="scheduleNodeCompleted(1)" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k73')"><el-date-picker v-model="scheduleForm.declarationOpenAt" :disabled="scheduleNodeCompleted(4)" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k74')"><el-date-picker v-model="scheduleForm.declarationCloseAt" :disabled="scheduleNodeCompleted(5)" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k75')"><el-date-picker v-model="scheduleForm.counselorDeadlineAt" :disabled="scheduleNodeCompleted(6)" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k76')"><el-date-picker v-model="scheduleForm.collegeDeadlineAt" :disabled="scheduleNodeCompleted(7)" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k77')"><el-date-picker v-model="scheduleForm.overallFreezeAt" :disabled="allDimensionsLocked(scheduleTarget)" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k78')"><el-date-picker v-model="scheduleForm.publicityStartAt" :disabled="scheduleNodeCompleted(9)" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k79')"><el-date-picker v-model="scheduleForm.publicityEndAt" :disabled="scheduleNodeCompleted(10)" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
          <el-form-item :label="t('batchBusiness.k80')"><el-date-picker v-model="scheduleForm.finalPublishAt" :disabled="scheduleNodeCompleted(11)" type="datetime" value-format="YYYY-MM-DDTHH:mm:ssZ"/></el-form-item>
        </div>
      </el-form>
      <template #footer><el-button @click="scheduleDialog=false">{{ t('businessLabels.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="saveSchedule">{{ t('assessmentTemplate.k71') }}</el-button></template>
    </el-dialog>
    <el-dialog v-model="declarationDialog" :title="editingDeclarationId?t('assessmentTemplate.k72'):t('assessmentTemplate.k6')" width="620px"><el-form label-width="100px"><el-form-item :label="t('batchBusiness.k46')"><el-select v-model="declarationForm.batchId" :disabled="Boolean(editingDeclarationId)" style="width:100%"><el-option v-for="x in collectingBatches" :key="x.id" :label="x.name" :value="x.id"/></el-select></el-form-item><el-form-item :label="t('batchBusiness.k81')"><el-select v-model="declarationForm.ruleId" style="width:100%"><el-option v-for="x in declarationRules" :key="x.id" :label="t('assessmentTemplate.k89', { category: x.category, level: x.level, score: x.score })" :value="x.id"/></el-select></el-form-item><el-form-item :label="t('batchBusiness.k10')"><el-input v-model="declarationForm.title"/></el-form-item><el-form-item :label="t('batchBusiness.k82')"><el-date-picker v-model="declarationForm.occurredOn" type="date" value-format="YYYY-MM-DD"/></el-form-item><el-form-item :label="t('batchBusiness.k83')"><el-input v-model="declarationForm.evidenceDescription" type="textarea" :rows="3" :placeholder="t('assessmentTemplate.k73')"/></el-form-item><el-form-item :label="t('batchBusiness.k84')"><el-input v-model="declarationForm.evidenceUrl" :placeholder="t('assessmentTemplate.k74')"/></el-form-item><el-alert type="info" :closable="false" :title="t('batchBusiness.k85')"/></el-form><template #footer><el-button @click="declarationDialog=false">{{ t('businessLabels.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="createDeclaration">{{ t('workflowBatch.k0') }}</el-button></template></el-dialog>
    <el-dialog v-model="appealDialog" :title="t('batchBusiness.k86')" width="560px"><el-input v-model="appealForm.reason" type="textarea" :rows="5" maxlength="1000" show-word-limit :placeholder="t('batchBusiness.k87')"/><template #footer><el-button @click="appealDialog=false">{{ t('businessLabels.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="submitAppeal">{{ t('attendanceBatch.k18') }}</el-button></template></el-dialog>
  </main>
</template>

<style scoped>
.assessment-page{padding:24px;max-width:1500px;margin:auto;color:#172033}.hero{display:flex;justify-content:space-between;align-items:center;padding:30px 34px;border-radius:20px;background:linear-gradient(135deg,#102a43,#15616d 60%,#2c7a7b);color:white;box-shadow:0 18px 45px #0f3d4a2b}.hero span{font-size:11px;letter-spacing:.22em;color:#9fe7dc}.hero h1{margin:7px 0;font-size:30px}.hero p{margin:0;color:#d8f4ef}.hero-score{width:130px;height:108px;border:1px solid #ffffff38;border-radius:18px;background:#ffffff15;display:grid;place-items:center}.hero-score svg{width:24px}.hero-score b{font-size:30px;line-height:1}.hero-score small{color:#d8f4ef}.toolbar{display:flex;gap:10px;margin:20px 0}.panel{background:white;border:1px solid #e5eaf0;border-radius:16px;padding:20px;margin-top:18px;box-shadow:0 8px 25px #102a430d}.title{display:flex;justify-content:space-between;gap:20px;align-items:center;margin-bottom:18px}.title h2{margin:0 0 5px}.title p{margin:0;color:#667085}.result-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(460px,1fr));gap:18px;margin-top:20px}.result-card,.batch-grid article{background:white;border:1px solid #e0e8ed;border-radius:16px;padding:20px;box-shadow:0 8px 25px #102a430d}.result-head,.batch-top{display:flex;justify-content:space-between;align-items:flex-start}.result-head h2{margin:4px 0}.result-head strong{font-size:40px;color:#087f5b}.rank-row{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;margin:14px 0}.rank-row span,.metrics span{background:#f1f7f6;padding:10px;border-radius:8px;text-align:center}.dimension-row{display:grid;grid-template-columns:1fr auto 54px auto;align-items:center;gap:12px;padding:12px 0;border-top:1px solid #eef2f4}.dimension-row div{display:flex;flex-direction:column}.dimension-row small{color:#667085;margin-top:3px}.workbench-tabs{margin-top:20px}.batch-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(360px,1fr));gap:14px}.batch-grid h3{margin:13px 0 5px}.batch-grid p{color:#667085}.stage-track{display:grid;grid-template-columns:repeat(5,1fr);position:relative;margin:18px 0 12px;color:#82909f;font-size:12px;text-align:center}.stage-track:before,.stage-track:after{content:"";position:absolute;top:5px;left:10%;right:10%;height:2px;background:#dce6e9}.stage-track:after{right:auto;background:#168276;width:0}.stage-track[data-stage="2"]:after{width:20%}.stage-track[data-stage="3"]:after{width:40%}.stage-track[data-stage="4"]:after{width:60%}.stage-track[data-stage="5"]:after{width:80%}.stage-track span{position:relative;padding-top:17px;z-index:1}.stage-track span:before{content:"";position:absolute;top:0;left:50%;width:10px;height:10px;transform:translateX(-50%);border-radius:50%;background:#dce6e9;box-shadow:0 0 0 3px white}.stage-track[data-stage="1"] span:nth-child(-n+1):before,.stage-track[data-stage="2"] span:nth-child(-n+2):before,.stage-track[data-stage="3"] span:nth-child(-n+3):before,.stage-track[data-stage="4"] span:nth-child(-n+4):before,.stage-track[data-stage="5"] span:nth-child(-n+5):before{background:#168276}.metrics{display:grid;grid-template-columns:repeat(4,1fr);gap:8px;margin:14px 0}.metrics span{min-width:0}.metrics span.urgent{background:#fff4e6;color:#b54708}.metrics b{display:block;font-size:20px}.workflow-alert{margin:12px 0}.actions{display:flex;flex-wrap:wrap;gap:8px}.dimension-tag{margin:2px}.search{display:flex;gap:8px}.form-grid{display:grid;grid-template-columns:1fr 1fr;gap:0 18px}.subhead{display:flex;align-items:center;justify-content:space-between;margin-top:12px}.el-pagination{margin-top:18px;justify-content:flex-end}@media(max-width:760px){.assessment-page{padding:12px}.hero{padding:22px}.hero-score{display:none}.result-grid{grid-template-columns:1fr}.dimension-row{grid-template-columns:1fr auto}.form-grid{grid-template-columns:1fr}.title{align-items:flex-start;flex-direction:column}.search{width:100%}.batch-grid{grid-template-columns:1fr}.metrics{grid-template-columns:repeat(2,1fr)}}
.live-card{border-color:#8fd4ca;background:linear-gradient(180deg,#f4fffc,#fff 30%);box-shadow:0 14px 35px #087f5b16}.eyebrow{font-size:12px;font-weight:700;color:#087f5b;letter-spacing:.08em}.pulse-dot{display:inline-block;width:8px;height:8px;margin-right:7px;border-radius:50%;background:#15a37d;box-shadow:0 0 0 5px #15a37d1f}.next-node{display:flex;align-items:center;gap:7px;margin:14px 0;padding:10px 12px;border-radius:10px;background:#eaf8f5;color:#17685f;font-size:13px}.next-node svg{width:16px}.schedule-strip{display:flex;gap:12px;overflow-x:auto;padding:12px 2px;border-top:1px solid #edf2f4;border-bottom:1px solid #edf2f4}.schedule-strip>div{display:grid;grid-template-columns:8px max-content;column-gap:6px;min-width:max-content}.schedule-strip i{width:8px;height:8px;margin-top:4px;border-radius:50%;background:#ccd7dc}.schedule-strip i.done{background:#168276}.schedule-strip span{font-size:12px;color:#344054}.schedule-strip b{grid-column:2;font-size:11px;font-weight:500;color:#84919d}.lock-board{margin:14px 0;border:1px solid #dce9e7;border-radius:12px;overflow:hidden}.lock-board-title,.lock-row{display:flex;align-items:center;gap:10px;padding:10px 12px}.lock-board-title{justify-content:space-between;background:#f1f8f7}.lock-board-title span{display:flex;align-items:center;gap:7px;font-weight:700;color:#175f58}.lock-board-title svg{width:16px}.lock-board-title small{color:#617571}.lock-row{border-top:1px solid #e8efee}.lock-row>div{display:flex;flex:1;flex-direction:column}.lock-row small{margin-top:2px;color:#7b8794}.schedule-form{display:grid;grid-template-columns:repeat(3,1fr);gap:0 12px}.schedule-form :deep(.el-date-editor){width:100%}@media(max-width:900px){.schedule-form{grid-template-columns:1fr 1fr}}@media(max-width:760px){.schedule-form{grid-template-columns:1fr}.lock-row{align-items:flex-start}.schedule-strip{margin-inline:-4px}}
.live-detail-list{padding:8px 18px 14px 48px}.live-detail-list>div{display:grid;grid-template-columns:minmax(220px,1fr) auto 70px 100px;align-items:center;gap:16px;padding:11px 0;border-bottom:1px solid #edf1f3}.live-detail-list>div>span:first-child{display:flex;flex-direction:column}.live-detail-list small{margin-top:3px;color:#667085}.live-detail-list strong{color:#087f5b}@media(max-width:760px){.live-detail-list{padding-left:12px}.live-detail-list>div{grid-template-columns:1fr auto}.live-detail-list>div>span:first-child{grid-column:1/-1}}
.result-filter-bar{display:grid;grid-template-columns:repeat(4,minmax(150px,1fr)) auto auto;gap:10px;margin:0 0 16px;padding:14px;border:1px solid #e3ebe9;border-radius:12px;background:#f7faf9}@media(max-width:1100px){.result-filter-bar{grid-template-columns:repeat(2,1fr) auto auto}}@media(max-width:760px){.result-filter-bar{grid-template-columns:1fr 1fr}.result-filter-bar .el-button{margin-left:0}}
</style>
