<script setup lang="ts">
import CustomExportDialog from '../components/CustomExportDialog.vue'
import { downloadApiFile } from '../api/excel'
import { onMounted, reactive, ref } from 'vue'
import { useRoute } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import { useAuthStore } from '../stores/auth'

const auth = useAuthStore()
const rows = ref<any[]>([]), total = ref(0), page = ref(1), keyword = ref(''), state = ref('')
const disciplineType = ref(''), dateRange = ref<string[]>([])
const students = ref<any[]>([]), selected = ref<any>(null), detailOpen = ref(false), createOpen = ref(false), busy = ref(false)
const form = reactive({ studentId: '', disciplineType: '', facts: '', basis: '', decisionNumber: '', decisionAuthority: '', decisionDate: '', effectiveDate: '' })
const editingId = ref('')
const attachments = ref<any[]>([])
const types = ref<{ id: string; name: string; isEnabled: boolean }[]>([]), typesOpen = ref(false), typesText = ref('')
const labels: Record<string, string> = { Draft: '草稿', Submitted: '待院系审核', CollegeApproved: '待校级审核', Effective: '已批准', Rejected: '已驳回', Withdrawn: '已撤回', Lifted: '已解除', Revoked: '已撤销' }
const roles = () => auth.user?.roles ?? []
const has = (...names: string[]) => names.some(x => roles().includes(x))
const filters = () => ({ keyword: keyword.value || undefined, state: state.value || undefined, disciplineType: disciplineType.value || undefined, dateFrom: dateRange.value?.[0], dateTo: dateRange.value?.[1] })
async function loadTypes() { try { types.value = (await http.get('/student-disciplines/types')).data } catch (e) { ElMessage.error(apiErrorMessage(e)) } }
function editTypes() { typesText.value = types.value.filter(x => x.isEnabled).map(x => x.name).join('\n'); typesOpen.value = true }
async function saveTypes() { try { await http.put('/student-disciplines/types', typesText.value.split('\n').map(x => x.trim()).filter(Boolean)); typesOpen.value = false; await loadTypes(); ElMessage.success('处分类型已保存') } catch (e) { ElMessage.error(apiErrorMessage(e)) } }
const exportDialog = ref<InstanceType<typeof CustomExportDialog>>()
async function openExportDialog() {
  try { const { data } = await http.get<string[]>('/student-disciplines/export-columns'); exportDialog.value?.open(data, '处分记录') }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function exportRecords(columns: number[], filename: string, format: string) {
  try { await downloadApiFile('/student-disciplines/export', filename, { params: { ...filters(), columns: columns.join(','), format } }, filename) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function load() {
  busy.value = true
  try { const { data } = await http.get('/student-disciplines', { params: { page: page.value, pageSize: 20, ...filters() } }); rows.value = data.items; total.value = data.total }
  catch (e) { ElMessage.error(apiErrorMessage(e)) } finally { busy.value = false }
}
async function searchStudents(query: string) {
  if (query.trim().length < 2) { students.value = []; return }
  try { const { data } = await http.get('/student-disciplines/students', { params: { keyword: query } }); students.value = data } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
async function detail(id: string) {
  try { const { data } = await http.get(`/student-disciplines/${id}`); selected.value = data; attachments.value = (await http.get(`/student-disciplines/${id}/attachments`)).data; detailOpen.value = true } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
async function upload(event: Event) { const input = event.target as HTMLInputElement; const files = Array.from(input.files ?? []); if (!files.length) return; const body = new FormData(); files.forEach(file => body.append('files', file)); try { await http.post(`/student-disciplines/${selected.value.id}/attachments`, body); await detail(selected.value.id) } catch (e) { ElMessage.error(apiErrorMessage(e)) } finally { input.value = '' } }
async function download(file: any) { try { const response = await http.get(`/student-disciplines/${selected.value.id}/attachments/${file.id}`, { responseType: 'blob' }); const url = URL.createObjectURL(response.data); const link = document.createElement('a'); link.href = url; link.download = file.fileName; link.click(); setTimeout(() => URL.revokeObjectURL(url), 1000) } catch (e) { ElMessage.error(apiErrorMessage(e)) } }
async function create() {
  if (Object.values(form).some(x => !x.trim())) { ElMessage.warning('请填写全部字段'); return }
  try { const id = editingId.value || (await http.post('/student-disciplines', form)).data.id; if (editingId.value) await http.put(`/student-disciplines/${id}`, form); createOpen.value = false; editingId.value = ''; Object.assign(form, { studentId: '', disciplineType: '', facts: '', basis: '', decisionNumber: '', decisionAuthority: '', decisionDate: '', effectiveDate: '' }); await load(); await detail(id) } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
function edit() { editingId.value = selected.value.id; for (const key of Object.keys(form) as (keyof typeof form)[]) form[key] = selected.value[key]; students.value = [{ id: selected.value.studentId, studentNumber: selected.value.studentNumber, name: selected.value.name, className: '' }]; detailOpen.value = false; createOpen.value = true }
async function transition(next: string) {
  try {
    const result = await ElMessageBox.prompt('请输入处理意见', `确认${labels[next]}`, { inputValue: '', inputValidator: value => !['Rejected', 'Lifted', 'Revoked'].includes(next) || !!value?.trim() || '请填写处理原因' })
    await http.post(`/student-disciplines/${selected.value.id}/transition`, { state: next, comment: result.value || null }); ElMessage.success('操作成功'); await load(); await detail(selected.value.id)
  } catch (e) { if (e !== 'cancel' && e !== 'close') ElMessage.error(apiErrorMessage(e)) }
}
const route = useRoute()
onMounted(() => { void load(); void loadTypes(); const id = route.query.id; if (typeof id === 'string') void detail(id) })
</script>

<template>
  <div class="page-container">
    <h2>处分管理</h2>
    <el-alert title="处分记录涉及学生敏感信息，请仅在工作需要时查看。" type="info" :closable="false" show-icon />
    <div style="display:flex;gap:12px;margin:16px 0;flex-wrap:wrap">
      <el-input v-model="keyword" placeholder="学号或姓名" clearable style="width:220px" @keyup.enter="page = 1; load()" />
      <el-select v-model="state" clearable placeholder="状态" style="width:160px"><el-option v-for="(label, key) in labels" :key="key" :label="label" :value="key" /></el-select>
      <el-input v-model="disciplineType" clearable placeholder="处分类型" style="width:160px" /><el-date-picker v-model="dateRange" type="daterange" value-format="YYYY-MM-DD" start-placeholder="决定日期起" end-placeholder="决定日期止" />
      <el-button @click="page = 1; load()">查询</el-button><el-button @click="openExportDialog">导出筛选结果</el-button><el-button v-if="has('StudentAffairsAdmin', 'AcademicAdmin', 'SuperAdmin')" @click="editTypes">维护处分类型</el-button><el-button type="primary" @click="editingId = ''; Object.assign(form, { studentId: '', disciplineType: '', facts: '', basis: '', decisionNumber: '', decisionAuthority: '', decisionDate: '', effectiveDate: '' }); createOpen = true">新增处分</el-button>
    </div>
    <el-table v-loading="busy" :data="rows"><el-table-column prop="studentNumber" label="学号" /><el-table-column prop="name" label="姓名" /><el-table-column prop="className" label="班级" /><el-table-column prop="disciplineType" label="处分类型" /><el-table-column label="状态"><template #default="{ row }">{{ labels[row.state] }}</template></el-table-column><el-table-column prop="decisionDate" label="决定日期" /><el-table-column label="操作"><template #default="{ row }"><el-button link type="primary" @click="detail(row.id)">详情</el-button></template></el-table-column></el-table>
    <el-pagination v-model:current-page="page" :page-size="20" :total="total" layout="total, prev, pager, next" @current-change="load" />
    <el-dialog v-model="createOpen" title="新增处分草稿" width="650px"><el-form label-position="top">
      <el-form-item label="学生"><el-select v-model="form.studentId" :disabled="!!editingId" filterable remote :remote-method="searchStudents" placeholder="输入学号或姓名搜索" style="width:100%"><el-option v-for="s in students" :key="s.id" :value="s.id" :label="`${s.studentNumber} ${s.name} ${s.className}`" /></el-select></el-form-item>
      <el-form-item label="处分类型"><el-select v-model="form.disciplineType" placeholder="请选择处分类型"><el-option v-if="editingId && form.disciplineType && !types.some(x => x.isEnabled && x.name === form.disciplineType)" :label="form.disciplineType + '（历史类型）'" :value="form.disciplineType" /><el-option v-for="item in types.filter(x => x.isEnabled)" :key="item.id" :label="item.name" :value="item.name" /></el-select><span v-if="!types.some(x => x.isEnabled)">请联系校级管理员维护处分类型。</span></el-form-item><el-form-item label="事实与理由"><el-input v-model="form.facts" type="textarea" maxlength="4000" /></el-form-item><el-form-item label="处分依据"><el-input v-model="form.basis" type="textarea" maxlength="2000" /></el-form-item><el-form-item label="决定文号"><el-input v-model="form.decisionNumber" maxlength="200" /></el-form-item><el-form-item label="决定机构"><el-input v-model="form.decisionAuthority" maxlength="200" /></el-form-item><el-form-item label="决定日期"><el-date-picker v-model="form.decisionDate" value-format="YYYY-MM-DD" /></el-form-item><el-form-item label="生效日期"><el-date-picker v-model="form.effectiveDate" value-format="YYYY-MM-DD" /></el-form-item>
    </el-form><template #footer><el-button @click="createOpen = false">取消</el-button><el-button type="primary" @click="create">保存</el-button></template></el-dialog>
    <el-dialog v-model="detailOpen" title="处分详情" width="700px" v-if="selected"><el-descriptions :column="1" border><el-descriptions-item label="学生">{{ selected.studentNumber }} {{ selected.name }}</el-descriptions-item><el-descriptions-item label="处分类型">{{ selected.disciplineType }}</el-descriptions-item><el-descriptions-item label="事实与理由">{{ selected.facts }}</el-descriptions-item><el-descriptions-item label="处分依据">{{ selected.basis }}</el-descriptions-item><el-descriptions-item label="文号">{{ selected.decisionNumber }}</el-descriptions-item><el-descriptions-item label="决定机构">{{ selected.decisionAuthority }}</el-descriptions-item><el-descriptions-item label="决定 / 生效日期">{{ selected.decisionDate }} / {{ selected.effectiveDate }}</el-descriptions-item><el-descriptions-item label="状态">{{ labels[selected.state] }}</el-descriptions-item></el-descriptions>
      <h3>附件</h3><div v-for="file in attachments" :key="file.id"><el-button link type="primary" @click="download(file)">{{ file.fileName }}</el-button></div><input v-if="['Draft', 'Rejected', 'Withdrawn'].includes(selected.state) && selected.createdByUserId === auth.user?.id" type="file" multiple accept=".pdf,.jpg,.jpeg,.png" @change="upload" /><p>支持 PDF、JPG、PNG，单个文件不超过 10 MiB，最多 5 个。</p>
      <h3>办理记录</h3><el-table :data="selected.events"><el-table-column label="状态变化"><template #default="{ row }">{{ labels[row.fromState] }} → {{ labels[row.toState] }}</template></el-table-column><el-table-column prop="actorUserId" label="操作人 ID" /><el-table-column prop="occurredAt" label="时间" /><el-table-column prop="comment" label="意见" /><el-table-column label="当时内容"><template #default="{ row }"><el-popover v-if="row.snapshotJson" trigger="click" width="450"><template #reference><el-button link type="primary">查看</el-button></template><pre style="white-space:pre-wrap;overflow-wrap:anywhere">{{ JSON.stringify(JSON.parse(row.snapshotJson), null, 2) }}</pre></el-popover></template></el-table-column></el-table>
      <template #footer><template v-if="['Draft', 'Rejected', 'Withdrawn'].includes(selected.state) && selected.createdByUserId === auth.user?.id"><el-button @click="edit">修改</el-button><el-button type="primary" @click="transition('Submitted')">提交审核</el-button></template><template v-if="selected.state === 'Submitted'"><el-button v-if="selected.createdByUserId === auth.user?.id" @click="transition('Withdrawn')">撤回</el-button><template v-if="has('CollegeAdmin', 'SuperAdmin')"><el-button type="success" @click="transition('CollegeApproved')">院系通过</el-button><el-button type="danger" @click="transition('Rejected')">驳回</el-button></template></template><template v-if="selected.state === 'CollegeApproved' && has('StudentAffairsAdmin', 'AcademicAdmin', 'SuperAdmin')"><el-button type="success" @click="transition('Effective')">校级通过</el-button><el-button type="danger" @click="transition('Rejected')">驳回</el-button></template><template v-if="selected.state === 'Effective' && has('StudentAffairsAdmin', 'AcademicAdmin', 'SuperAdmin')"><el-button @click="transition('Lifted')">解除</el-button><el-button type="danger" @click="transition('Revoked')">撤销</el-button></template></template>
    </el-dialog>
    <el-dialog v-model="typesOpen" title="维护处分类型" width="500px"><p>每行填写一种类型；移除的类型将停用，历史记录保留原名称。</p><el-input v-model="typesText" type="textarea" :rows="8" /><template #footer><el-button @click="typesOpen = false">取消</el-button><el-button type="primary" @click="saveTypes">保存</el-button></template></el-dialog>
  </div>
  <CustomExportDialog ref="exportDialog" @export="exportRecords" />
</template>
