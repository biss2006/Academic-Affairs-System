<script setup lang="ts">
import CustomExportDialog from '../components/CustomExportDialog.vue'
import { getDisplayLocale } from '../i18n'
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
import { computed, onMounted, reactive, ref } from 'vue'
import { Check, Download, EditPen, Refresh, Search } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import { useAuthStore } from '../stores/auth'
import { academicTermLabel, academicTermOptionClass, defaultAcademicTermId } from '../utils/academicTerms'

const auth = useAuthStore()
const isWarningManager = computed(() => auth.user?.roles.some(r => ['SuperAdmin', 'AcademicAdmin'].includes(r)) ?? false)
const isCounselor = computed(() => auth.user?.roles.includes('Counselor') && !auth.user?.roles.some(r => ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'].includes(r)))
const isStudent = computed(() => auth.user?.roles.includes('Student') && !auth.user?.roles.some(r => ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor'].includes(r)))

const terms = ref<any[]>([])
const termId = ref('')
const records = ref<any[]>([])
const myWarnings = ref<any[]>([])
const myRiskCases = ref<any[]>([])
const loading = ref(false)
const detecting = ref(false)
const filterType = ref('')
const recordKeyword = ref('')
const recordGrade = ref<number>()
const recordCollegeId = ref('')
const recordMajorId = ref('')
const recordClassId = ref('')
const recordFilterOptions = ref<any>({ grades: [], colleges: [], majors: [], classes: [] })
const recordsPage = ref(1)
const recordsCursors = ref<string[]>([])
const nextRecordsCursor = ref<string>()
const recordsHasMore = ref(false)
const recordsPageSize = 20
const recordMajors = computed(() => recordFilterOptions.value.majors.filter((item: any) => !recordCollegeId.value || item.collegeId === recordCollegeId.value))
const recordClasses = computed(() => recordFilterOptions.value.classes.filter((item: any) =>
  (!recordGrade.value || item.grade === recordGrade.value) &&
  (!recordMajorId.value ? !recordCollegeId.value || recordMajors.value.some((major: any) => major.id === item.majorId) : item.majorId === recordMajorId.value)))
const riskCases = ref<any[]>([])
const riskPage = ref(1)
const riskPageSize = 20
const riskTotal = ref(0)
const riskDialogVisible = ref(false)
const selectedRiskCase = ref<any>(null)
const riskEntry = reactive({ type: 1, content: '', occurredAt: '' })

function recordRequestParams(includePage = true) {
  return {
    academicTermId: termId.value || undefined,
    type: filterType.value || undefined,
    keyword: recordKeyword.value.trim() || undefined,
    grade: recordGrade.value || undefined,
    collegeId: recordCollegeId.value || undefined,
    majorId: recordMajorId.value || undefined,
    administrativeClassId: recordClassId.value || undefined,
    cursor: includePage ? recordsCursors.value.at(-1) : undefined,
    pageSize: includePage ? recordsPageSize : undefined,
  }
}

const typeLabels = computed<Record<number, string>>(() => ({ 1: t('warningsPage.failed'), 2: t('warningsPage.lowGpa'), 3: t('warningsPage.absence'), 4: t('warningsPage.delay') }))
const statusLabels = computed<Record<number, string>>(() => ({ 1: t('warningsPage.active'), 2: t('warningsPage.acknowledged'), 3: t('warningsPage.processed'), 4: t('warningsPage.ignored') }))

function tagType(type: number): 'danger' | 'warning' | 'info' {
  return type === 1 ? 'danger' : type === 2 ? 'warning' : 'info'
}
function thresholdUnit(type: number): string {
  if (type === 1) return t('warningsPage.failedUnit')
  if (type === 2) return t('warningsPage.gpaThreshold')
  if (type === 3) return t('warningsPage.absenceUnit')
  return t('warningsPage.cumulativeUnit')
}

const weekOptions = computed(() => [{ value: 0, label: t('warningsPage.daily') }, { value: 1, label: t('warningsPage.monday') }, { value: 2, label: t('warningsPage.tuesday') }, { value: 3, label: t('warningsPage.wednesday') }, { value: 4, label: t('warningsPage.thursday') }, { value: 5, label: t('warningsPage.friday') }, { value: 6, label: t('warningsPage.saturday') }, { value: 7, label: t('warningsPage.sunday') }])

const ruleRows = reactive([
  { type: 1 as number, name: t('businessDefaults.warnings.failedCredits'), threshold: 2, isEnabled: true, notifyStudent: true, notifyCounselor: true, description: '', autoCheckEnabled: false, checkDayOfWeek: 0, checkHour: 8, checkMinute: 0, lastCheckAt: null as string | null },
  { type: 2, name: t('businessDefaults.warnings.lowGpa'), threshold: 2, isEnabled: true, notifyStudent: true, notifyCounselor: true, description: '', autoCheckEnabled: false, checkDayOfWeek: 0, checkHour: 8, checkMinute: 0, lastCheckAt: null as string | null },
  { type: 3, name: t('businessDefaults.warnings.absences'), threshold: 3, isEnabled: true, notifyStudent: true, notifyCounselor: true, description: '', autoCheckEnabled: false, checkDayOfWeek: 0, checkHour: 8, checkMinute: 0, lastCheckAt: null as string | null },
  { type: 4, name: t('businessDefaults.warnings.delayedGraduation'), threshold: 5, isEnabled: true, notifyStudent: true, notifyCounselor: true, description: '', autoCheckEnabled: false, checkDayOfWeek: 0, checkHour: 8, checkMinute: 0, lastCheckAt: null as string | null },
])

async function load(resetRecordsPage = false) {
  if (resetRecordsPage) {
    recordsPage.value = 1
    recordsCursors.value = []
    nextRecordsCursor.value = undefined
  }
  loading.value = true
  try {
    if (isWarningManager.value && termId.value) {
      const serverRules = (await http.get('/warnings/rules', { params: { academicTermId: termId.value } })).data
      // Merge server values into reactive rows
      for (const row of ruleRows) {
        const sr = serverRules.find((r: any) => Number(r.type) === row.type)
        if (sr) {
          row.threshold = sr.threshold
          row.isEnabled = sr.isEnabled
          row.notifyStudent = sr.notifyStudent
          row.notifyCounselor = sr.notifyCounselor
          row.description = sr.description || ''
          row.autoCheckEnabled = sr.autoCheckEnabled
          row.checkDayOfWeek = sr.checkDayOfWeek
          row.checkHour = sr.checkHour
          row.checkMinute = sr.checkMinute
          row.lastCheckAt = sr.lastCheckAt
        }
      }
    }
    if (isWarningManager.value || isCounselor.value)
    {
      const [response, optionsResponse] = await Promise.all([
        http.get('/warnings/records', { params: recordRequestParams() }),
        http.get('/warnings/records/filter-options', { params: { academicTermId: termId.value || undefined } }),
      ])
      records.value = response.data.items
      recordsHasMore.value = response.data.hasMore
      nextRecordsCursor.value = response.data.nextCursor
      recordFilterOptions.value = optionsResponse.data
      const riskResponse = await http.get('/warnings/risk-cases', { params: { mineOnly: isCounselor.value, page: riskPage.value, pageSize: riskPageSize } })
      riskCases.value = riskResponse.data.items
      riskTotal.value = riskResponse.data.total
    }
    if (isStudent.value) {
      myWarnings.value = (await http.get('/warnings/my-warnings')).data
      myRiskCases.value = (await http.get('/warnings/my-risk-cases')).data
    }
  } catch (e) { ElMessage.error(apiErrorMessage(e)) } finally { loading.value = false }
}

function onRecordCollegeChange() {
  if (recordMajorId.value && !recordMajors.value.some((item: any) => item.id === recordMajorId.value)) recordMajorId.value = ''
  if (recordClassId.value && !recordClasses.value.some((item: any) => item.id === recordClassId.value)) recordClassId.value = ''
  load(true)
}

function onRecordMajorChange() {
  if (recordClassId.value && !recordClasses.value.some((item: any) => item.id === recordClassId.value)) recordClassId.value = ''
  load(true)
}

const exportDialog = ref<InstanceType<typeof CustomExportDialog>>()
async function openExportDialog() {
  try {
    const { data } = await http.get<string[]>('/warnings/records/export-columns')
    exportDialog.value?.open(data, t('warningsPage.exportFile'))
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function exportRecords(columns: number[], filename: string, format: string) {
  try {
    await downloadApiFile('/warnings/records/export.xlsx', t('warningsPage.exportFile'), { params: { ...recordRequestParams(false), columns: columns.join(','), format } }, filename)
  } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}

async function nextRecordsPage() {
  if (!nextRecordsCursor.value || loading.value) return
  recordsCursors.value.push(nextRecordsCursor.value)
  recordsPage.value++
  await load()
}

async function previousRecordsPage() {
  if (!recordsCursors.value.length || loading.value) return
  recordsCursors.value.pop()
  recordsPage.value--
  await load()
}

async function saveRules() {
  try {
    const payload = ruleRows.map(r => ({ type: r.type, name: r.name, threshold: r.threshold, isEnabled: r.isEnabled, notifyStudent: r.notifyStudent, notifyCounselor: r.notifyCounselor, description: r.description, autoCheckEnabled: r.autoCheckEnabled, checkDayOfWeek: r.checkDayOfWeek, checkHour: r.checkHour, checkMinute: r.checkMinute }))
    await http.put('/warnings/rules', payload, { params: { academicTermId: termId.value } })
    await load()
    ElMessage.success(t('warningsPage.rulesSaved'))
  } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}

async function detectWarnings() {
  try {
    await ElMessageBox.confirm(t('warningsPage.detectConfirm'), t('warningsPage.detectTitle'), { type: 'warning', confirmButtonText: t('warningsPage.detectStart') })
    detecting.value = true
    const res = await http.post('/warnings/detect', null, { params: { academicTermId: termId.value } })
    ElMessage.success(t('warningsPage.detected', { count: res.data.generated }))
    await load()
  } catch (e: any) { if (e !== 'cancel' && e !== 'close') ElMessage.error(apiErrorMessage(e)) } finally { detecting.value = false }
}

async function acknowledge(w: any) {
  try {
    const { value } = await ElMessageBox.prompt(t('warningsPage.acknowledgePrompt'), t('warningsPage.acknowledgeTitle'), { confirmButtonText: t('warningsPage.confirm'), inputType: 'textarea' })
    await http.post(`/warnings/${w.id}/acknowledge`, { comment: value || null }); ElMessage.success(t('warningsPage.acknowledged')); await load()
  } catch (e: any) { if (e !== 'cancel' && e !== 'close') ElMessage.error(apiErrorMessage(e)) }
}

async function openRiskCase(row: any) {
  try { selectedRiskCase.value = (await http.get(`/warnings/risk-cases/${row.id}`)).data; riskEntry.type = 1; riskEntry.content = ''; riskEntry.occurredAt = ''; riskDialogVisible.value = true }
  catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
async function saveRiskCase() {
  try {
    const c = selectedRiskCase.value
    await http.put(`/warnings/risk-cases/${c.id}`, { status: c.status, followUpDueDate: c.followUpDueDate, reviewDate: c.reviewDate || null })
    ElMessage.success(t('warningsPage.taskUpdated')); await load()
  } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
async function addRiskEntry() {
  if (!riskEntry.content.trim()) { ElMessage.warning(t('warningsPage.contentRequired')); return }
  try {
    await http.post(`/warnings/risk-cases/${selectedRiskCase.value.id}/entries`, { type: riskEntry.type, content: riskEntry.content, occurredAt: riskEntry.occurredAt || null })
    await openRiskCase(selectedRiskCase.value); await load(); ElMessage.success(t('warningsPage.entrySaved'))
  } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}

onMounted(async () => {
  try { terms.value = (await http.get('/base-data/terms')).data; termId.value = defaultAcademicTermId(terms.value) ?? ''; await load() }
  catch (e) { ElMessage.error(apiErrorMessage(e)) }
})
</script>

<template>
  <div class="page-stack warn-page">
    <section class="page-intro">
      <div><span class="section-kicker">{{ t('displayLabels.academicWarning') }}</span><h2>{{ isStudent ? t('warningsPage.studentTitle') : t('warningsPage.managerTitle') }}</h2><p>{{ isWarningManager ? t('warningsPage.managerDescription') : isCounselor ? t('warningsPage.counselorDescription') : t('warningsPage.studentDescription') }}</p></div>
      <div class="warn-intro-actions" style="display:flex;gap:8px;align-items:center">
        <el-select v-model="termId" clearable @change="load(true)" style="width:240px"><el-option v-for="t in terms" :key="t.id" :label="academicTermLabel(t)" :value="t.id" :class="academicTermOptionClass(t)" /></el-select>
        <el-button :icon="Refresh" @click="() => load()">{{ t('businessLabels.refresh') }}</el-button>
      </div>
    </section>

    <!-- Admin: Rule config -->
    <section v-if="isWarningManager && termId" class="warn-rules">
      <div class="warn-rule-heading" style="display:flex;justify-content:space-between;align-items:center;margin-bottom:12px">
        <h3 style="margin:0">{{ t('warningsPage.rulesTitle') }}</h3>
        <div>
          <el-button type="primary" @click="saveRules">{{ t('warningsPage.saveRules') }}</el-button>
          <el-button :icon="Search" :loading="detecting" type="warning" @click="detectWarnings">{{ t('warningsPage.runDetection') }}</el-button>
        </div>
      </div>
      <el-table :data="ruleRows" size="small">
        <el-table-column :label="t('businessLabels.type')" width="100"><template #default="{row}"><b>{{ row.name }}</b></template></el-table-column>
        <el-table-column :label="t('warningsPage.threshold')" width="160">
          <template #default="{row}">
            <el-input-number v-model="row.threshold" :min="1" :max="row.type===4?20:row.type===3?50:10" :precision="row.type===2?1:0" size="small" />
            <span style="margin-left:4px;font-size:12px;color:var(--muted)">{{ thresholdUnit(row.type) }}</span>
          </template>
        </el-table-column>
        <el-table-column :label="t('warningsPage.toggle')" width="200">
          <template #default="{row}">
            <el-switch v-model="row.isEnabled" size="small" :active-text="t('businessLabels.enabled')" style="margin-right:12px" />
          </template>
        </el-table-column>
        <el-table-column :label="t('notificationDelivery.notification')" width="180">
          <template #default="{row}">
            <el-checkbox v-model="row.notifyStudent" :disabled="!row.isEnabled">{{ t('warningsPage.student') }}</el-checkbox>
            <el-checkbox v-model="row.notifyCounselor" :disabled="!row.isEnabled" style="margin-left:8px">{{ t('graduationClearance.roleOptions.counselor') }}</el-checkbox>
          </template>
        </el-table-column>
        <el-table-column :label="t('warningsPage.autoDetection')" min-width="290">
          <template #default="{row}">
            <div style="display:flex;align-items:center;gap:6px;flex-wrap:wrap">
              <el-switch v-model="row.autoCheckEnabled" size="small" :disabled="!row.isEnabled" />
              <template v-if="row.autoCheckEnabled">
                <span style="font-size:11px">{{ t('warningsPage.every') }}</span>
                <el-select v-model="row.checkDayOfWeek" size="small" style="width:75px">
                  <el-option v-for="o in weekOptions" :key="String(o.value)" :label="o.label" :value="o.value" />
                </el-select>
                <el-input-number v-model="row.checkHour" :min="0" :max="23" size="small" :controls="false" style="width:56px" />
                <span style="font-size:11px">{{ t('warningsPage.hour') }}</span>
                <el-input-number v-model="row.checkMinute" :min="0" :max="59" size="small" :controls="false" style="width:56px" />
                <span style="font-size:11px">{{ t('warningsPage.minute') }}</span>
                <span v-if="row.lastCheckAt" style="font-size:10px;color:var(--muted)">{{ t('warningsPage.lastRun', { date: new Date(row.lastCheckAt).toLocaleString(getDisplayLocale()) }) }}</span>
              </template>
            </div>
          </template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.description')"><template #default="{row}"><el-input v-model="row.description" size="small" :placeholder="t('businessLabels.optional')" maxlength="300" /></template></el-table-column>
      </el-table>
    </section>

    <!-- Records -->
    <section v-if="isWarningManager || isCounselor" v-loading="loading" class="warn-records">
      <div class="warn-record-filters" style="display:flex;gap:12px;align-items:center;flex-wrap:wrap;margin-bottom:12px">
        <h3 style="margin:0">{{ t('warningsPage.recordsTitle') }}</h3>
        <el-select v-model="filterType" clearable :placeholder="t('businessLabels.allTypes')" @change="load(true)" style="width:140px"><el-option v-for="(v,k) in typeLabels" :key="k" :label="v" :value="Number(k)" /></el-select>
        <el-input v-model="recordKeyword" clearable :placeholder="t('warningsPage.studentSearch')" :prefix-icon="Search" style="width:180px" @keyup.enter="load(true)" @clear="load(true)" />
        <el-select v-model="recordGrade" clearable :placeholder="t('businessLabels.allGrades')" style="width:120px" @change="load(true)"><el-option v-for="item in recordFilterOptions.grades" :key="item" :label="t('warningsPage.grade', { year: item })" :value="item" /></el-select>
        <el-select v-model="recordCollegeId" clearable filterable :placeholder="t('businessLabels.allColleges')" style="width:160px" @change="onRecordCollegeChange"><el-option v-for="item in recordFilterOptions.colleges" :key="item.id" :label="item.name" :value="item.id" /></el-select>
        <el-select v-model="recordMajorId" clearable filterable :placeholder="t('businessLabels.allMajors')" style="width:160px" @change="onRecordMajorChange"><el-option v-for="item in recordMajors" :key="item.id" :label="item.name" :value="item.id" /></el-select>
        <el-select v-model="recordClassId" clearable filterable :placeholder="t('businessLabels.allClasses')" style="width:160px" @change="load(true)"><el-option v-for="item in recordClasses" :key="item.id" :label="item.name" :value="item.id" /></el-select>
        <el-button type="primary" :icon="Search" @click="load(true)">{{ t('businessLabels.search') }}</el-button>
        <el-button :icon="Download" @click="openExportDialog">{{ t('businessLabels.exportFiltered') }}</el-button>
      </div>
      <el-table :data="records" size="small" v-if="records.length">
        <el-table-column :label="t('warningsPage.student')" min-width="150"><template #default="{row}"><b>{{ row.studentName }}</b><span style="font-size:11px;color:var(--muted);margin-left:6px">{{ row.studentNumber }}</span></template></el-table-column>
        <el-table-column :label="t('warningsPage.organization')" min-width="210"><template #default="{row}"><span>{{ row.className }}</span><p style="margin:0;font-size:11px;color:var(--muted)">{{ t('warningsPage.grade', { year: row.grade }) }} · {{ row.collegeName }} · {{ row.majorName }}</p></template></el-table-column>
        <el-table-column :label="t('businessLabels.type')" width="100"><template #default="{row}"><el-tag size="small" :type="tagType(row.type)">{{ typeLabels[row.type] }}</el-tag></template></el-table-column>
        <el-table-column :label="t('warningsPage.details')" min-width="200"><template #default="{row}"><span>{{ row.triggerValue }}</span><p style="margin:0;font-size:11px;color:var(--muted)">{{ row.detail }}</p></template></el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="100"><template #default="{row}"><el-tag size="small" :type="row.status===1?'danger':row.status===2?'success':'info'">{{ statusLabels[row.status] }}</el-tag></template></el-table-column>
      </el-table>
      <div v-if="recordsCursors.length || recordsHasMore" class="table-pagination cursor-pager">
        <el-button :disabled="!recordsCursors.length || loading" @click="previousRecordsPage">{{ t('businessLabels.previous') }}</el-button>
        <span>{{ t('warningsPage.page', { page: recordsPage }) }}</span>
        <el-button type="primary" :disabled="!recordsHasMore || loading" @click="nextRecordsPage">{{ t('businessLabels.next') }}</el-button>
      </div>
      <el-empty v-if="!records.length" :description="t('warningsPage.emptyRecords')" />
    </section>

    <section v-if="isWarningManager || isCounselor" class="risk-tasks">
      <div class="risk-head"><div><h3>{{ t('warningsPage.riskTitle') }}</h3><p>{{ t('warningsPage.privacyHint') }}</p></div><el-tag type="danger">{{ t('warningsPage.pendingCount', { count: riskCases.filter(x => x.status !== 4).length }) }}</el-tag></div>
      <el-table :data="riskCases" size="small">
        <el-table-column :label="t('warningsPage.student')" min-width="140"><template #default="{row}"><b>{{ row.studentName }}</b><small>{{ row.studentNumber }}</small></template></el-table-column>
        <el-table-column :label="t('warningsPage.warningType')" width="110"><template #default="{row}">{{ typeLabels[row.warningType] }}</template></el-table-column>
        <el-table-column :label="t('warningsPage.followUpDue')" width="120"><template #default="{row}">{{ row.followUpDueDate }}</template></el-table-column>
        <el-table-column :label="t('warningsPage.reviewDate')" width="120"><template #default="{row}">{{ row.reviewDate || t('warningsPage.unset') }}</template></el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="110"><template #default="{row}">{{ ['',t('warningsPage.pendingFollowUp'),t('warningsPage.inProgress'),t('warningsPage.pendingReview'),t('warningsPage.closed')][row.status] }}</template></el-table-column>
        <el-table-column :label="t('businessLabels.actions')" width="110"><template #default="{row}"><el-button size="small" type="primary" :icon="EditPen" @click="openRiskCase(row)">{{ t('warningsPage.intervene') }}</el-button></template></el-table-column>
      </el-table>
      <el-pagination v-if="riskTotal > riskPageSize" v-model:current-page="riskPage" :page-size="riskPageSize" :total="riskTotal" layout="total, prev, pager, next" @current-change="load()" />
      <el-empty v-if="!riskCases.length" :description="t('warningsPage.emptyTasks')" :image-size="70" />
    </section>

    <!-- Student -->
    <section v-if="isStudent" v-loading="loading" class="warn-mine">
      <article v-for="w in myWarnings" :key="w.id" class="warn-card" :class="{ active: w.status===1 }">
        <div><el-tag size="small" :type="(w.type===1?'danger':w.type===2?'warning':'info') as 'danger'|'warning'|'info'">{{ typeLabels[w.type] }}</el-tag></div>
        <div class="warn-body"><b>{{ w.detail }}</b><small>{{ new Date(w.createdAt).toLocaleString(getDisplayLocale()) }}</small></div>
        <div class="warn-status">
          <el-tag size="small" :type="w.status===1?'danger':w.status===2?'success':'info'">{{ statusLabels[w.status] }}</el-tag>
          <el-button v-if="w.status===1" size="small" type="primary" :icon="Check" @click="acknowledge(w)">{{ t('businessLabels.confirm') }}</el-button>
        </div>
      </article>
      <el-empty v-if="!myWarnings.length" :description="t('warningsPage.emptyWarnings')" />
      <section v-if="myRiskCases.length" class="my-risk-progress">
        <div><h3>{{ t('warningsPage.mySupport') }}</h3><p>{{ t('warningsPage.mySupportHint') }}</p></div>
        <article v-for="riskCase in myRiskCases" :key="riskCase.id" class="my-risk-case">
          <div class="risk-case-dates"><span>{{ t('warningsPage.followUpValue', { date: riskCase.followUpDueDate }) }}</span><span>{{ t('warningsPage.reviewValue', { date: riskCase.reviewDate || t('warningsPage.unscheduled') }) }}</span></div>
          <el-timeline><el-timeline-item v-for="entry in riskCase.entries" :key="entry.id" :timestamp="new Date(entry.occurredAt).toLocaleString(getDisplayLocale())"><b>{{ ['',t('warningsPage.interview'),t('warningsPage.support'),t('warningsPage.reviewEntry')][entry.type] }}</b><p>{{ entry.content }}</p><small>{{ t('warningsPage.recordedBy', { name: entry.recordedByName }) }}</small></el-timeline-item></el-timeline>
          <el-empty v-if="!riskCase.entries.length" :description="t('warningsPage.emptyEntries')" :image-size="55" />
        </article>
      </section>
    </section>
  </div>
  <el-dialog v-model="riskDialogVisible" :title="t('warningsPage.riskDialog')" width="680px" destroy-on-close>
    <template v-if="selectedRiskCase">
      <p class="risk-warning"><b>{{ selectedRiskCase.studentName }}</b>（{{ selectedRiskCase.studentNumber }}） · {{ selectedRiskCase.warningDetail }}</p>
      <el-form label-width="90px" class="risk-form"><el-form-item :label="t('warningsPage.followUpStatus')"><el-select v-model="selectedRiskCase.status"><el-option :value="1" :label="t('warningsPage.pendingFollowUp')"/><el-option :value="2" :label="t('warningsPage.inProgress')"/><el-option :value="3" :label="t('warningsPage.pendingReview')"/><el-option :value="4" :label="t('warningsPage.closed')"/></el-select></el-form-item><el-form-item :label="t('warningsPage.followUpDue')"><el-date-picker v-model="selectedRiskCase.followUpDueDate" type="date" value-format="YYYY-MM-DD" /></el-form-item><el-form-item :label="t('warningsPage.reviewDate')"><el-date-picker v-model="selectedRiskCase.reviewDate" type="date" clearable value-format="YYYY-MM-DD" /></el-form-item><el-form-item><el-button type="primary" @click="saveRiskCase">{{ t('warningsPage.saveTask') }}</el-button></el-form-item></el-form>
      <el-divider>{{ t('warningsPage.addEntry') }}</el-divider>
      <el-form label-width="90px"><el-form-item :label="t('warningsPage.entryType')"><el-radio-group v-model="riskEntry.type"><el-radio :value="1">{{ t('warningsPage.interview') }}</el-radio><el-radio :value="2">{{ t('warningsPage.support') }}</el-radio><el-radio :value="3">{{ t('warningsPage.reviewEntry') }}</el-radio></el-radio-group></el-form-item><el-form-item :label="t('warningsPage.occurredAt')"><el-date-picker v-model="riskEntry.occurredAt" type="datetime" clearable value-format="YYYY-MM-DDTHH:mm:ss" /></el-form-item><el-form-item :label="t('warningsPage.content')"><el-input v-model="riskEntry.content" type="textarea" maxlength="2000" show-word-limit :rows="4" :placeholder="t('warningsPage.entryPlaceholder')" /></el-form-item><el-form-item><el-button type="primary" @click="addRiskEntry">{{ t('businessLabels.saveRecords') }}</el-button></el-form-item></el-form>
      <el-divider>{{ t('warningsPage.history') }}</el-divider><el-timeline><el-timeline-item v-for="entry in selectedRiskCase.entries" :key="entry.id" :timestamp="new Date(entry.occurredAt).toLocaleString(getDisplayLocale())"><b>{{ ['',t('warningsPage.interview'),t('warningsPage.support'),t('warningsPage.reviewEntry')][entry.type] }}</b> · {{ entry.recordedByName }}<p>{{ entry.content }}</p></el-timeline-item></el-timeline>
    </template>
  </el-dialog>
  <CustomExportDialog ref="exportDialog" @export="exportRecords" />
</template>

<style scoped>
.warn-rules { background:var(--surface); border:1px solid var(--line); border-radius:var(--radius-control); padding:16px 20px; margin-bottom:20px; }
.warn-records { background:var(--surface); border:1px solid var(--line); border-radius:var(--radius-control); padding:16px 20px; }
.warn-mine { display:grid; gap:10px; }
.warn-card { display:flex; align-items:center; gap:14px; padding:14px 18px; background:var(--surface); border:1px solid var(--line); border-radius:var(--radius-card); }
.warn-card.active { border-left:4px solid #f56c6c; }
.warn-body { flex:1; }
.warn-body b { font-size:14px; display:block; margin-bottom:4px; }
.warn-body small { font-size:11px; color:var(--muted); }
.warn-status { display:flex; align-items:center; gap:8px; }
.risk-tasks { background:var(--surface); border:1px solid var(--line); border-radius:var(--radius-control); padding:16px 20px; margin-top:20px; }
.risk-head { display:flex; justify-content:space-between; align-items:flex-start; margin-bottom:12px; }.risk-head h3 { margin:0 0 4px; }.risk-head p { margin:0; font-size:12px; color:var(--muted); }.risk-tasks small { display:block; color:var(--muted); font-size:11px; }.risk-warning { background:#fff7e6; padding:10px 12px; border-radius:var(--radius-xs); }.risk-form { max-width:420px; }
.my-risk-progress { background:var(--surface); border:1px solid var(--line); border-radius:var(--radius-control); padding:16px 20px; }.my-risk-progress h3 { margin:0 0 4px; }.my-risk-progress > div > p { margin:0 0 14px; color:var(--muted); font-size:12px; }.my-risk-case { border-top:1px solid #f0f1f3; padding-top:14px; margin-top:14px; }.my-risk-case:first-of-type { border-top:0; padding-top:0; margin-top:0; }.risk-case-dates { display:flex; flex-wrap:wrap; gap:16px; margin-bottom:12px; font-size:12px; color:var(--muted); }.my-risk-case p { margin:4px 0; white-space:pre-wrap; }.my-risk-case small { color:var(--muted); }

@media (max-width: 600px) {
  .warn-rules,
  .warn-records,
  .risk-tasks,
  .my-risk-progress { padding: 14px; }
  .warn-intro-actions,
  .warn-rule-heading,
  .risk-head { width: 100%; align-items: stretch; flex-direction: column; }
  .warn-intro-actions > .el-select { width: 100% !important; }
  .warn-intro-actions > .el-button,
  .warn-rule-heading .el-button { min-height: 40px; margin-left: 0; }
  .warn-rule-heading > div:last-child { display: flex; flex-wrap: wrap; gap: 8px; }
  .warn-rule-heading > div:last-child .el-button { flex: 1 1 140px; margin-left: 0; }
  .warn-record-filters > .el-input,
  .warn-record-filters > .el-select { flex: 1 1 140px; width: auto !important; min-width: 0; }
  .warn-card { align-items: flex-start; flex-wrap: wrap; padding: 14px; }
  .warn-body { min-width: 0; flex: 1 1 180px; overflow-wrap: anywhere; }
  .warn-status { width: 100%; justify-content: flex-end; flex-wrap: wrap; }
}
</style>
