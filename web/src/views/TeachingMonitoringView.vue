<script setup lang="ts">
import CustomExportDialog from '../components/CustomExportDialog.vue'
import { getDisplayLocale } from '../i18n'
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
import { computed, onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { Bell, Check, DataAnalysis, Download, Refresh, Search, Setting, Warning } from '@element-plus/icons-vue'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import { useAuthStore } from '../stores/auth'
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from '../utils/academicTerms'

const router = useRouter()
const auth = useAuthStore()
const loading = ref(false)
const terms = ref<any[]>([])
const colleges = ref<any[]>([])
const items = ref<any[]>([])
const total = ref(0)
const summary = ref<any>({
  totalTaskCount: 0,
  grade: {},
  experiment: {},
})
const deadlineSummary = ref<any>(null)
const setting = ref<any>(null)
const trends = ref<any[]>([])
const settingDialog = ref(false)
const settingForm = reactive({ gradeDeadline: '', experimentGradeDeadline: '', reminderCooldownHours: 24 })
const filters = reactive({
  academicTermId: '',
  collegeId: '',
  keyword: '',
  attentionOnly: false,
  page: 1,
  pageSize: 20,
})

const canSelectCollege = computed(() =>
  auth.user?.roles.some((role) => ['SuperAdmin', 'AcademicAdmin', 'Leader'].includes(role)) ?? false,
)
const canConfigure = computed(() =>
  auth.user?.roles.some((role) => ['SuperAdmin', 'AcademicAdmin'].includes(role)) ?? false,
)

const gradeStatusLabels = computed<Record<string, string>>(() => ({
  Draft: t('teachingMonitoring.draft'),
  Submitted: t('teachingMonitoring.submitted'),
  Approved: t('teachingMonitoring.approved'),
  Published: t('teachingMonitoring.published'),
  Returned: t('teachingMonitoring.returned'),
}))

type TagType = 'success' | 'info' | 'warning' | 'primary' | 'danger'

function statusType(status?: string): TagType {
  return ({ Draft: 'info', Submitted: 'warning', Approved: 'success', Published: 'primary', Returned: 'danger' } as Record<string, TagType>)[status ?? ''] ?? 'info'
}

function percent(value?: number) {
  return Math.max(0, Math.min(100, Number(value ?? 0)))
}

function experimentStage(row: any): { label: string; type: TagType } {
  const progress = row.experiment
  if (!progress?.projectCount) return { label: t('teachingMonitoring.noProjects'), type: 'info' }
  if (progress.returnedSheetCount) return { label: t('teachingMonitoring.returnedCount', { count: progress.returnedSheetCount }), type: 'danger' }
  if (progress.publishedSheetCount === progress.projectCount) return { label: t('teachingMonitoring.allPublished'), type: 'primary' }
  if (progress.approvedSheetCount) return { label: t('teachingMonitoring.approvedCount', { count: progress.approvedSheetCount }), type: 'success' }
  if (progress.submittedSheetCount) return { label: t('teachingMonitoring.submittedCount', { count: progress.submittedSheetCount }), type: 'warning' }
  if (progress.sheetCount) return { label: t('teachingMonitoring.scoring'), type: 'info' }
  return { label: t('teachingMonitoring.noSheetShort'), type: 'info' }
}

function attentionReason(reason: string) {
  const fixed: Record<string, string> = {
    '课程成绩已退回': 'reasonGradeReturned', '已结课但课程成绩未发布': 'reasonGradeClosed',
    '实验成绩已退回': 'reasonLabReturned', '已结课但实验成绩未全部发布': 'reasonLabClosed',
  }
  if (fixed[reason]) return t(`teachingMonitoring.${fixed[reason]}`)
  const match = /^(课程|实验)成绩逾期 (\d+) 天$/.exec(reason)
  if (match) return t(`teachingMonitoring.${match[1] === '课程' ? 'reasonGradeOverdue' : 'reasonLabOverdue'}`, { count: Number(match[2]) })
  return reason
}

function dateTime(value?: string) {
  if (!value) return t('teachingMonitoring.noUpdate')
  return new Intl.DateTimeFormat(getDisplayLocale(), {
    month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit',
  }).format(new Date(value))
}

async function load() {
  loading.value = true
  try {
    const { data } = await http.get('/teaching-monitoring', {
      params: {
        academicTermId: filters.academicTermId || undefined,
        collegeId: filters.collegeId || undefined,
        keyword: filters.keyword.trim() || undefined,
        attentionOnly: filters.attentionOnly || undefined,
        page: filters.page,
        pageSize: filters.pageSize,
      },
    })
    items.value = data.items ?? []
    total.value = data.total ?? 0
    summary.value = data.summary ?? summary.value
    deadlineSummary.value = data.deadlineSummary ?? null
    setting.value = data.setting ?? null
    filters.page = data.page ?? filters.page
    filters.pageSize = data.pageSize ?? filters.pageSize
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function loadTrends() {
  trends.value = (await http.get('/teaching-monitoring/trends')).data ?? []
}

const exportDialog = ref<InstanceType<typeof CustomExportDialog>>()
async function openExportDialog() {
  try { const { data } = await http.get<string[]>('/teaching-monitoring/export-columns'); exportDialog.value?.open(data, t('teachingMonitoring.exportFile')) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function exportRows(columns: number[], filename: string, format: string) {
  try {
    await downloadApiFile('/teaching-monitoring/export', t('teachingMonitoring.exportFile'), { params: {
      academicTermId: filters.academicTermId || undefined,
      collegeId: filters.collegeId || undefined,
      keyword: filters.keyword.trim() || undefined,
      columns: columns.join(','), format,
    } }, filename)
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

function openSetting() {
  if (!setting.value) return
  settingForm.gradeDeadline = setting.value.gradeDeadline.slice(0, 16)
  settingForm.experimentGradeDeadline = setting.value.experimentGradeDeadline.slice(0, 16)
  settingForm.reminderCooldownHours = setting.value.reminderCooldownHours
  settingDialog.value = true
}

async function saveSetting() {
  try {
    await http.put(`/teaching-monitoring/settings/${filters.academicTermId}`, {
      gradeDeadline: new Date(settingForm.gradeDeadline).toISOString(),
      experimentGradeDeadline: new Date(settingForm.experimentGradeDeadline).toISOString(),
      reminderCooldownHours: settingForm.reminderCooldownHours,
    })
    settingDialog.value = false
    ElMessage.success(t('teachingMonitoring.saved'))
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function remind(row: any) {
  try {
    await http.post(`/teaching-monitoring/${row.id}/remind`, { kind: 'All', message: null })
    ElMessage.success(t('teachingMonitoring.reminded'))
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

function search() {
  filters.page = 1
  void load()
}

function reset() {
  filters.academicTermId = defaultAcademicTermId(terms.value) ?? ''
  filters.collegeId = ''
  filters.keyword = ''
  filters.attentionOnly = false
  search()
}

function openGrades(row: any) {
  router.push({ path: '/grades', query: row.grade?.sheetId
    ? { sheetId: row.grade.sheetId }
    : { keyword: row.taskNumber } })
}

function openExperimentGrades(row: any) {
  router.push({ path: '/experiment-grades', query: { keyword: row.taskNumber } })
}

onMounted(async () => {
  try {
    const requests: Promise<any>[] = [http.get('/base-data/terms')]
    if (canSelectCollege.value) requests.push(http.get('/base-data/colleges'))
    const [termResponse, collegeResponse] = await Promise.all(requests)
    terms.value = termResponse.data ?? []
    colleges.value = collegeResponse?.data ?? []
    filters.academicTermId = defaultAcademicTermId(terms.value) ?? ''
    await Promise.all([load(), loadTrends()])
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
})
</script>

<template>
  <main class="monitor-page">
    <header class="monitor-hero">
      <div>
        <span class="eyebrow">TEACHING OPERATIONS</span>
        <h1>{{ t('teachingMonitoring.title') }}</h1>
        <p>{{ t('teachingMonitoring.intro') }}</p>
      </div>
      <div class="hero-actions"><el-button :icon="Download" @click="openExportDialog">{{ t('businessLabels.export') }}</el-button><el-button :icon="Setting" v-if="canConfigure && filters.academicTermId" @click="openSetting">{{ t('teachingMonitoring.deadlines') }}</el-button><el-button :icon="Refresh" :loading="loading" @click="load">{{ t('teachingMonitoring.refresh') }}</el-button></div>
    </header>

    <section class="filter-panel">
      <el-select v-model="filters.academicTermId" clearable filterable :placeholder="t('businessLabels.allTerms')" @change="search">
        <el-option v-for="term in terms" :key="term.id" :label="academicTermLabel(term)" :value="term.id" :class-name="academicTermOptionClass(term)" />
      </el-select>
      <el-select v-if="canSelectCollege" v-model="filters.collegeId" clearable filterable :placeholder="t('businessLabels.allColleges')" @change="search">
        <el-option v-for="college in colleges" :key="college.id" :label="college.name" :value="college.id" />
      </el-select>
      <el-input v-model="filters.keyword" clearable :placeholder="t('teachingMonitoring.searchPlaceholder')" @keyup.enter="search">
        <template #prefix><el-icon><Search /></el-icon></template>
      </el-input>
      <el-checkbox v-model="filters.attentionOnly" border @change="search">{{ t('teachingMonitoring.attentionOnly') }}</el-checkbox>
      <el-button type="primary" :icon="Search" @click="search">{{ t('businessLabels.search') }}</el-button>
      <el-button @click="reset">{{ t('businessLabels.reset') }}</el-button>
    </section>

    <el-alert v-if="deadlineSummary" :type="deadlineSummary.courseOverdueCount || deadlineSummary.experimentOverdueCount ? 'warning' : 'success'" :closable="false" show-icon>
      <template #title>{{ t('teachingMonitoring.deadlineSummary', { grade: dateTime(deadlineSummary.gradeDeadline), experiment: dateTime(deadlineSummary.experimentGradeDeadline), courseCount: deadlineSummary.courseOverdueCount, experimentCount: deadlineSummary.experimentOverdueCount }) }}</template>
    </el-alert>

    <section class="summary-grid">
      <article class="summary-card total-card">
        <el-icon><DataAnalysis /></el-icon>
        <div><span>{{ t('teachingMonitoring.monitored') }}</span><strong>{{ summary.totalTaskCount ?? 0 }}</strong><small>{{ t('teachingMonitoring.filtered') }}</small></div>
      </article>
      <article class="summary-card">
        <div class="card-heading"><span>{{ t('teachingMonitoring.coursePublication') }}</span><b>{{ percent(summary.grade?.publicationRate) }}%</b></div>
        <el-progress :percentage="percent(summary.grade?.publicationRate)" :stroke-width="9" :show-text="false" />
        <p>{{ t('teachingMonitoring.publishedClasses', { count: summary.grade?.publishedCount ?? 0, total: summary.totalTaskCount ?? 0 }) }}</p>
        <small>{{ t('teachingMonitoring.sheetSummary', { missing: summary.grade?.missingSheetCount ?? 0, pending: (summary.grade?.submittedCount ?? 0) + (summary.grade?.approvedCount ?? 0), returned: summary.grade?.returnedCount ?? 0 }) }}</small>
      </article>
      <article class="summary-card">
        <div class="card-heading"><span>{{ t('teachingMonitoring.courseEntry') }}</span><b>{{ percent(summary.grade?.completionRate) }}%</b></div>
        <el-progress :percentage="percent(summary.grade?.completionRate)" :stroke-width="9" :show-text="false" />
        <p>{{ t('teachingMonitoring.completedStudents', { count: summary.grade?.completedCount ?? 0, total: summary.grade?.recordCount ?? 0 }) }}</p>
        <small>{{ t('teachingMonitoring.completionDefinition') }}</small>
      </article>
      <article class="summary-card experiment-card">
        <div class="card-heading"><span>{{ t('teachingMonitoring.labPublication') }}</span><b>{{ percent(summary.experiment?.publicationRate) }}%</b></div>
        <el-progress :percentage="percent(summary.experiment?.publicationRate)" :stroke-width="9" :show-text="false" color="#b96d2e" />
        <p>{{ t('teachingMonitoring.publishedProjects', { count: summary.experiment?.publishedCount ?? 0, total: summary.experiment?.projectCount ?? 0 }) }}</p>
        <small>{{ t('teachingMonitoring.sheetSummary', { missing: summary.experiment?.missingSheetCount ?? 0, pending: summary.experiment?.pendingReviewCount ?? 0, returned: summary.experiment?.returnedCount ?? 0 }) }}</small>
      </article>
    </section>

    <section class="monitor-list">
      <div class="section-title">
        <div><h2>{{ t('teachingMonitoring.progress') }}</h2><p>{{ t('teachingMonitoring.progressIntro') }}</p></div>
        <span>{{ t('teachingMonitoring.classCount', { count: total }) }}</span>
      </div>
      <el-table :data="items" v-loading="loading" row-key="id" :empty-text="t('teachingMonitoring.noClasses')">
        <el-table-column :label="t('teachingMonitoring.teachingClass')" min-width="270" fixed>
          <template #default="{ row }">
            <div class="task-cell">
              <div><b>{{ row.courseName }}</b><small>{{ row.courseCode }} · {{ row.taskNumber }}</small></div>
              <el-tag v-if="row.needsAttention" type="danger" effect="plain" size="small"><el-icon><Warning /></el-icon>{{ t('teachingMonitoring.needsAttention') }}</el-tag>
            </div>
          </template>
        </el-table-column>
        <el-table-column :label="t('teachingMonitoring.teacherClass')" min-width="220">
          <template #default="{ row }">
            <div class="meta-cell"><span>{{ row.teacherNames.join(t('teachingMonitoring.separator')) || t('teachingMonitoring.noTeacher') }}</span><small>{{ row.classNames.join(t('teachingMonitoring.separator')) || t('teachingMonitoring.enrolledStudents') }}</small></div>
          </template>
        </el-table-column>
        <el-table-column :label="t('teachingMonitoring.deadlineIssues')" min-width="250">
          <template #default="{ row }"><div class="deadline-cell"><span :class="{overdue:row.gradeOverdue}">{{ t('teachingMonitoring.courseDeadline', { date: dateTime(row.gradeDeadline) }) }}</span><span v-if="row.experiment.projectCount" :class="{overdue:row.experimentOverdue}">{{ t('teachingMonitoring.labDeadline', { date: dateTime(row.experimentGradeDeadline) }) }}</span><small v-for="reason in row.attentionReasons" :key="reason">{{ attentionReason(reason) }}</small><small v-if="row.lastReminderAt">{{ t('teachingMonitoring.lastReminder', { date: dateTime(row.lastReminderAt) }) }}</small></div></template>
        </el-table-column>
        <el-table-column :label="t('dataQuality.modules.grades')" min-width="260">
          <template #default="{ row }">
            <div v-if="row.grade" class="progress-cell">
              <div><el-tag :type="statusType(row.grade.status)" size="small" effect="plain">{{ gradeStatusLabels[row.grade.status] ?? row.grade.status }}</el-tag><span>{{ t('teachingMonitoring.studentProgress', { count: row.grade.completedCount, total: row.grade.studentCount }) }}</span></div>
              <el-progress :percentage="percent(row.grade.completionRate)" :stroke-width="7" />
              <small>{{ t('teachingMonitoring.updated', { date: dateTime(row.grade.updatedAt) }) }}</small>
            </div>
            <div v-else class="empty-progress"><span>{{ t('teachingMonitoring.noSheet') }}</span><small>{{ t('teachingMonitoring.expected', { count: row.expectedStudentCount }) }}</small></div>
          </template>
        </el-table-column>
        <el-table-column :label="t('dataQuality.modules.experiment-grades')" min-width="280">
          <template #default="{ row }">
            <div v-if="row.experiment.projectCount" class="progress-cell experiment-progress">
              <div><el-tag :type="experimentStage(row).type" size="small" effect="plain">{{ experimentStage(row).label }}</el-tag><span>{{ t('teachingMonitoring.labProgress', { count: row.experiment.completedCount, total: row.experiment.recordCount }) }}</span></div>
              <el-progress :percentage="percent(row.experiment.completionRate)" :stroke-width="7" color="#b96d2e" />
              <small>{{ t('teachingMonitoring.projectsPublished', { count: row.experiment.publishedSheetCount, total: row.experiment.projectCount }) }}</small>
            </div>
            <div v-else class="empty-progress"><span>{{ t('teachingMonitoring.noLabClass') }}</span><small>{{ t('teachingMonitoring.noLabGrades') }}</small></div>
          </template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.actions')" width="170" fixed="right">
          <template #default="{ row }">
            <div class="row-actions"><el-button link type="primary" @click="openGrades(row)">{{ t('dataQuality.modules.grades') }}</el-button><el-button v-if="row.experiment.projectCount" link type="warning" @click="openExperimentGrades(row)">{{ t('dataQuality.modules.experiment-grades') }}</el-button><el-button v-if="row.needsAttention" link :icon="Bell" @click="remind(row)">{{ t('teachingMonitoring.remind') }}</el-button></div>
          </template>
        </el-table-column>
      </el-table>
      <div class="pagination-row">
        <el-pagination v-model:current-page="filters.page" v-model:page-size="filters.pageSize" :total="total" :page-sizes="[10, 20, 30, 50]" layout="total, sizes, prev, pager, next" @change="load" />
      </div>
    </section>

    <section class="trend-panel"><div class="section-title"><div><h2>{{ t('teachingMonitoring.trends') }}</h2><p>{{ t('teachingMonitoring.trendsIntro') }}</p></div></div><el-table :data="trends" max-height="360"><el-table-column prop="termName" :label="t('businessLabels.term')" min-width="150"/><el-table-column prop="collegeName" :label="t('businessLabels.college')" min-width="160"/><el-table-column prop="totalTaskCount" :label="t('teachingMonitoring.teachingClass')" width="90"/><el-table-column prop="publishedGradeCount" :label="t('businessLabels.published')" width="90"/><el-table-column prop="missingGradeCount" :label="t('teachingMonitoring.unpublished')" width="90"/><el-table-column :label="t('teachingMonitoring.publicationRate')" min-width="180"><template #default="{row}"><el-progress :percentage="percent(row.publicationRate)" /></template></el-table-column></el-table></section>

    <aside class="definition-note">
      <el-icon><Check /></el-icon>
      <p><b>{{ t('teachingMonitoring.definitionLabel') }}</b>{{ t('teachingMonitoring.definition') }}</p>
    </aside>
    <el-dialog v-model="settingDialog" :title="t('teachingMonitoring.settingsTitle')" width="560px"><el-form label-position="top"><el-form-item :label="t('teachingMonitoring.gradeDeadline')"><el-date-picker v-model="settingForm.gradeDeadline" type="datetime" value-format="YYYY-MM-DDTHH:mm" /></el-form-item><el-form-item :label="t('teachingMonitoring.labDeadlineSetting')"><el-date-picker v-model="settingForm.experimentGradeDeadline" type="datetime" value-format="YYYY-MM-DDTHH:mm" /></el-form-item><el-form-item :label="t('teachingMonitoring.cooldown')"><el-input-number v-model="settingForm.reminderCooldownHours" :min="1" :max="168" /></el-form-item></el-form><template #footer><el-button @click="settingDialog=false">{{ t('businessLabels.cancel') }}</el-button><el-button type="primary" @click="saveSetting">{{ t('businessLabels.save') }}</el-button></template></el-dialog>
  </main>
  <CustomExportDialog ref="exportDialog" @export="exportRows" />
</template>

<style scoped>
.monitor-page { display: grid; grid-template-columns: minmax(0, 1fr); min-width: 0; gap: 20px; }
.monitor-hero { position: relative; overflow: hidden; min-height: 150px; padding: 28px 32px; display: flex; justify-content: space-between; align-items: flex-start; gap: 24px; color: #f8fbfb; background: linear-gradient(122deg, #173d42, #295e61 58%, #b06b34 140%); border: 1px solid #315e62; }
.monitor-hero::after { content: ''; position: absolute; width: 250px; height: 250px; right: 8%; top: -170px; border: 34px solid rgba(255,255,255,.06); border-radius: 50%; }
.monitor-hero h1 { margin: 5px 0 8px; font-size: 28px; letter-spacing: .04em; }
.monitor-hero p { max-width: 760px; margin: 0; color: #d3e4e3; line-height: 1.75; }
.hero-actions { position: relative; z-index: 1; display:flex; gap:8px; flex-wrap:wrap; }
.eyebrow { font: 700 11px/1.2 Consolas, monospace; letter-spacing: .18em; color: #e0b88f; }
.filter-panel { padding: 16px; display: grid; grid-template-columns: minmax(190px, 1fr) minmax(170px, .8fr) minmax(260px, 1.4fr) auto auto auto; gap: 10px; align-items: center; border: 1px solid var(--line); background: var(--surface); }
.summary-grid { display: grid; grid-template-columns: .7fr repeat(3, 1fr); gap: 14px; }
.summary-card { min-height: 150px; padding: 20px; display: grid; align-content: center; gap: 10px; border: 1px solid #d7dfdf; background: var(--surface); box-shadow: var(--shadow-card); }
.summary-card p, .summary-card small { margin: 0; color: var(--muted); }
.summary-card p { font-size: 13px; }
.summary-card small { line-height: 1.5; }
.card-heading { display: flex; justify-content: space-between; align-items: baseline; }
.card-heading span { color: #435859; font-weight: 650; }
.card-heading b { color: #1d5658; font: 750 24px/1 Consolas, monospace; }
.experiment-card .card-heading b { color: #a75f27; }
.total-card { display: flex; align-items: center; gap: 16px; color: #f7fbfb; border-color: #244e51; background: #244e51; }
.total-card .el-icon { width: 44px; height: 44px; border-radius: 50%; font-size: 22px; color: #e4b27f; background: rgba(255,255,255,.08); }
.total-card span, .total-card small { display: block; color: #bfd2d1; }
.total-card strong { display: block; margin: 5px 0; font: 750 34px/1 Consolas, monospace; }
.monitor-list { min-width: 0; border: 1px solid var(--line); background: var(--surface); }
.section-title { padding: 20px 22px; display: flex; justify-content: space-between; align-items: center; border-bottom: 1px solid var(--line); }
.section-title h2 { margin: 0 0 5px; font-size: 18px; }
.section-title p { margin: 0; color: var(--muted); font-size: 12px; }
.section-title > span { color: var(--muted); font: 600 12px Consolas, monospace; }
.task-cell, .progress-cell > div { display: flex; justify-content: space-between; align-items: center; gap: 10px; }
.task-cell b, .meta-cell span { display: block; color: #263d3e; }
.task-cell small, .meta-cell small, .progress-cell small, .empty-progress small { display: block; margin-top: 5px; color: var(--muted); font-size: 11px; }
.meta-cell { line-height: 1.45; }
.progress-cell { display: grid; gap: 7px; }
.progress-cell > div > span { color: #536667; font: 600 11px Consolas, monospace; }
.empty-progress { color: #718081; }
.row-actions { display: grid; justify-items: start; }
.row-actions .el-button + .el-button { margin-left: 0; }
.deadline-cell{display:grid;gap:5px}.deadline-cell span{font-size:12px}.deadline-cell .overdue{color:#b42318;font-weight:700}.deadline-cell small{color:var(--muted)}.trend-panel{min-width:0;border:1px solid var(--line);background:var(--surface)}
.pagination-row { padding: 16px 20px; display: flex; justify-content: flex-end; border-top: 1px solid var(--line); }
.definition-note { padding: 14px 17px; display: flex; align-items: flex-start; gap: 10px; color: #496061; border: 1px solid #c9dada; background: #f3f8f7; }
.definition-note .el-icon { margin-top: 3px; color: #2e7774; }
.definition-note p { margin: 0; font-size: 12px; line-height: 1.7; }
@media (max-width: 1180px) { .summary-grid { grid-template-columns: repeat(2, 1fr); } .filter-panel { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
@media (max-width: 720px) { .monitor-hero { padding: 22px; flex-direction: column; } .summary-grid, .filter-panel { grid-template-columns: 1fr; } .section-title { align-items: flex-start; gap: 10px; flex-direction: column; } .pagination-row { overflow-x: auto; justify-content: flex-start; } }
</style>
