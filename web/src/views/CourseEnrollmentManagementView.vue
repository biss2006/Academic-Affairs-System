<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { Download, Refresh, Search } from '@element-plus/icons-vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { useRouter } from 'vue-router'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import { useAuthStore } from '../stores/auth'

type ViewMode = 'course' | 'student'
const auth = useAuthStore()
const router = useRouter()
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
const statusLabels: Record<string, string> = { Enrolled: '已修读', Waitlisted: '候补中', Withdrawn: '已退选', Cancelled: '已取消', Expired: '已失效' }
const enrollmentTypeLabels: Record<string, string> = { Normal: '正常修读', Retake: '重修' }
const exemptionLabels: Record<string, string> = { Submitted: '审核中', Approved: '已批准', Rejected: '已驳回' }
function params() { return { ...query, keyword: query.keyword.trim() || undefined } }
function updateCollege() { query.majorId = undefined; query.administrativeClassId = undefined; void load(1) }
function updateMajor() { query.administrativeClassId = undefined; void load(1) }
function endpoint() { return mode.value === 'student' ? '/course-selections/enrollments/students' : '/course-selections/enrollments' }
async function load(page = query.page) {
  query.page = page; loading.value = true
  try { const { data } = await http.get(endpoint(), { params: params() }); rows.value = data.items; total.value = data.total } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { loading.value = false }
}
async function exportRows() {
  try {
    const url = mode.value === 'student' ? '/course-selections/enrollments/students/export.xlsx' : '/course-selections/enrollments/export.xlsx'
    await downloadApiFile(url, mode.value === 'student' ? '学生修读汇总.xlsx' : '修读课程名单.xlsx', { params: params() })
    ElMessage.success(`已导出符合条件的全部 ${total.value} 条${mode.value === 'student' ? '学生' : '修读记录'}`)
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function withdraw(row: any) {
  try {
    await ElMessageBox.confirm(`确认将 ${row.studentNumber} ${row.studentName} 从《${row.courseName}》移出吗？系统会按原有规则处理候补递补。`, '退选处理', { type: 'warning', confirmButtonText: '确认退选', cancelButtonText: '取消' })
    await http.delete(`/course-selections/offerings/${row.courseSelectionOfferingId}/admin-enrollments/${row.id}`)
    ElMessage.success('已完成退选处理'); await load()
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
    <section class="page-intro"><div><span class="section-kicker">ENROLLMENT LEDGER</span><h2>修读课程管理</h2><p>既能按课程管理名单，也能按学生查看和处理跨学期修读记录。</p></div><div class="intro-actions"><el-button :icon="Refresh" @click="load(1)">刷新</el-button><el-button plain @click="router.push('/approvals')">处理免修审批</el-button><el-button type="primary" :icon="Download" @click="exportRows">导出全部结果</el-button></div></section>
    <section class="data-card">
      <el-radio-group v-model="mode" class="view-switch" @change="() => load(1)"><el-radio-button value="course">按课程 / 教学班</el-radio-button><el-radio-button value="student">按学生汇总</el-radio-button></el-radio-group>
      <div class="filter-bar">
        <el-select v-model="query.academicTermId" clearable filterable placeholder="全部学期" @change="load(1)"><el-option v-for="x in terms" :key="x.id" :label="x.name" :value="x.id" /></el-select>
        <el-select v-model="query.collegeId" clearable filterable placeholder="全部开课院系" :disabled="!!scopedCollegeId" @change="updateCollege"><el-option v-for="x in availableColleges" :key="x.id" :label="x.name" :value="x.id" /></el-select>
        <el-select v-model="query.majorId" clearable filterable placeholder="全部专业" @change="updateMajor"><el-option v-for="x in availableMajors" :key="x.id" :label="x.name" :value="x.id" /></el-select>
        <el-select v-model="query.administrativeClassId" clearable filterable placeholder="全部行政班" @change="load(1)"><el-option v-for="x in availableClasses" :key="x.id" :label="x.name" :value="x.id" /></el-select>
        <el-select v-model="query.grade" clearable placeholder="全部年级" @change="load(1)"><el-option v-for="x in gradeOptions" :key="x" :label="`${x} 级`" :value="x" /></el-select>
        <el-select v-model="query.enrollmentYear" clearable placeholder="全部入学年份" @change="load(1)"><el-option v-for="x in yearOptions" :key="x" :label="`${x} 年入学`" :value="x" /></el-select>
        <el-select v-model="query.courseId" clearable filterable placeholder="全部课程" @change="load(1)"><el-option v-for="x in courses" :key="x.id" :label="`${x.code} · ${x.name}`" :value="x.id" /></el-select>
        <el-select v-model="query.status" clearable placeholder="全部修读状态" @change="load(1)"><el-option v-for="(label, value) in statusLabels" :key="value" :label="label" :value="value" /></el-select>
        <el-select v-model="query.enrollmentType" clearable placeholder="全部修读类型" @change="load(1)"><el-option v-for="(label, value) in enrollmentTypeLabels" :key="value" :label="label" :value="value" /></el-select>
        <el-select v-model="query.exemptionStatus" clearable placeholder="全部免修状态" @change="load(1)"><el-option v-for="(label, value) in exemptionLabels" :key="value" :label="label" :value="value" /></el-select>
        <el-input v-model="query.keyword" clearable placeholder="课程、教学班、学号或姓名" @keyup.enter="load(1)" @clear="load(1)" /><el-button type="primary" :icon="Search" @click="load(1)">查询</el-button>
      </div>
      <p class="result-note">导出不受当前页限制，将按全部筛选条件导出 {{ total }} 条{{ mode === 'student' ? '学生' : '修读记录' }}。</p>
      <el-table v-if="mode === 'course'" v-loading="loading" :data="rows" row-key="id">
        <el-table-column prop="termName" label="学期" width="120" /><el-table-column label="课程 / 教学班" min-width="220"><template #default="{ row }"><b>{{ row.courseName }}</b><small>{{ row.courseCode }} · {{ row.taskNumber }} · {{ row.credits }} 学分</small></template></el-table-column><el-table-column label="学生" min-width="155"><template #default="{ row }">{{ row.studentNumber }}<small>{{ row.studentName }} · {{ row.className }}</small></template></el-table-column><el-table-column prop="majorName" label="专业" min-width="120" /><el-table-column label="修读状态" width="105"><template #default="{ row }"><el-tag size="small" :type="row.status === 'Enrolled' ? 'success' : 'info'">{{ statusLabels[row.status] ?? row.status }}</el-tag></template></el-table-column><el-table-column label="免修" width="100"><template #default="{ row }"><el-tag v-if="row.exemptionStatus" size="small" :type="row.exemptionStatus === 'Approved' ? 'success' : 'warning'">{{ exemptionLabels[row.exemptionStatus] }}</el-tag><span v-else>—</span></template></el-table-column><el-table-column v-if="canAdjust" label="操作" width="90" fixed="right"><template #default="{ row }"><el-button v-if="row.status === 'Enrolled'" link type="danger" @click="withdraw(row)">退选</el-button></template></el-table-column><template #empty><el-empty description="没有符合条件的修读记录" /></template>
      </el-table>
      <el-table v-else v-loading="loading" :data="rows" row-key="studentId">
        <el-table-column type="expand"><template #default="{ row }"><el-table :data="row.courses" class="student-courses"><el-table-column prop="termName" label="学期" width="120" /><el-table-column label="课程 / 教学班" min-width="220"><template #default="{ row: course }"><b>{{ course.courseName }}</b><small>{{ course.courseCode }} · {{ course.taskNumber }} · {{ course.credits }} 学分</small></template></el-table-column><el-table-column label="状态" width="100"><template #default="{ row: course }"><el-tag size="small">{{ statusLabels[course.status] }}</el-tag></template></el-table-column><el-table-column label="免修" width="100"><template #default="{ row: course }">{{ course.exemptionStatus ? exemptionLabels[course.exemptionStatus] : '—' }}</template></el-table-column><el-table-column v-if="canAdjust" label="操作" width="80"><template #default="{ row: course }"><el-button v-if="course.status === 'Enrolled'" link type="danger" @click="withdraw(course)">退选</el-button></template></el-table-column></el-table></template></el-table-column><el-table-column prop="studentNumber" label="学号" width="140" /><el-table-column prop="studentName" label="姓名" width="110" /><el-table-column prop="majorName" label="专业" min-width="130" /><el-table-column prop="className" label="行政班" min-width="140" /><el-table-column label="年级" width="85"><template #default="{ row }">{{ row.grade }} 级</template></el-table-column><el-table-column prop="courseCount" label="课程数" width="85" /><el-table-column prop="activeCredits" label="在修学分" width="100" /><template #empty><el-empty description="没有符合条件的学生" /></template>
      </el-table>
      <el-pagination v-if="total" background layout="total, sizes, prev, pager, next" :current-page="query.page" :page-size="query.pageSize" :page-sizes="[20, 50, 100]" :total="total" @current-change="load" @size-change="(size: number) => { query.pageSize = size; load(1) }" />
    </section>
  </div>
</template>

<style scoped>
.intro-actions,.filter-bar { display:flex; flex-wrap:wrap; gap:8px; }.view-switch { margin-bottom:16px; }.filter-bar { margin-bottom:10px; }.filter-bar .el-select { width:174px; }.filter-bar .el-input { width:240px; }.result-note { margin:0 0 14px; color:var(--muted); font-size:13px; }small { display:block; margin-top:3px; color:var(--muted); }:deep(.el-pagination) { justify-content:flex-end; margin-top:16px; }.student-courses { margin:6px 24px; width:calc(100% - 48px); }@media (max-width:640px) { .intro-actions,.filter-bar { align-items:stretch; flex-direction:column; }.filter-bar .el-select,.filter-bar .el-input { width:100%; }.student-courses { margin:4px; width:calc(100% - 8px); } }
</style>
