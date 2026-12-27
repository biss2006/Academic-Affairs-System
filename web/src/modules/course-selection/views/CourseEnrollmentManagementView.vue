<script setup lang="ts">
import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import { computed, onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { Download, Refresh, Search } from '@element-plus/icons-vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { useRouter } from 'vue-router'
import http, { apiErrorMessage } from '../../../api/http'
import { downloadApiFile } from '../../../api/excel'
import { useAuthStore } from '../../../stores/auth'

type ViewMode = 'course' | 'student'
const auth = useAuthStore()
const router = useRouter()
const { t } = useI18n()
const mode = ref<ViewMode>('course')
const rows = ref<any[]>([])
const total = ref(0)
const terms = ref<any[]>([])
const courses = ref<any[]>([])
const colleges = ref<any[]>([])
const majors = ref<any[]>([])
const classes = ref<any[]>([])
const loading = ref(false)
const query = reactive({
  academicTermId: undefined as string | undefined, courseId: undefined as string | undefined,
  collegeId: undefined as string | undefined, majorId: undefined as string | undefined,
  administrativeClassId: undefined as string | undefined, grade: undefined as number | undefined,
  enrollmentYear: undefined as number | undefined, status: undefined as string | undefined,
  enrollmentType: undefined as string | undefined, exemptionStatus: undefined as string | undefined,
  keyword: '', page: 1, pageSize: 20,
})
const canAdjust = computed(() => auth.user?.roles.some((role) => ['SuperAdmin', 'AcademicAdmin'].includes(role)) ?? false)
const scopedCollegeId = computed(() => auth.user?.roles.includes('CollegeAdmin') ? auth.user.collegeId : undefined)
const availableColleges = computed(() => scopedCollegeId.value ? colleges.value.filter((x) => x.id === scopedCollegeId.value) : colleges.value)
const availableMajors = computed(() => majors.value.filter((x) => (!query.collegeId || x.collegeId === query.collegeId) && (!scopedCollegeId.value || x.collegeId === scopedCollegeId.value)))
const availableClasses = computed(() => classes.value.filter((x) => (!query.majorId || x.majorId === query.majorId) && (!query.collegeId || availableMajors.value.some((major) => major.id === x.majorId))))
const gradeOptions = computed(() => [...new Set(classes.value.map((x) => x.grade))].filter(Boolean).sort((a, b) => b - a))
const yearOptions = computed(() => [...new Set(classes.value.map((x) => x.enrollmentYear))].filter(Boolean).sort((a, b) => b - a))
const statusValues = ['Enrolled', 'Waitlisted', 'Withdrawn', 'Cancelled', 'Expired']
const enrollmentTypeValues = ['Normal', 'Retake']
const exemptionValues = ['Submitted', 'Approved', 'Rejected']
const statusLabel = (value: string) => t(`enrollmentManagement.statuses.${value}`)
const enrollmentTypeLabel = (value: string) => t(`enrollmentManagement.types.${value}`)
const exemptionLabel = (value: string) => t(`enrollmentManagement.exemptions.${value}`)
function params() { return { ...query, keyword: query.keyword.trim() || undefined } }
function updateCollege() { query.majorId = undefined; query.administrativeClassId = undefined; void load(1) }
function updateMajor() { query.administrativeClassId = undefined; void load(1) }
function endpoint() { return mode.value === 'student' ? '/course-selections/enrollments/students' : '/course-selections/enrollments' }
let requestVersion = 0
async function load(page = query.page) {
  const request = ++requestVersion
  query.page = page
  loading.value = true
  try {
    const { data } = await http.get(endpoint(), { params: params() })
    if (request !== requestVersion) return
    rows.value = data.items
    total.value = data.total
  } catch (error) {
    if (request === requestVersion) ElMessage.error(apiErrorMessage(error))
  } finally {
    if (request === requestVersion) loading.value = false
  }
}
const exportDialog = ref<InstanceType<typeof CustomExportDialog>>()
async function openExportDialog() {
  try {
    const { data } = await http.get<string[]>('/course-selections/enrollments/export-columns', { params: { student: mode.value === 'student' } })
    exportDialog.value?.open(data, t(mode.value === 'student' ? 'enrollmentManagement.studentFilename' : 'enrollmentManagement.courseFilename'))
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function exportRows(columns: number[], filename: string, format: string) {
  try {
    const url = mode.value === 'student' ? '/course-selections/enrollments/students/export.xlsx' : '/course-selections/enrollments/export.xlsx'
    await downloadApiFile(url, t(mode.value === 'student' ? 'enrollmentManagement.studentFilename' : 'enrollmentManagement.courseFilename'), { params: { ...params(), columns: columns.join(','), format } }, filename)
    ElMessage.success(t('enrollmentManagement.exported', { total: total.value, type: t(mode.value === 'student' ? 'enrollmentManagement.students' : 'enrollmentManagement.records') }))
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function withdraw(row: any) {
  try {
    await ElMessageBox.confirm(t('enrollmentManagement.withdrawConfirm', { number: row.studentNumber, name: row.studentName, course: row.courseName }), t('enrollmentManagement.withdrawTitle'), { type: 'warning', confirmButtonText: t('enrollmentManagement.confirmWithdraw'), cancelButtonText: t('enrollmentManagement.cancel') })
    await http.delete(`/course-selections/offerings/${row.courseSelectionOfferingId}/admin-enrollments/${row.id}`)
    ElMessage.success(t('enrollmentManagement.withdrawn')); await load()
  } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
onMounted(async () => {
  try {
    const [term, course, college, major, administrativeClass] = await Promise.all([http.get('/base-data/terms'), http.get('/courses/options'), http.get('/base-data/colleges'), http.get('/base-data/majors'), http.get('/base-data/classes')])
    terms.value = term.data; courses.value = course.data; colleges.value = college.data; majors.value = major.data; classes.value = administrativeClass.data
    if (scopedCollegeId.value) query.collegeId = scopedCollegeId.value
    await load(1)
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
})
</script>

<template>
  <div class="page-container enrollment-management">
    <section class="page-intro"><div><span class="section-kicker">{{ t('displayLabels.enrollmentLedger') }}</span><h2>{{ t('enrollmentManagement.title') }}</h2><p>{{ t('enrollmentManagement.description') }}</p></div><div class="intro-actions"><el-button :icon="Refresh" @click="load(1)">{{ t('enrollmentManagement.refresh') }}</el-button><el-button plain @click="router.push('/approvals')">{{ t('enrollmentManagement.exemptionApprovals') }}</el-button><el-button type="primary" :icon="Download" @click="openExportDialog">{{ t('enrollmentManagement.exportAll') }}</el-button></div></section>
    <section class="data-card">
      <el-radio-group v-model="mode" class="view-switch" @change="() => load(1)"><el-radio-button value="course">{{ t('enrollmentManagement.byCourse') }}</el-radio-button><el-radio-button value="student">{{ t('enrollmentManagement.byStudent') }}</el-radio-button></el-radio-group>
      <div class="filter-bar">
        <el-select v-model="query.academicTermId" clearable filterable :placeholder="t('enrollmentManagement.allTerms')" @change="load(1)"><el-option v-for="x in terms" :key="x.id" :label="x.name" :value="x.id" /></el-select>
        <el-select v-model="query.collegeId" clearable filterable :placeholder="t('enrollmentManagement.allColleges')" :disabled="!!scopedCollegeId" @change="updateCollege"><el-option v-for="x in availableColleges" :key="x.id" :label="x.name" :value="x.id" /></el-select>
        <el-select v-model="query.majorId" clearable filterable :placeholder="t('enrollmentManagement.allMajors')" @change="updateMajor"><el-option v-for="x in availableMajors" :key="x.id" :label="x.name" :value="x.id" /></el-select>
        <el-select v-model="query.administrativeClassId" clearable filterable :placeholder="t('enrollmentManagement.allClasses')" @change="load(1)"><el-option v-for="x in availableClasses" :key="x.id" :label="x.name" :value="x.id" /></el-select>
        <el-select v-model="query.grade" clearable :placeholder="t('enrollmentManagement.allGrades')" @change="load(1)"><el-option v-for="x in gradeOptions" :key="x" :label="t('enrollmentManagement.gradeOption', { grade: x })" :value="x" /></el-select>
        <el-select v-model="query.enrollmentYear" clearable :placeholder="t('enrollmentManagement.allYears')" @change="load(1)"><el-option v-for="x in yearOptions" :key="x" :label="t('enrollmentManagement.yearOption', { year: x })" :value="x" /></el-select>
        <el-select v-model="query.courseId" clearable filterable :placeholder="t('enrollmentManagement.allCourses')" @change="load(1)"><el-option v-for="x in courses" :key="x.id" :label="`${x.code} · ${x.name}`" :value="x.id" /></el-select>
        <el-select v-model="query.status" clearable :placeholder="t('enrollmentManagement.allStatuses')" @change="load(1)"><el-option v-for="value in statusValues" :key="value" :label="statusLabel(value)" :value="value" /></el-select>
        <el-select v-model="query.enrollmentType" clearable :placeholder="t('enrollmentManagement.allTypes')" @change="load(1)"><el-option v-for="value in enrollmentTypeValues" :key="value" :label="enrollmentTypeLabel(value)" :value="value" /></el-select>
        <el-select v-model="query.exemptionStatus" clearable :placeholder="t('enrollmentManagement.allExemptions')" @change="load(1)"><el-option v-for="value in exemptionValues" :key="value" :label="exemptionLabel(value)" :value="value" /></el-select>
        <el-input v-model="query.keyword" clearable :placeholder="t('enrollmentManagement.keyword')" @keyup.enter="load(1)" @clear="load(1)" /><el-button type="primary" :icon="Search" @click="load(1)">{{ t('enrollmentManagement.search') }}</el-button>
      </div>
      <p class="result-note">{{ t('enrollmentManagement.exportNote', { total, type: t(mode === 'student' ? 'enrollmentManagement.students' : 'enrollmentManagement.records') }) }}</p>
      <el-table v-if="mode === 'course'" v-loading="loading" :data="rows" row-key="id">
        <el-table-column prop="termName" :label="t('enrollmentManagement.term')" width="120" /><el-table-column :label="t('enrollmentManagement.courseTask')" min-width="220"><template #default="{ row }"><b>{{ row.courseName }}</b><small>{{ row.courseCode }} · {{ row.taskNumber }} · {{ t('enrollmentManagement.credits', { count: row.credits }) }}</small></template></el-table-column><el-table-column :label="t('enrollmentManagement.student')" min-width="155"><template #default="{ row }">{{ row.studentNumber }}<small>{{ row.studentName }} · {{ row.className }}</small></template></el-table-column><el-table-column prop="majorName" :label="t('enrollmentManagement.major')" min-width="120" /><el-table-column :label="t('enrollmentManagement.enrollmentStatus')" width="105"><template #default="{ row }"><el-tag size="small" :type="row.status === 'Enrolled' ? 'success' : 'info'">{{ statusLabel(row.status) }}</el-tag></template></el-table-column><el-table-column :label="t('enrollmentManagement.exemption')" width="100"><template #default="{ row }"><el-tag v-if="row.exemptionStatus" size="small" :type="row.exemptionStatus === 'Approved' ? 'success' : 'warning'">{{ exemptionLabel(row.exemptionStatus) }}</el-tag><span v-else>—</span></template></el-table-column><el-table-column v-if="canAdjust" :label="t('enrollmentManagement.actions')" width="90" fixed="right"><template #default="{ row }"><el-button v-if="row.status === 'Enrolled'" link type="danger" @click="withdraw(row)">{{ t('enrollmentManagement.withdraw') }}</el-button></template></el-table-column><template #empty><el-empty :description="t('enrollmentManagement.noRecords')" /></template>
      </el-table>
      <el-table v-else v-loading="loading" :data="rows" row-key="studentId">
        <el-table-column type="expand"><template #default="{ row }"><el-table :data="row.courses" class="student-courses"><el-table-column prop="termName" :label="t('enrollmentManagement.term')" width="120" /><el-table-column :label="t('enrollmentManagement.courseTask')" min-width="220"><template #default="{ row: course }"><b>{{ course.courseName }}</b><small>{{ course.courseCode }} · {{ course.taskNumber }} · {{ t('enrollmentManagement.credits', { count: course.credits }) }}</small></template></el-table-column><el-table-column :label="t('enrollmentManagement.status')" width="100"><template #default="{ row: course }"><el-tag size="small">{{ statusLabel(course.status) }}</el-tag></template></el-table-column><el-table-column :label="t('enrollmentManagement.exemption')" width="100"><template #default="{ row: course }">{{ course.exemptionStatus ? exemptionLabel(course.exemptionStatus) : '—' }}</template></el-table-column><el-table-column v-if="canAdjust" :label="t('enrollmentManagement.actions')" width="80"><template #default="{ row: course }"><el-button v-if="course.status === 'Enrolled'" link type="danger" @click="withdraw(course)">{{ t('enrollmentManagement.withdraw') }}</el-button></template></el-table-column></el-table></template></el-table-column><el-table-column prop="studentNumber" :label="t('enrollmentManagement.studentNumber')" width="140" /><el-table-column prop="studentName" :label="t('enrollmentManagement.name')" width="110" /><el-table-column prop="majorName" :label="t('enrollmentManagement.major')" min-width="130" /><el-table-column prop="className" :label="t('enrollmentManagement.class')" min-width="140" /><el-table-column :label="t('enrollmentManagement.grade')" width="85"><template #default="{ row }">{{ t('enrollmentManagement.gradeOption', { grade: row.grade }) }}</template></el-table-column><el-table-column prop="courseCount" :label="t('enrollmentManagement.courseCount')" width="85" /><el-table-column prop="activeCredits" :label="t('enrollmentManagement.activeCredits')" width="100" /><template #empty><el-empty :description="t('enrollmentManagement.noStudents')" /></template>
      </el-table>
      <el-pagination v-if="total" background layout="total, sizes, prev, pager, next" :current-page="query.page" :page-size="query.pageSize" :page-sizes="[20, 50, 100]" :total="total" @current-change="load" @size-change="(size: number) => { query.pageSize = size; load(1) }" />
    </section>
  </div>
  <CustomExportDialog ref="exportDialog" @export="exportRows" />
</template>

<style scoped>
.intro-actions,.filter-bar { display:flex; flex-wrap:wrap; gap:8px; }.view-switch { margin-bottom:16px; }.filter-bar { margin-bottom:10px; }.filter-bar .el-select { width:174px; }.filter-bar .el-input { width:240px; }.result-note { margin:0 0 14px; color:var(--muted); font-size:13px; }small { display:block; margin-top:3px; color:var(--muted); }:deep(.el-pagination) { justify-content:flex-end; margin-top:16px; }.student-courses { margin:6px 24px; width:calc(100% - 48px); }@media (max-width:640px) { .intro-actions,.filter-bar { align-items:stretch; flex-direction:column; }.filter-bar .el-select,.filter-bar .el-input { width:100%; }.student-courses { margin:4px; width:calc(100% - 8px); } }
</style>
