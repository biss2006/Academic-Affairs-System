<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { Download, Plus, Promotion, Search, Upload } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import { useAuthStore } from '../stores/auth'

type Item = { itemCode: number; value: number; unit: string; score?: number; bonusScore: number; weight: number; weightedScore?: number }
type RecordRow = { id: string; studentNumber: string; name: string; gender: number; collegeName: string; className: string; gradeLevel: number; status: number; specialReason?: string; standardScore?: number; bonusScore?: number; totalScore?: number; grade?: number; notes?: string; items: Item[] }

const auth = useAuthStore()
const roles = computed(() => auth.user?.roles ?? [])
const isStudent = computed(() => roles.value.includes('Student'))
const canManage = computed(() => roles.value.some(role => ['SuperAdmin', 'AcademicAdmin', 'PhysicalEducationAdmin'].includes(role)))
const loading = ref(false)
const batches = ref<any[]>([])
const batchKeyword = ref('')
const batchStatus = ref<number>()
const batchPage = ref(1)
const batchCursors = ref<string[]>([])
const nextBatchCursor = ref<string>()
const batchHasMore = ref(false)
const selected = ref<any>()
const records = ref<RecordRow[]>([])
const recordKeyword = ref('')
const recordStatus = ref<number>()
const recordPage = ref(1)
const recordCursors = ref<string[]>([])
const nextRecordCursor = ref<string>()
const recordHasMore = ref(false)
const mine = ref<any[]>([])
const batchDialog = ref(false)
const recordDialog = ref(false)
const publishDialog = ref(false)
const saving = ref(false)
const studentInfo = ref<any>()
const batchForm = reactive({ name: '', academicYear: currentAcademicYear(), testDate: new Date().toISOString().slice(0, 10) })
const recordForm = reactive(emptyRecord())

const statusLabels: Record<number, string> = { 1: '正常', 2: '缺测', 3: '缓测', 4: '免测' }
const gradeLabels: Record<number, string> = { 1: '不及格', 2: '及格', 3: '良好', 4: '优秀' }
const itemLabels: Record<number, string> = { 3: 'BMI', 4: '肺活量', 5: '50 米跑', 6: '坐位体前屈', 7: '立定跳远', 8: '力量项目', 9: '耐力跑' }

function currentAcademicYear() {
  const now = new Date(); const year = now.getMonth() >= 8 ? now.getFullYear() : now.getFullYear() - 1
  return `${year}-${year + 1}`
}
function emptyRecord() {
  return { id: '', studentNumber: '', status: 1, gradeLevel: undefined as number | undefined, heightCm: undefined as number | undefined, weightKg: undefined as number | undefined, vitalCapacityMl: undefined as number | undefined, sprint50MSeconds: undefined as number | undefined, sitAndReachCm: undefined as number | undefined, standingLongJumpCm: undefined as number | undefined, strengthCount: undefined as number | undefined, enduranceRunSeconds: undefined as number | undefined, specialReason: '', notes: '' }
}
function itemValue(row: { items?: Item[] }, code: number) { return row.items?.find(item => Number(item.itemCode) === code)?.value }
function scoreText(value: number | undefined) { return value == null ? '—' : Number(value).toFixed(1) }
function statusType(status: number) { return status === 1 ? 'success' : status === 4 ? 'info' : 'warning' }
function gradeType(grade?: number): 'success' | 'primary' | 'warning' | 'danger' { return grade === 4 ? 'success' : grade === 3 ? 'primary' : grade === 2 ? 'warning' : 'danger' }
function duration(value?: number) { if (value == null) return '—'; const seconds = Math.round(Number(value)); return `${Math.floor(seconds / 60)}′${String(seconds % 60).padStart(2, '0')}″` }

async function load(reset = false) {
  loading.value = true
  try {
    if (isStudent.value) { mine.value = (await http.get('/physical-fitness/mine')).data.records; return }
    if (reset) { batchPage.value = 1; batchCursors.value = [] }
    const { data } = await http.get('/physical-fitness/batches', { params: { keyword: batchKeyword.value.trim() || undefined, status: batchStatus.value, cursor: batchCursors.value.at(-1), pageSize: 20 } })
    batches.value = data.items; nextBatchCursor.value = data.nextCursor; batchHasMore.value = data.hasMore
  } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { loading.value = false }
}
async function openBatch(batch: any, reset = true) {
  selected.value = batch
  if (reset) { recordPage.value = 1; recordCursors.value = [] }
  loading.value = true
  try {
    const { data } = await http.get(`/physical-fitness/batches/${batch.id}/records`, { params: { keyword: recordKeyword.value.trim() || undefined, status: recordStatus.value, cursor: recordCursors.value.at(-1), pageSize: 30 } })
    selected.value = { ...selected.value, ...data.batch }; records.value = data.page.items; nextRecordCursor.value = data.page.nextCursor; recordHasMore.value = data.page.hasMore
  } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { loading.value = false }
}
async function nextBatch() { if (!nextBatchCursor.value) return; batchCursors.value.push(nextBatchCursor.value); batchPage.value++; await load() }
async function previousBatch() { if (!batchCursors.value.length) return; batchCursors.value.pop(); batchPage.value--; await load() }
async function nextRecords() { if (!nextRecordCursor.value) return; recordCursors.value.push(nextRecordCursor.value); recordPage.value++; await openBatch(selected.value, false) }
async function previousRecords() { if (!recordCursors.value.length) return; recordCursors.value.pop(); recordPage.value--; await openBatch(selected.value, false) }

async function createBatch() {
  saving.value = true
  try { await http.post('/physical-fitness/batches', batchForm); batchDialog.value = false; ElMessage.success('体测批次已建立'); await load(true) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { saving.value = false }
}
function editRecord(row?: any) {
  Object.assign(recordForm, emptyRecord()); studentInfo.value = undefined
  if (row) {
    Object.assign(recordForm, { id: row.id, studentNumber: row.studentNumber, status: Number(row.status), gradeLevel: row.gradeLevel, heightCm: itemValue(row, 1), weightKg: itemValue(row, 2), vitalCapacityMl: itemValue(row, 4), sprint50MSeconds: itemValue(row, 5), sitAndReachCm: itemValue(row, 6), standingLongJumpCm: itemValue(row, 7), strengthCount: itemValue(row, 8), enduranceRunSeconds: itemValue(row, 9), specialReason: row.specialReason ?? '', notes: row.notes ?? '' })
    studentInfo.value = row
  }
  recordDialog.value = true
}
async function lookupStudent() {
  studentInfo.value = undefined
  if (!recordForm.studentNumber.trim()) return
  try { studentInfo.value = (await http.get('/physical-fitness/students/lookup', { params: { studentNumber: recordForm.studentNumber.trim() } })).data }
  catch { ElMessage.warning('未找到该学生，请核对学号') }
}
async function saveRecord() {
  saving.value = true
  try {
    await http.put(`/physical-fitness/batches/${selected.value.id}/records`, { records: [{ ...recordForm, id: undefined }] })
    recordDialog.value = false; ElMessage.success('体测记录已保存并完成自动计分'); await openBatch(selected.value)
  } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { saving.value = false }
}
async function removeRecord(row: any) {
  try { await ElMessageBox.confirm(`确认删除 ${row.name} 的本批次体测记录？`, '删除记录', { type: 'warning' }); await http.delete(`/physical-fitness/records/${row.id}`); ElMessage.success('记录已删除'); await openBatch(selected.value) }
  catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
async function downloadTemplate() { try { await downloadApiFile(`/physical-fitness/batches/${selected.value.id}/template`, `体测数据-${selected.value.academicYear}.xlsx`) } catch (error) { ElMessage.error(apiErrorMessage(error)) } }
async function importExcel(event: Event) {
  const input = event.target as HTMLInputElement; const file = input.files?.[0]; input.value = ''; if (!file) return
  const body = new FormData(); body.append('file', file); saving.value = true
  try { await http.post(`/physical-fitness/batches/${selected.value.id}/import`, body, { headers: { 'Content-Type': 'multipart/form-data' } }); ElMessage.success('体测数据导入并计分完成'); await openBatch(selected.value); await load() }
  catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { saving.value = false }
}
async function publish() {
  saving.value = true
  try { await http.post(`/physical-fitness/batches/${selected.value.id}/publish`); publishDialog.value = false; ElMessage.success('体测结果已发布，学生现在可以查看'); await openBatch(selected.value); await load() }
  catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { saving.value = false }
}
onMounted(load)
</script>

<template>
  <main class="fitness-page">
    <header class="fitness-hero"><div><span>PHYSICAL HEALTH</span><h1>{{ isStudent ? '我的体测' : '体测管理' }}</h1><p>{{ isStudent ? '查看每学年体质健康测试的单项成绩、综合得分与等级。' : '按照国家学生体质健康标准维护、计分并发布体测结果。' }}</p></div><el-button v-if="canManage" type="primary" :icon="Plus" @click="batchDialog = true">新建体测批次</el-button></header>

    <template v-if="isStudent">
      <section v-for="record in mine" :key="record.id" class="student-card">
        <div class="student-summary"><div><small>{{ record.academicYear }} · {{ record.testDate }}</small><h2>{{ record.batchName }}</h2><p>{{ record.standardVersion }}</p></div><div v-if="record.status === 1" class="total-score"><strong>{{ scoreText(record.totalScore) }}</strong><span>总分</span><el-tag :type="gradeType(record.grade)">{{ gradeLabels[record.grade] }}</el-tag></div><el-tag v-else :type="statusType(record.status)" size="large">{{ statusLabels[record.status] }}</el-tag></div>
        <p v-if="record.specialReason" class="special-note">{{ record.specialReason }}</p>
        <div v-if="record.status === 1" class="metric-grid"><article v-for="item in record.items.filter((x: Item) => Number(x.itemCode) >= 3)" :key="item.itemCode"><span>{{ itemLabels[item.itemCode] }}</span><b>{{ item.itemCode === 9 ? duration(item.value) : `${item.value} ${item.unit}` }}</b><small>单项 {{ scoreText(item.score) }} 分 · 折算 {{ scoreText(item.weightedScore) }}</small></article></div>
        <footer v-if="record.status === 1">标准分 {{ scoreText(record.standardScore) }} + 附加分 {{ scoreText(record.bonusScore) }}</footer>
      </section>
      <el-empty v-if="!loading && !mine.length" description="暂无已发布的体测结果" />
    </template>

    <template v-else>
      <section class="panel"><div class="panel-title"><div><h2>体测批次</h2><p>按学年建立批次，发布前可持续校验和修正。</p></div></div><div class="filters"><el-input v-model="batchKeyword" clearable placeholder="批次名称或学年" @keyup.enter="load(true)"/><el-select v-model="batchStatus" clearable placeholder="全部状态"><el-option label="草稿" :value="1"/><el-option label="已发布" :value="2"/></el-select><el-button :icon="Search" @click="load(true)">查询</el-button></div><el-table :data="batches" v-loading="loading" highlight-current-row @row-click="row => openBatch(row)"><el-table-column prop="academicYear" label="学年" width="120"/><el-table-column prop="name" label="批次名称" min-width="180"/><el-table-column prop="testDate" label="测试日期" width="120"/><el-table-column prop="recordCount" label="总记录" width="90"/><el-table-column prop="normalCount" label="正常" width="80"/><el-table-column prop="exemptCount" label="免测" width="80"/><el-table-column label="状态" width="120"><template #default="{ row }"><el-tag :type="row.status === 2 ? 'success' : 'info'">{{ row.status === 2 ? `已发布 ${row.publicationCount} 次` : '草稿' }}</el-tag></template></el-table-column></el-table><div v-if="batchCursors.length || batchHasMore" class="pager"><el-button :disabled="!batchCursors.length" @click="previousBatch">上一批</el-button><span>第 {{ batchPage }} 批</span><el-button type="primary" :disabled="!batchHasMore" @click="nextBatch">下一批</el-button></div></section>

      <section v-if="selected" class="panel records-panel"><div class="panel-title"><div><small>{{ selected.academicYear }} · {{ selected.testDate }}</small><h2>{{ selected.name }}</h2><p>{{ selected.standardVersion }}</p></div><div v-if="canManage" class="actions"><el-button :icon="Download" @click="downloadTemplate">下载模板</el-button><label class="upload"><Upload/>批量导入<input type="file" accept=".xlsx" @change="importExcel"/></label><el-button :icon="Plus" @click="editRecord()">新增记录</el-button><el-button type="success" :icon="Promotion" @click="publishDialog = true">发布</el-button></div></div><div class="filters"><el-input v-model="recordKeyword" clearable placeholder="学号或姓名" @keyup.enter="openBatch(selected)"/><el-select v-model="recordStatus" clearable placeholder="全部状态"><el-option v-for="(label, value) in statusLabels" :key="value" :label="label" :value="Number(value)"/></el-select><el-button :icon="Search" @click="openBatch(selected)">查询</el-button></div><el-table :data="records" v-loading="loading"><el-table-column prop="studentNumber" label="学号" width="140" fixed/><el-table-column prop="name" label="姓名" width="100"/><el-table-column prop="className" label="班级" min-width="150" show-overflow-tooltip/><el-table-column label="状态" width="90"><template #default="{ row }"><el-tag :type="statusType(row.status)">{{ statusLabels[row.status] }}</el-tag></template></el-table-column><el-table-column label="BMI" width="90"><template #default="{ row }">{{ itemValue(row, 3) ?? '—' }}</template></el-table-column><el-table-column label="标准分" width="90"><template #default="{ row }">{{ scoreText(row.standardScore) }}</template></el-table-column><el-table-column label="附加分" width="90"><template #default="{ row }">{{ scoreText(row.bonusScore) }}</template></el-table-column><el-table-column label="总分/等级" width="130"><template #default="{ row }"><template v-if="row.totalScore != null"><b>{{ scoreText(row.totalScore) }}</b> <el-tag size="small" :type="gradeType(row.grade)">{{ gradeLabels[row.grade] }}</el-tag></template><span v-else>—</span></template></el-table-column><el-table-column v-if="canManage" label="操作" width="130" fixed="right"><template #default="{ row }"><el-button link type="primary" @click="editRecord(row)">编辑</el-button><el-button link type="danger" @click="removeRecord(row)">删除</el-button></template></el-table-column></el-table><div v-if="recordCursors.length || recordHasMore" class="pager"><el-button :disabled="!recordCursors.length" @click="previousRecords">上一批</el-button><span>第 {{ recordPage }} 批</span><el-button type="primary" :disabled="!recordHasMore" @click="nextRecords">下一批</el-button></div></section>
    </template>

    <el-dialog v-model="batchDialog" title="新建体测批次" width="520px"><el-form label-position="top"><el-form-item label="批次名称" required><el-input v-model="batchForm.name" placeholder="如 2026 级秋季体测" maxlength="150"/></el-form-item><div class="form-grid"><el-form-item label="学年" required><el-input v-model="batchForm.academicYear" placeholder="2026-2027"/></el-form-item><el-form-item label="测试日期" required><el-date-picker v-model="batchForm.testDate" type="date" value-format="YYYY-MM-DD"/></el-form-item></div><p class="form-tip">新批次固定使用当前国家标准版本，已发布历史批次不会随标准升级而变化。</p></el-form><template #footer><el-button @click="batchDialog = false">取消</el-button><el-button type="primary" :loading="saving" @click="createBatch">建立批次</el-button></template></el-dialog>

    <el-dialog v-model="recordDialog" :title="recordForm.id ? '编辑体测记录' : '新增体测记录'" width="760px"><el-form label-position="top"><div class="form-grid three"><el-form-item label="学号" required><el-input v-model="recordForm.studentNumber" :disabled="!!recordForm.id" @blur="lookupStudent"/></el-form-item><el-form-item label="状态"><el-select v-model="recordForm.status"><el-option v-for="(label, value) in statusLabels" :key="value" :label="label" :value="Number(value)"/></el-select></el-form-item><el-form-item label="年级"><el-input-number v-model="recordForm.gradeLevel" :min="1" :max="4" placeholder="自动"/></el-form-item></div><p v-if="studentInfo" class="student-info">{{ studentInfo.name }} · {{ studentInfo.collegeName }} · {{ studentInfo.className }} · {{ Number(studentInfo.gender) === 1 ? '男' : '女' }}</p><template v-if="recordForm.status === 1"><div class="form-grid"><el-form-item label="身高（cm）"><el-input-number v-model="recordForm.heightCm" :min="80" :max="250" :precision="1"/></el-form-item><el-form-item label="体重（kg）"><el-input-number v-model="recordForm.weightKg" :min="20" :max="300" :precision="1"/></el-form-item><el-form-item label="肺活量（ml）"><el-input-number v-model="recordForm.vitalCapacityMl" :min="100" :max="10000"/></el-form-item><el-form-item label="50 米跑（秒）"><el-input-number v-model="recordForm.sprint50MSeconds" :min="4" :max="30" :precision="1"/></el-form-item><el-form-item label="坐位体前屈（cm）"><el-input-number v-model="recordForm.sitAndReachCm" :min="-40" :max="60" :precision="1"/></el-form-item><el-form-item label="立定跳远（cm）"><el-input-number v-model="recordForm.standingLongJumpCm" :min="50" :max="400"/></el-form-item><el-form-item :label="Number(studentInfo?.gender) === 2 ? '1 分钟仰卧起坐（次）' : '引体向上（次）'"><el-input-number v-model="recordForm.strengthCount" :min="0" :max="200"/></el-form-item><el-form-item :label="Number(studentInfo?.gender) === 2 ? '800 米跑（总秒数）' : '1000 米跑（总秒数）'"><el-input-number v-model="recordForm.enduranceRunSeconds" :min="120" :max="1200"/></el-form-item></div></template><el-form-item v-else label="特殊情况原因" :required="[3,4].includes(recordForm.status)"><el-input v-model="recordForm.specialReason" type="textarea" :rows="2" maxlength="500" show-word-limit/></el-form-item><el-form-item label="备注"><el-input v-model="recordForm.notes" maxlength="500"/></el-form-item></el-form><template #footer><el-button @click="recordDialog = false">取消</el-button><el-button type="primary" :loading="saving" @click="saveRecord">保存并计分</el-button></template></el-dialog>

    <el-dialog v-model="publishDialog" title="发布体测结果" width="460px"><p>发布后，本批次记录将立即对学生可见。更正记录会使批次回到草稿状态，需要重新发布。</p><template #footer><el-button @click="publishDialog = false">取消</el-button><el-button type="success" :loading="saving" @click="publish">确认发布</el-button></template></el-dialog>
  </main>
</template>

<style scoped>
.fitness-page{--ink:#16302d;--muted:#6c7f7b;--line:#dce8e5;padding-bottom:40px}.fitness-hero{display:flex;justify-content:space-between;align-items:end;gap:24px;padding:28px 0 24px;border-bottom:1px solid var(--line);margin-bottom:20px}.fitness-hero span,.panel-title small{color:#087f78;font-size:11px;letter-spacing:.16em;font-weight:800}.fitness-hero h1,.panel-title h2,.student-summary h2{margin:7px 0;color:var(--ink)}.fitness-hero p,.panel-title p,.student-summary p{margin:0;color:var(--muted);line-height:1.65}.panel,.student-card{background:#fff;border:1px solid var(--line);border-radius:15px;box-shadow:0 12px 32px rgba(32,78,68,.06);margin-bottom:18px;overflow:hidden}.panel-title,.student-summary{display:flex;justify-content:space-between;align-items:center;gap:20px;padding:20px 22px 14px}.panel-title h2,.student-summary h2{font-size:20px}.actions,.filters,.pager{display:flex;align-items:center;gap:8px;flex-wrap:wrap}.filters{padding:0 22px 16px}.filters .el-input{max-width:280px}.filters .el-select{width:140px}.actions{justify-content:flex-end}.upload{display:inline-flex;align-items:center;gap:6px;border:1px solid #dcdfe6;border-radius:4px;padding:8px 14px;color:#606266;cursor:pointer;font-size:14px}.upload input{display:none}.pager{justify-content:flex-end;padding:14px 22px;color:var(--muted);font-size:13px}.total-score{display:grid;grid-template-columns:auto auto;align-items:center;column-gap:8px;text-align:right}.total-score strong{font-size:32px;color:#087f78;grid-row:1/3}.total-score span{font-size:12px;color:var(--muted)}.metric-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(160px,1fr));gap:10px;padding:8px 22px 20px}.metric-grid article{padding:14px;border-radius:12px;background:#f4f8f7;border:1px solid #e5efed}.metric-grid span,.metric-grid small{display:block;color:var(--muted);font-size:12px}.metric-grid b{display:block;margin:6px 0;color:var(--ink);font-size:17px}.student-card footer,.special-note{padding:12px 22px;background:#f7faf9;color:var(--muted);border-top:1px solid var(--line)}.form-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:0 16px}.form-grid.three{grid-template-columns:repeat(3,minmax(0,1fr))}.form-grid :deep(.el-input-number),.form-grid :deep(.el-select),.form-grid :deep(.el-date-editor){width:100%}.form-tip,.student-info{padding:10px 12px;background:#eef8f6;border-left:3px solid #087f78;color:#42635e;font-size:13px}.student-info{margin:0 0 14px}.records-panel{margin-top:20px}@media(max-width:760px){.fitness-hero,.panel-title,.student-summary{display:block}.fitness-hero .el-button,.actions{margin-top:16px}.actions{justify-content:flex-start}.form-grid,.form-grid.three{grid-template-columns:1fr}.metric-grid{grid-template-columns:1fr 1fr}.total-score{text-align:left;margin-top:14px;justify-content:start}}
</style>
