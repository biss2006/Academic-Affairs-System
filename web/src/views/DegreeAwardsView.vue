<script setup lang="ts">
import CustomExportDialog from '../components/CustomExportDialog.vue'
import { computed, onMounted, onUnmounted, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Check, Close, Download, Medal, Plus, Refresh, Stamp } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import { useAuthStore } from '../stores/auth'

const auth = useAuthStore()
const { locale, t } = useI18n()
const isStudent = computed(() => auth.user?.roles.includes('Student') ?? false)
const isPublisher = computed(() =>
  auth.user?.roles.some((role) => ['SuperAdmin', 'AcademicAdmin'].includes(role)) ?? false)
const loading = ref(false)
const batches = ref<any[]>([])
const selected = ref<any | null>(null)
const calculating = computed(() => ['Queued', 'Running'].includes(selected.value?.calculationStatus))
const calculationFailed = computed(() => selected.value?.calculationStatus === 'Failed')
const myResult = ref<any | null>(null)
const createDialog = ref(false)
const reviewDialog = ref(false)
const reviewTarget = ref<any | null>(null)
const keyword = ref('')
const conclusionFilter = ref('')
const grade = ref<number>()
const collegeId = ref('')
const majorId = ref('')
const administrativeClassId = ref('')
const colleges = ref<any[]>([])
const majors = ref<any[]>([])
const classes = ref<any[]>([])
const grades = computed(() => [...new Set(classes.value.map((item: any) => item.grade))].sort((a, b) => b - a))
const filteredMajors = computed(() => majors.value.filter((item: any) => !collegeId.value || item.collegeId === collegeId.value))
const filteredClasses = computed(() => classes.value.filter((item: any) =>
  (!grade.value || item.grade === grade.value) &&
  (!collegeId.value || filteredMajors.value.some((major: any) => major.id === item.majorId)) &&
  (!majorId.value || item.majorId === majorId.value)))
const resultPage = ref(1)
const resultCursors = ref<string[]>([])
const nextResultCursor = ref<string>()
const resultHasMore = ref(false)
const resultPageSize = 20
const resultRequestId = ref(0)
let filterTimer: ReturnType<typeof setTimeout> | undefined
const batchForm = reactive({
  name: t('businessDefaults.degreeAwards.batch'),
  graduationYear: 2030,
  enrollmentYear: 2026,
  degreeName: t('businessDefaults.degreeAwards.degreeName'),
  minimumGradePoint: 2,
  thesisRequirement: 'PublishedPassed',
  notes: '',
})
const reviewForm = reactive({ conclusion: 'NotGranted', comment: '' })
const conclusionLabel = (value: string) => t(`degreeAwards.conclusions.${value}`)
const resultItems = computed(() => selected.value?.results?.items ?? [])
const resultTotal = computed(() => selected.value?.results?.total ?? 0)
function dateText(value?: string) {
  if (!value) return '—'
  return new Intl.DateTimeFormat(locale.value, {
    year: 'numeric', month: '2-digit', day: '2-digit',
    hour: '2-digit', minute: '2-digit', hour12: false,
  }).format(new Date(value))
}
async function load() {
  const studentRequest = isStudent.value ? ++resultRequestId.value : undefined
  loading.value = true
  try {
    if (isStudent.value) {
      const { data } = await http.get('/degree-awards/my-result')
      if (studentRequest === resultRequestId.value) myResult.value = data
      return
    }
    const [batchResponse, collegeResponse, majorResponse, classResponse] = await Promise.all([
      http.get('/degree-awards/batches'), http.get('/base-data/colleges'), http.get('/base-data/majors'), http.get('/base-data/classes'),
    ])
    batches.value = batchResponse.data; colleges.value = collegeResponse.data; majors.value = majorResponse.data; classes.value = classResponse.data
    const batch = batches.value.find((x) => x.id === selected.value?.id) ?? batches.value[0]
    if (batch) await selectBatch(batch.id)
    else selected.value = null
  } catch (error) {
    if (studentRequest === undefined || studentRequest === resultRequestId.value) ElMessage.error(apiErrorMessage(error))
  } finally {
    if (studentRequest === undefined || studentRequest === resultRequestId.value) loading.value = false
  }
}
async function selectBatch(id: string) {
  resultPage.value = 1
  resultCursors.value = []
  nextResultCursor.value = undefined
  await loadBatch(id)
}
function resultFilterParams() {
  return {
    keyword: keyword.value.trim() || undefined,
    conclusion: conclusionFilter.value || undefined,
    grade: grade.value || undefined,
    collegeId: collegeId.value || undefined,
    majorId: majorId.value || undefined,
    administrativeClassId: administrativeClassId.value || undefined,
  }
}
async function loadBatch(id = selected.value?.id) {
  if (!id) return
  const requestId = ++resultRequestId.value
  loading.value = true
  try {
    const response = await http.get(`/degree-awards/batches/${id}`, {
      params: {
        cursor: resultCursors.value.at(-1),
        pageSize: resultPageSize,
        ...resultFilterParams(),
      },
    })
    if (requestId === resultRequestId.value) selected.value = response.data
    if (requestId === resultRequestId.value) {
      resultHasMore.value = response.data.results.hasMore
      nextResultCursor.value = response.data.results.nextCursor
    }
  } catch (error) {
    if (requestId === resultRequestId.value) ElMessage.error(apiErrorMessage(error))
  } finally {
    if (requestId === resultRequestId.value) loading.value = false
  }
}
const exportDialog = ref<InstanceType<typeof CustomExportDialog>>()
async function openExportDialog() {
  try {
    const { data } = await http.get<string[]>('/degree-awards/export-columns')
    exportDialog.value?.open(data, t('degreeAwards.exportFile'))
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function exportRows(columns: number[], filename: string, format: string) { try { await downloadApiFile(`/degree-awards/batches/${selected.value.id}/export.xlsx`, t('degreeAwards.exportFile'), { params: { ...resultFilterParams(), columns: columns.join(','), format } }, filename); ElMessage.success(t('degreeAwards.messages.exported')) } catch (error) { ElMessage.error(apiErrorMessage(error)) } }
function onCollegeChange() { majorId.value = ''; administrativeClassId.value = '' }
function onMajorChange() { administrativeClassId.value = '' }
async function removeBatch() { try { await ElMessageBox.confirm(t('degreeAwards.messages.deleteConfirm', { name: selected.value.name }), t('degreeAwards.deleteBatch'), { type: 'warning', confirmButtonText: t('degreeAwards.delete') }); await http.delete(`/degree-awards/batches/${selected.value.id}`); ElMessage.success(t('degreeAwards.messages.deleted')); await load() } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) } }

async function nextResultPage() { if (nextResultCursor.value && !loading.value) { resultCursors.value.push(nextResultCursor.value); resultPage.value++; await loadBatch() } }
async function previousResultPage() { if (resultCursors.value.length && !loading.value) { resultCursors.value.pop(); resultPage.value--; await loadBatch() } }
async function createBatch() {
  if (!batchForm.thesisRequirement) return ElMessage.warning(t('degreeAwards.thesis.chooseRequirement'))
  try {
    const response = await http.post('/degree-awards/batches', batchForm)
    createDialog.value = false
    await http.post(`/degree-awards/batches/${response.data.id}/calculate`)
    ElMessage.success(t('degreeAwards.messages.created'))
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}
async function calculate() {
  try {
    await ElMessageBox.confirm(t('degreeAwards.messages.recalculateConfirm'), t('degreeAwards.recalculateTitle'), {
      type: 'warning', confirmButtonText: t('degreeAwards.recalculate'),
    })
    await http.post(`/degree-awards/batches/${selected.value.id}/calculate`)
    ElMessage.success(t('degreeAwards.messages.recalculationQueued'))
    await load()
  } catch (error: any) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  }
}
function openReview(row: any) {
  reviewTarget.value = row
  reviewForm.conclusion = row.conclusion
  reviewForm.comment = row.reviewComment ?? ''
  reviewDialog.value = true
}
async function saveReview() {
  if (reviewForm.comment.trim().length < 5) {
    ElMessage.warning(t('degreeAwards.messages.commentRequired'))
    return
  }
  try {
    await http.put(`/degree-awards/results/${reviewTarget.value.id}`, reviewForm)
    reviewDialog.value = false
    ElMessage.success(t('degreeAwards.messages.reviewSaved'))
    await loadBatch()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}
async function publish() {
  try {
    await ElMessageBox.confirm(t('degreeAwards.messages.publishConfirm'), t('degreeAwards.publishTitle'), {
      type: 'warning', confirmButtonText: t('degreeAwards.confirmPublish'),
    })
    await http.post(`/degree-awards/batches/${selected.value.id}/publish`)
    await load()
    ElMessage.success(t('degreeAwards.messages.published'))
  } catch (error: any) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  }
}

watch([keyword, conclusionFilter, grade, collegeId, majorId, administrativeClassId], () => {
  resultPage.value = 1
  resultCursors.value = []
  nextResultCursor.value = undefined
  if (filterTimer) clearTimeout(filterTimer)
  filterTimer = setTimeout(() => loadBatch(), 300)
})

watch(locale, () => {
  if (isStudent.value) void load()
  else void loadBatch()
})

onUnmounted(() => {
  if (filterTimer) clearTimeout(filterTimer)
  resultRequestId.value++
})

onMounted(load)
</script>

<template>
  <div class="page-stack degree-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.degreeConferral') }}</span>
        <h2>{{ t(isStudent ? 'degreeAwards.studentTitle' : 'degreeAwards.managerTitle') }}</h2>
        <p>{{ t(isStudent ? 'degreeAwards.studentDescription' : 'degreeAwards.managerDescription') }}</p>
      </div>
      <el-button v-if="isPublisher && !isStudent" type="primary" :icon="Plus" @click="createDialog = true">{{ t('degreeAwards.newBatch') }}</el-button>
      <el-button v-else :icon="Refresh" @click="load">{{ t('degreeAwards.refresh') }}</el-button>
    </section>

    <template v-if="isStudent">
      <section v-if="myResult" class="degree-certificate" :class="{ granted: myResult.conclusion === 'Granted' }" v-loading="loading">
        <div class="degree-seal"><el-icon><Medal /></el-icon><span>{{ t('displayLabels.degreeConferral') }}</span></div>
        <div class="degree-copy">
          <span>{{ t('degreeAwards.classOf', { year: myResult.graduationYear }) }} · {{ myResult.batchName }}</span>
          <h3>{{ conclusionLabel(myResult.conclusion) }}</h3>
          <p>{{ t('degreeAwards.studentIdentity', { name: myResult.name, number: myResult.studentNumber, major: myResult.majorName }) }}</p>
          <dl><div><dt>{{ t('degreeAwards.degreeName') }}</dt><dd>{{ myResult.degreeName }}</dd></div><div><dt>{{ t('degreeAwards.averageGpa') }}</dt><dd>{{ myResult.averageGradePoint }}</dd></div><div><dt>{{ t('degreeAwards.minimum') }}</dt><dd>{{ myResult.minimumGradePoint }}</dd></div></dl>
          <footer><span>{{ t('degreeAwards.publishedAt', { date: dateText(myResult.publishedAt) }) }}</span><b>{{ myResult.reviewComment || myResult.exceptionReason || t('degreeAwards.meetsRules') }}</b></footer>
          <p v-if="myResult.thesisRequirement && myResult.thesisRequirement !== 'None'">{{ t('degreeAwards.thesis.snapshot', { status: t(`degreeAwards.thesis.status.${myResult.thesisStatus}`), score: myResult.thesisScore ?? '—' }) }}</p>
        </div>
      </section>
      <el-empty v-else v-loading="loading" :description="t('degreeAwards.emptyStudent')" />
    </template>

    <template v-else>
      <section class="degree-batch-strip">
        <button v-for="batch in batches" :key="batch.id" :class="{ active: selected?.id === batch.id }" @click="selectBatch(batch.id)">
          <span>{{ t('degreeAwards.classOf', { year: batch.graduationYear }) }} · {{ batch.degreeName }}</span><b>{{ batch.name }}</b>
          <small>{{ t('degreeAwards.batchCounts', { total: batch.resultCount, granted: batch.grantedCount }) }}</small><i>{{ t(batch.status === 'Published' ? 'degreeAwards.published' : 'degreeAwards.reviewing') }}</i>
        </button>
      </section>
      <section v-if="selected" class="degree-workbench" v-loading="loading">
        <header>
          <div><span>{{ t('displayLabels.conferralRegister') }}</span><h3>{{ selected.name }}</h3><p>{{ selected.degreeName }} · {{ t('degreeAwards.minimumGpa', { value: selected.minimumGradePoint }) }} · {{ t(calculationFailed ? 'degreeAwards.failed' : selected.calculationStatus === 'Queued' ? 'degreeAwards.queued' : selected.calculationStatus === 'Running' ? 'degreeAwards.running' : 'degreeAwards.calculatedAt', { date: dateText(selected.calculatedAt) }) }}</p></div>
          <div><el-button :icon="Download" @click="openExportDialog">{{ t('degreeAwards.export') }}</el-button><template v-if="selected.status === 'Draft' && isPublisher"><el-button :icon="Refresh" :disabled="calculating" @click="calculate">{{ t('degreeAwards.recalculate') }}</el-button><el-button type="danger" plain :disabled="calculating" @click="removeBatch">{{ t('degreeAwards.deleteBatch') }}</el-button><el-button type="primary" :icon="Stamp" :disabled="calculating || calculationFailed" @click="publish">{{ t('degreeAwards.publishResults') }}</el-button></template><el-tag v-else-if="selected.status === 'Published'" type="success" effect="plain">{{ t('degreeAwards.locked') }}</el-tag></div>
        </header>
        <el-alert v-if="calculationFailed" type="error" :closable="false" :title="selected.calculationError || t('degreeAwards.failed')" />
        <el-button v-if="isPublisher && (calculating || calculationFailed)" :icon="Refresh" @click="load">{{ t('degreeAwards.refresh') }}</el-button>
        <div class="degree-summary">
          <div><span>{{ t('degreeAwards.reviewed') }}</span><b>{{ selected.resultCount }}</b></div>
          <div><span>{{ conclusionLabel('Granted') }}</span><b>{{ selected.grantedCount }}</b></div>
          <div><span>{{ conclusionLabel('NotGranted') }}</span><b>{{ selected.notGrantedCount }}</b></div>
          <div><span>{{ t('degreeAwards.overrides') }}</span><b>{{ selected.overrideCount }}</b></div>
        </div>
        <el-alert v-if="selected.thesisRequirement && selected.thesisRequirement !== 'None'" :title="t('degreeAwards.thesis.snapshotHint')" type="info" :closable="false" />
        <div class="graduation-filter">
          <el-input v-model="keyword" clearable :placeholder="t('degreeAwards.searchPlaceholder')" />
          <el-select v-model="conclusionFilter" clearable :placeholder="t('degreeAwards.allConclusions')"><el-option :label="conclusionLabel('Granted')" value="Granted" /><el-option :label="conclusionLabel('NotGranted')" value="NotGranted" /></el-select>
          <el-select v-model="grade" clearable :placeholder="t('degreeAwards.allGrades')"><el-option v-for="item in grades" :key="item" :label="t('degreeAwards.grade', { value: item })" :value="item" /></el-select>
          <el-select v-model="collegeId" clearable filterable :placeholder="t('degreeAwards.allColleges')" @change="onCollegeChange"><el-option v-for="item in colleges" :key="item.id" :label="item.name" :value="item.id" /></el-select>
          <el-select v-model="majorId" clearable filterable :placeholder="t('degreeAwards.allMajors')" @change="onMajorChange"><el-option v-for="item in filteredMajors" :key="item.id" :label="item.name" :value="item.id" /></el-select>
          <el-select v-model="administrativeClassId" clearable filterable :placeholder="t('degreeAwards.allClasses')"><el-option v-for="item in filteredClasses" :key="item.id" :label="`${item.majorName} · ${item.name}`" :value="item.id" /></el-select>
          <span>{{ t('degreeAwards.totalRecords', { count: resultTotal }) }}</span>
        </div>
        <div class="degree-result-list">
          <article v-for="row in resultItems" :key="row.id">
            <div><span>{{ row.studentNumber }} · {{ row.className }}</span><h4>{{ row.name }}</h4><p>{{ row.majorName }}</p></div>
            <div><span>{{ t('degreeAwards.weightedGpa') }}</span><b>{{ row.averageGradePoint }}</b><small>{{ t('degreeAwards.batchRequirement', { value: selected.minimumGradePoint }) }}</small></div>
            <div class="degree-rule-note"><span>{{ t('degreeAwards.ruleExplanation') }}</span><b>{{ row.exceptionReason || t('degreeAwards.meetsEligibilityAndGpa') }}</b>
              <p v-if="selected.thesisRequirement && selected.thesisRequirement !== 'None'">{{ t('degreeAwards.thesis.snapshot', { status: t(`degreeAwards.thesis.status.${row.thesisStatus}`), score: row.thesisScore ?? '—' }) }}</p>
              <small v-if="row.thesisTitle">{{ row.thesisTitle }}</small>
            </div>
            <div class="degree-result-chip" :class="{ granted: row.conclusion === 'Granted' }"><el-icon><Check v-if="row.conclusion === 'Granted'" /><Close v-else /></el-icon><b>{{ conclusionLabel(row.conclusion) }}</b><small>{{ t(row.isOverridden ? 'degreeAwards.manualReview' : 'degreeAwards.ruleCalculation') }}</small></div>
            <el-button v-if="selected.status === 'Draft'" link type="primary" :disabled="calculating" @click="openReview(row)">{{ t('degreeAwards.manualReview') }}</el-button>
          </article>
          <el-empty v-if="!resultItems.length" :description="t('degreeAwards.emptyFiltered')" />
          <div v-if="resultCursors.length || resultHasMore" class="cursor-pager"><el-button :disabled="!resultCursors.length || loading" @click="previousResultPage">{{ t('degreeAwards.previous') }}</el-button><span>{{ t('degreeAwards.page', { value: resultPage }) }}</span><el-button type="primary" :disabled="!resultHasMore || loading" @click="nextResultPage">{{ t('degreeAwards.next') }}</el-button></div>
        </div>
      </section>
      <el-empty v-else v-loading="loading" :description="t('degreeAwards.emptyBatches')" />
    </template>

    <el-dialog v-model="createDialog" :title="t('degreeAwards.newBatch')" width="640px">
      <el-form label-position="top">
        <el-form-item :label="t('degreeAwards.batchName')"><el-input v-model="batchForm.name" /></el-form-item>
        <div class="form-grid three"><el-form-item :label="t('degreeAwards.graduationYear')"><el-input-number v-model="batchForm.graduationYear" :min="2000" :max="2200" /></el-form-item><el-form-item :label="t('degreeAwards.enrollmentYear')"><el-input-number v-model="batchForm.enrollmentYear" :min="2000" :max="2200" /></el-form-item><el-form-item :label="t('degreeAwards.degreeName')"><el-input v-model="batchForm.degreeName" /></el-form-item><el-form-item :label="t('degreeAwards.minimumGpaLabel')"><el-input-number v-model="batchForm.minimumGradePoint" :min="0" :max="5" :step="0.1" /></el-form-item></div>
        <el-form-item :label="t('degreeAwards.notes')"><el-input v-model="batchForm.notes" type="textarea" :rows="3" /></el-form-item>
        <el-form-item :label="t('degreeAwards.thesis.requirement')" required>
          <el-select v-model="batchForm.thesisRequirement" :placeholder="t('degreeAwards.thesis.chooseRequirement')">
            <el-option v-for="value in ['None', 'PublishedPassed', 'ArchivedPassed']" :key="value" :value="value" :label="t(`degreeAwards.thesis.requirements.${value}`)" />
          </el-select>
        </el-form-item>
      </el-form>
      <template #footer><el-button @click="createDialog=false">{{ t('degreeAwards.cancel') }}</el-button><el-button type="primary" @click="createBatch">{{ t('degreeAwards.createAndCalculate') }}</el-button></template>
    </el-dialog>
    <el-dialog v-model="reviewDialog" :title="t('degreeAwards.reviewTitle')" width="620px">
      <div v-if="reviewTarget" class="review-target"><span>{{ reviewTarget.studentNumber }}</span><b>{{ t('degreeAwards.reviewStudent', { name: reviewTarget.name, gpa: reviewTarget.averageGradePoint }) }}</b><p>{{ t('degreeAwards.ruleConclusion', { conclusion: conclusionLabel(reviewTarget.calculatedConclusion) }) }}</p></div>
      <el-form label-position="top"><el-form-item :label="t('degreeAwards.reviewConclusion')"><el-radio-group v-model="reviewForm.conclusion"><el-radio-button value="Granted">{{ conclusionLabel('Granted') }}</el-radio-button><el-radio-button value="NotGranted">{{ conclusionLabel('NotGranted') }}</el-radio-button></el-radio-group></el-form-item><el-form-item :label="t('degreeAwards.reviewComment')"><el-input v-model="reviewForm.comment" type="textarea" :rows="4" maxlength="500" show-word-limit /></el-form-item></el-form>
      <template #footer><el-button @click="reviewDialog=false">{{ t('degreeAwards.cancel') }}</el-button><el-button type="primary" @click="saveReview">{{ t('degreeAwards.saveReview') }}</el-button></template>
    </el-dialog>
  </div>
  <CustomExportDialog ref="exportDialog" @export="exportRows" />
</template>
