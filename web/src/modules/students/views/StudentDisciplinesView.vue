<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import { downloadApiFile } from '../../../api/excel'
import { onMounted, reactive, ref } from 'vue'
import { useRoute } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../../../api/http'
import { useAuthStore } from '../../../stores/auth'

const { t } = useI18n()
const auth = useAuthStore()
const rows = ref<any[]>([]), total = ref(0), page = ref(1), keyword = ref(''), state = ref('')
const disciplineType = ref(''), dateRange = ref<string[]>([])
const students = ref<any[]>([]), selected = ref<any>(null), detailOpen = ref(false), createOpen = ref(false), busy = ref(false)
const form = reactive({ studentId: '', disciplineType: '', facts: '', basis: '', decisionNumber: '', decisionAuthority: '', decisionDate: '', effectiveDate: '' })
const editingId = ref('')
const attachments = ref<any[]>([])
const types = ref<{ id: string; name: string; isEnabled: boolean }[]>([]), typesOpen = ref(false), typesText = ref('')
const states = ["Draft", "Submitted", "CollegeApproved", "Effective", "Rejected", "Withdrawn", "Lifted", "Revoked"] as const
const stateLabel = (state: string) => states.some(value => value === state) ? t(`studentDisciplines.states.${state}`) : state
const roles = () => auth.user?.roles ?? []
const has = (...names: string[]) => names.some(x => roles().includes(x))
const filters = () => ({ keyword: keyword.value || undefined, state: state.value || undefined, disciplineType: disciplineType.value || undefined, dateFrom: dateRange.value?.[0], dateTo: dateRange.value?.[1] })
async function loadTypes() { try { types.value = (await http.get('/student-disciplines/types')).data } catch (e) { ElMessage.error(apiErrorMessage(e)) } }
function editTypes() { typesText.value = types.value.filter(x => x.isEnabled).map(x => x.name).join('\n'); typesOpen.value = true }
async function saveTypes() { try { await http.put('/student-disciplines/types', typesText.value.split('\n').map(x => x.trim()).filter(Boolean)); typesOpen.value = false; await loadTypes(); ElMessage.success(t('studentDisciplines.typesSaved')) } catch (e) { ElMessage.error(apiErrorMessage(e)) } }
const exportDialog = ref<InstanceType<typeof CustomExportDialog>>()
async function openExportDialog() {
  try { const { data } = await http.get<string[]>('/student-disciplines/export-columns'); exportDialog.value?.open(data, t('studentDisciplines.exportName')) }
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
async function download(file: { id: string; fileName: string }) {
  try {
    await downloadApiFile(`/student-disciplines/${selected.value.id}/attachments/${file.id}`, file.fileName, undefined, file.fileName)
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}
async function create() {
  if (Object.values(form).some(x => !x.trim())) { ElMessage.warning(t('studentDisciplines.completeFields')); return }
  try { const id = editingId.value || (await http.post('/student-disciplines', form)).data.id; if (editingId.value) await http.put(`/student-disciplines/${id}`, form); createOpen.value = false; editingId.value = ''; Object.assign(form, { studentId: '', disciplineType: '', facts: '', basis: '', decisionNumber: '', decisionAuthority: '', decisionDate: '', effectiveDate: '' }); await load(); await detail(id) } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
function edit() { editingId.value = selected.value.id; for (const key of Object.keys(form) as (keyof typeof form)[]) form[key] = selected.value[key]; students.value = [{ id: selected.value.studentId, studentNumber: selected.value.studentNumber, name: selected.value.name, className: '' }]; detailOpen.value = false; createOpen.value = true }
async function transition(next: string) {
  try {
    const result = await ElMessageBox.prompt(t('studentDisciplines.enterComment'), t('studentDisciplines.confirmTransition', { state: stateLabel(next) }), { inputValue: '', inputValidator: value => !['Rejected', 'Lifted', 'Revoked'].includes(next) || !!value?.trim() || t('studentDisciplines.reasonRequired') })
    await http.post(`/student-disciplines/${selected.value.id}/transition`, { state: next, comment: result.value || null }); ElMessage.success(t('studentDisciplines.transitionDone')); await load(); await detail(selected.value.id)
  } catch (e) { if (e !== 'cancel' && e !== 'close') ElMessage.error(apiErrorMessage(e)) }
}
const route = useRoute()
onMounted(() => { void load(); void loadTypes(); const id = route.query.id; if (typeof id === 'string') void detail(id) })
</script>

<template>
  <div class="page-container">
    <header class="page-intro">
      <div><h2>{{ t('studentDisciplines.title') }}</h2></div>
    </header>
    <el-alert :title="t('studentDisciplines.privacyNotice')" type="info" :closable="false" show-icon />
    <div style="display:flex;gap:12px;margin:16px 0;flex-wrap:wrap">
      <el-input v-model="keyword" :placeholder="t('studentDisciplines.studentSearch')" clearable style="width:220px" @keyup.enter="page = 1; load()" />
      <el-select v-model="state" clearable :placeholder="t('studentDisciplines.status')" style="width:160px"><el-option v-for="key in states" :key="key" :label="stateLabel(key)" :value="key" /></el-select>
      <el-input v-model="disciplineType" clearable :placeholder="t('studentDisciplines.type')" style="width:160px" /><el-date-picker v-model="dateRange" type="daterange" value-format="YYYY-MM-DD" :start-placeholder="t('studentDisciplines.decisionDateFrom')" :end-placeholder="t('studentDisciplines.decisionDateTo')" />
      <el-button @click="page = 1; load()">{{ t('studentDisciplines.search') }}</el-button><el-button @click="openExportDialog">{{ t('studentDisciplines.export') }}</el-button><el-button v-if="has('StudentAffairsAdmin', 'AcademicAdmin', 'SuperAdmin')" @click="editTypes">{{ t('studentDisciplines.manageTypes') }}</el-button><el-button type="primary" @click="editingId = ''; Object.assign(form, { studentId: '', disciplineType: '', facts: '', basis: '', decisionNumber: '', decisionAuthority: '', decisionDate: '', effectiveDate: '' }); createOpen = true">{{ t('studentDisciplines.create') }}</el-button>
    </div>
    <el-table v-loading="busy" :data="rows"><el-table-column prop="studentNumber" :label="t('studentDisciplines.studentNumber')" /><el-table-column prop="name" :label="t('studentDisciplines.studentName')" /><el-table-column prop="className" :label="t('studentDisciplines.className')" /><el-table-column prop="disciplineType" :label="t('studentDisciplines.type')" /><el-table-column :label="t('studentDisciplines.status')"><template #default="{ row }">{{ stateLabel(row.state) }}</template></el-table-column><el-table-column prop="decisionDate" :label="t('studentDisciplines.decisionDate')" /><el-table-column :label="t('studentDisciplines.actions')"><template #default="{ row }"><el-button link type="primary" @click="detail(row.id)">{{ t('studentDisciplines.details') }}</el-button></template></el-table-column></el-table>
    <el-pagination v-model:current-page="page" :page-size="20" :total="total" layout="total, prev, pager, next" @current-change="load" />
    <el-dialog v-model="createOpen" :title="t('studentDisciplines.draftTitle')" width="650px"><el-form label-position="top">
      <el-form-item :label="t('studentDisciplines.student')"><el-select v-model="form.studentId" :disabled="!!editingId" filterable remote :remote-method="searchStudents" :placeholder="t('studentDisciplines.searchStudent')" style="width:100%"><el-option v-for="s in students" :key="s.id" :value="s.id" :label="`${s.studentNumber} ${s.name} ${s.className}`" /></el-select></el-form-item>
      <el-form-item :label="t('studentDisciplines.type')"><el-select v-model="form.disciplineType" :placeholder="t('studentDisciplines.selectType')"><el-option v-if="editingId && form.disciplineType && !types.some(x => x.isEnabled && x.name === form.disciplineType)" :label="t('studentDisciplines.historicalType', { type: form.disciplineType })" :value="form.disciplineType" /><el-option v-for="item in types.filter(x => x.isEnabled)" :key="item.id" :label="item.name" :value="item.name" /></el-select><span v-if="!types.some(x => x.isEnabled)">{{ t('studentDisciplines.noTypes') }}</span></el-form-item><el-form-item :label="t('studentDisciplines.facts')"><el-input v-model="form.facts" type="textarea" maxlength="4000" /></el-form-item><el-form-item :label="t('studentDisciplines.basis')"><el-input v-model="form.basis" type="textarea" maxlength="2000" /></el-form-item><el-form-item :label="t('studentDisciplines.decisionNumber')"><el-input v-model="form.decisionNumber" maxlength="200" /></el-form-item><el-form-item :label="t('studentDisciplines.decisionAuthority')"><el-input v-model="form.decisionAuthority" maxlength="200" /></el-form-item><el-form-item :label="t('studentDisciplines.decisionDate')"><el-date-picker v-model="form.decisionDate" value-format="YYYY-MM-DD" /></el-form-item><el-form-item :label="t('studentDisciplines.effectiveDate')"><el-date-picker v-model="form.effectiveDate" value-format="YYYY-MM-DD" /></el-form-item>
    </el-form><template #footer><el-button @click="createOpen = false">{{ t('studentDisciplines.cancel') }}</el-button><el-button type="primary" @click="create">{{ t('studentDisciplines.save') }}</el-button></template></el-dialog>
    <el-dialog v-model="detailOpen" :title="t('studentDisciplines.detailTitle')" width="700px" v-if="selected"><el-descriptions :column="1" border><el-descriptions-item :label="t('studentDisciplines.student')">{{ selected.studentNumber }} {{ selected.name }}</el-descriptions-item><el-descriptions-item :label="t('studentDisciplines.type')">{{ selected.disciplineType }}</el-descriptions-item><el-descriptions-item :label="t('studentDisciplines.facts')">{{ selected.facts }}</el-descriptions-item><el-descriptions-item :label="t('studentDisciplines.basis')">{{ selected.basis }}</el-descriptions-item><el-descriptions-item :label="t('studentDisciplines.reference')">{{ selected.decisionNumber }}</el-descriptions-item><el-descriptions-item :label="t('studentDisciplines.decisionAuthority')">{{ selected.decisionAuthority }}</el-descriptions-item><el-descriptions-item :label="t('studentDisciplines.decisionAndEffectiveDates')">{{ selected.decisionDate }} / {{ selected.effectiveDate }}</el-descriptions-item><el-descriptions-item :label="t('studentDisciplines.status')">{{ stateLabel(selected.state) }}</el-descriptions-item></el-descriptions>
      <h3>{{ t('studentDisciplines.attachments') }}</h3><div v-for="file in attachments" :key="file.id"><el-button link type="primary" @click="download(file)">{{ file.fileName }}</el-button></div><input v-if="['Draft', 'Rejected', 'Withdrawn'].includes(selected.state) && selected.createdByUserId === auth.user?.id" type="file" multiple accept=".pdf,.jpg,.jpeg,.png" @change="upload" /><p>{{ t('studentDisciplines.attachmentHint') }}</p>
      <h3>{{ t('studentDisciplines.history') }}</h3><el-table :data="selected.events"><el-table-column :label="t('studentDisciplines.stateChange')"><template #default="{ row }">{{ stateLabel(row.fromState) }} → {{ stateLabel(row.toState) }}</template></el-table-column><el-table-column prop="actorUserId" :label="t('studentDisciplines.actorId')" /><el-table-column prop="occurredAt" :label="t('studentDisciplines.time')" /><el-table-column prop="comment" :label="t('studentDisciplines.comment')" /><el-table-column :label="t('studentDisciplines.snapshot')"><template #default="{ row }"><el-popover v-if="row.snapshotJson" trigger="click" width="450"><template #reference><el-button link type="primary">{{ t('studentDisciplines.view') }}</el-button></template><pre style="white-space:pre-wrap;overflow-wrap:anywhere">{{ JSON.stringify(JSON.parse(row.snapshotJson), null, 2) }}</pre></el-popover></template></el-table-column></el-table>
      <template #footer><template v-if="['Draft', 'Rejected', 'Withdrawn'].includes(selected.state) && selected.createdByUserId === auth.user?.id"><el-button @click="edit">{{ t('studentDisciplines.edit') }}</el-button><el-button type="primary" @click="transition('Submitted')">{{ t('studentDisciplines.submit') }}</el-button></template><template v-if="selected.state === 'Submitted'"><el-button v-if="selected.createdByUserId === auth.user?.id" @click="transition('Withdrawn')">{{ t('studentDisciplines.withdraw') }}</el-button><template v-if="has('CollegeAdmin', 'SuperAdmin')"><el-button type="success" @click="transition('CollegeApproved')">{{ t('studentDisciplines.collegeApprove') }}</el-button><el-button type="danger" @click="transition('Rejected')">{{ t('studentDisciplines.reject') }}</el-button></template></template><template v-if="selected.state === 'CollegeApproved' && has('StudentAffairsAdmin', 'AcademicAdmin', 'SuperAdmin')"><el-button type="success" @click="transition('Effective')">{{ t('studentDisciplines.finalApprove') }}</el-button><el-button type="danger" @click="transition('Rejected')">{{ t('studentDisciplines.reject') }}</el-button></template><template v-if="selected.state === 'Effective' && has('StudentAffairsAdmin', 'AcademicAdmin', 'SuperAdmin')"><el-button @click="transition('Lifted')">{{ t('studentDisciplines.lift') }}</el-button><el-button type="danger" @click="transition('Revoked')">{{ t('studentDisciplines.revoke') }}</el-button></template></template>
    </el-dialog>
    <el-dialog v-model="typesOpen" :title="t('studentDisciplines.manageTypes')" width="500px"><p>{{ t('studentDisciplines.manageTypesHint') }}</p><el-input v-model="typesText" type="textarea" :rows="8" /><template #footer><el-button @click="typesOpen = false">{{ t('studentDisciplines.cancel') }}</el-button><el-button type="primary" @click="saveTypes">{{ t('studentDisciplines.save') }}</el-button></template></el-dialog>
  </div>
  <CustomExportDialog ref="exportDialog" @export="exportRecords" />
</template>
