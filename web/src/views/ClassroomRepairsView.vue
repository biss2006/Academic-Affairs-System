<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import * as QRCode from 'qrcode'
import { ElMessage } from 'element-plus'
import http from '../api/http'
import { useAuthStore } from '../stores/auth'

const auth = useAuthStore()
const { locale, t } = useI18n()
const tickets = ref<any[]>([])
const workers = ref<any[]>([])
const classrooms = ref<any[]>([])
const loading = ref(false)
const status = ref<number | ''>('')
const assignVisible = ref(false)
const selected = ref<any>()
const assigneeId = ref('')
const completeVisible = ref(false)
const result = ref('')
const qrVisible = ref(false)
const qrDataUrl = ref('')
const qrUrl = ref('')
const qrClassroomId = ref('')
const equipmentVisible = ref(false)
const equipmentClassroomId = ref('')
const equipmentRows = ref<any[]>([])
const equipmentForm = ref({ name: '', category: 1, notes: '' })
const detailVisible = ref(false)
const detail = ref<any>()
const isManager = computed(() => auth.user?.roles.some(role => ['SuperAdmin', 'AcademicAdmin', 'MaintenanceAdmin'].includes(role)) ?? false)

async function load() {
  loading.value = true
  try {
    const { data } = await http.get('/classroom-repairs', { params: status.value ? { status: status.value } : {} })
    tickets.value = data
    if (isManager.value) {
      workers.value = (await http.get('/classroom-repairs/workers')).data
      classrooms.value = (await http.get('/classroom-repairs/classrooms')).data
    }
  } finally { loading.value = false }
}
async function assign(ticket: any) { selected.value = ticket; assigneeId.value = ticket.assignedToUserId ?? ''; assignVisible.value = true }
async function submitAssign() { await http.put(`/classroom-repairs/${selected.value.id}/assign`, { assignedToUserId: assigneeId.value }); ElMessage.success(t('repairManagement.messages.assigned')); assignVisible.value = false; load() }
async function start(ticket: any) { await http.put(`/classroom-repairs/${ticket.id}/start`); ElMessage.success(t('repairManagement.messages.started')); load() }
async function openComplete(ticket: any) { selected.value = ticket; result.value = ''; completeVisible.value = true }
async function submitComplete() { if (!result.value) return ElMessage.warning(t('repairManagement.messages.resultRequired')); await http.put(`/classroom-repairs/${selected.value.id}/complete`, { repairResult: result.value }); ElMessage.success(t('repairManagement.messages.completed')); completeVisible.value = false; load() }
async function showQr(ticket: any) { qrUrl.value = `${location.origin}${import.meta.env.BASE_URL.replace(/\/$/, '')}/classroom-repairs/report/${ticket.classroomId}`; qrDataUrl.value = await QRCode.toDataURL(qrUrl.value, { width: 280, margin: 1 }); qrVisible.value = true }
async function showClassroomQr() { if (!qrClassroomId.value) return ElMessage.warning(t('repairManagement.messages.selectClassroom')); await showQr({ classroomId: qrClassroomId.value }) }
async function loadEquipment() { if (!equipmentClassroomId.value) return; equipmentRows.value = (await http.get(`/classroom-repairs/classrooms/${equipmentClassroomId.value}/equipment`)).data }
async function addEquipment() { if (!equipmentForm.value.name) return ElMessage.warning(t('repairManagement.messages.equipmentRequired')); await http.post(`/classroom-repairs/classrooms/${equipmentClassroomId.value}/equipment`, equipmentForm.value); equipmentForm.value = { name: '', category: 1, notes: '' }; await loadEquipment() }
function statusValue(value: number | string) {
  if (typeof value === 'number') return value
  return ({ Submitted: 1, Assigned: 2, InProgress: 3, Completed: 4 } as Record<string, number>)[value] ?? 1
}
function statusName(value: number | string) { return t(`repairManagement.statuses.${statusValue(value)}`) }
function statusType(value: number | string) { const normalized = statusValue(value); return normalized === 4 ? 'success' : normalized === 3 ? 'warning' : normalized === 2 ? 'primary' : 'info' }
function openDetail(ticket: any) { detail.value = ticket; detailVisible.value = true }
onMounted(load)
</script>

<template>
  <section class="page-shell">
    <div class="page-heading"><div><p class="eyebrow">FACILITY CARE</p><h1>{{ t('repairManagement.title') }}</h1><p>{{ t('repairManagement.description') }}</p></div><div class="heading-actions"><el-button v-if="isManager" @click="equipmentVisible = true">{{ t('repairManagement.equipmentRecords') }}</el-button><el-button v-if="isManager" @click="qrDataUrl = ''; qrVisible = true">{{ t('repairManagement.generateRepairQr') }}</el-button><el-button @click="load">{{ t('repairManagement.refresh') }}</el-button></div></div>
    <el-card shadow="never"><div class="toolbar"><el-select v-model="status" clearable :placeholder="t('repairManagement.allStatuses')" @change="load"><el-option v-for="item in [1,2,3,4]" :key="item" :label="statusName(item)" :value="item" /></el-select></div>
      <el-table :data="tickets" v-loading="loading" stripe @row-click="openDetail"><el-table-column :label="t('repairManagement.venue')" min-width="160"><template #default="{ row }"><b>{{ row.buildingName }} · {{ row.classroomName }}</b><br><span>{{ row.equipmentName || row.faultItem }}</span></template></el-table-column><el-table-column prop="description" :label="t('repairManagement.issue')" min-width="240" show-overflow-tooltip /><el-table-column :label="t('repairManagement.status')" width="110"><template #default="{ row }"><el-tag :type="statusType(row.status)">{{ statusName(row.status) }}</el-tag></template></el-table-column><el-table-column :label="t('repairManagement.assignee')" width="120"><template #default="{ row }">{{ row.assigneeName || t('repairManagement.unassigned') }}</template></el-table-column><el-table-column :label="t('repairManagement.reportedAt')" width="170"><template #default="{ row }">{{ new Date(row.createdAt).toLocaleString(locale) }}</template></el-table-column><el-table-column fixed="right" :label="t('repairManagement.actions')" width="270"><template #default="{ row }"><el-button link @click.stop="openDetail(row)">{{ t('repairManagement.details') }}</el-button><el-button link @click.stop="showQr(row)">{{ t('repairManagement.repairQr') }}</el-button><el-button v-if="isManager && statusValue(row.status) !== 4" link type="primary" @click.stop="assign(row)">{{ t('repairManagement.assign') }}</el-button><el-button v-if="statusValue(row.status) === 2" link type="warning" @click.stop="start(row)">{{ t('repairManagement.start') }}</el-button><el-button v-if="statusValue(row.status) === 3" link type="success" @click.stop="openComplete(row)">{{ t('repairManagement.complete') }}</el-button></template></el-table-column></el-table></el-card>
    <el-dialog v-model="detailVisible" :title="t('repairManagement.detailTitle')" width="min(680px, calc(100vw - 32px))"><template v-if="detail"><div class="ticket-state"><el-tag :type="statusType(detail.status)">{{ statusName(detail.status) }}</el-tag><span>{{ detail.buildingName }} · {{ detail.classroomName }}</span></div><el-descriptions :column="1" border><el-descriptions-item :label="t('repairManagement.item')">{{ detail.equipmentName || detail.faultItem }}</el-descriptions-item><el-descriptions-item :label="t('repairManagement.detailsLabel')">{{ detail.description }}</el-descriptions-item><el-descriptions-item :label="t('repairManagement.reporter')">{{ detail.reporterName }} · {{ detail.reporterContact }}</el-descriptions-item><el-descriptions-item :label="t('repairManagement.assignee')">{{ detail.assigneeName || t('repairManagement.notAssigned') }}</el-descriptions-item><el-descriptions-item :label="t('repairManagement.reportedAt')">{{ new Date(detail.createdAt).toLocaleString(locale) }}</el-descriptions-item><el-descriptions-item v-if="detail.startedAt" :label="t('repairManagement.startedAt')">{{ new Date(detail.startedAt).toLocaleString(locale) }}</el-descriptions-item><el-descriptions-item v-if="detail.completedAt" :label="t('repairManagement.completedAt')">{{ new Date(detail.completedAt).toLocaleString(locale) }}</el-descriptions-item><el-descriptions-item v-if="detail.repairResult" :label="t('repairManagement.result')">{{ detail.repairResult }}</el-descriptions-item></el-descriptions></template></el-dialog>
    <el-dialog v-model="assignVisible" :title="t('repairManagement.assignTitle')" width="420px"><el-alert v-if="selected && statusValue(selected.status) === 1" :title="t('repairManagement.assignNotice')" type="warning" :closable="false" style="margin-bottom: 16px" /><el-select v-model="assigneeId" :placeholder="t('repairManagement.selectWorker')" style="width:100%"><el-option v-for="worker in workers" :key="worker.id" :label="worker.displayName" :value="worker.id" /></el-select><template #footer><el-button @click="assignVisible=false">{{ t('repairManagement.cancel') }}</el-button><el-button type="primary" @click="submitAssign">{{ t('repairManagement.confirmAssign') }}</el-button></template></el-dialog>
    <el-dialog v-model="completeVisible" :title="t('repairManagement.resultTitle')" width="520px"><el-input v-model="result" type="textarea" :rows="5" maxlength="2000" show-word-limit :placeholder="t('repairManagement.resultPlaceholder')" /><template #footer><el-button @click="completeVisible=false">{{ t('repairManagement.cancel') }}</el-button><el-button type="success" @click="submitComplete">{{ t('repairManagement.completeTicket') }}</el-button></template></el-dialog>
    <el-dialog v-model="equipmentVisible" :title="t('repairManagement.equipmentTitle')" width="620px"><el-select v-model="equipmentClassroomId" filterable :placeholder="t('repairManagement.selectClassroom')" style="width:100%" @change="loadEquipment"><el-option v-for="room in classrooms" :key="room.id" :label="`${room.buildingName} · ${room.name}`" :value="room.id" /></el-select><template v-if="equipmentClassroomId"><el-table :data="equipmentRows" size="small" class="equipment-table"><el-table-column prop="name" :label="t('repairManagement.equipment')"/><el-table-column :label="t('repairManagement.availability')" width="100"><template #default="{ row }"><el-tag :type="row.isAvailable ? 'success' : 'danger'">{{ row.isAvailable ? t('repairManagement.available') : t('repairManagement.unavailable') }}</el-tag></template></el-table-column><el-table-column prop="notes" :label="t('repairManagement.notes')"/></el-table><div class="equipment-add"><el-input v-model="equipmentForm.name" :placeholder="t('repairManagement.equipmentPlaceholder')"/><el-select v-model="equipmentForm.category"><el-option :label="t('repairManagement.categories.multimedia')" :value="1"/><el-option :label="t('repairManagement.categories.furniture')" :value="2"/><el-option :label="t('repairManagement.categories.utilities')" :value="3"/><el-option :label="t('repairManagement.categories.hvac')" :value="4"/><el-option :label="t('repairManagement.categories.other')" :value="5"/></el-select><el-button type="primary" @click="addEquipment">{{ t('repairManagement.add') }}</el-button></div></template></el-dialog>
    <el-dialog v-model="qrVisible" :title="t('repairManagement.qrTitle')" width="380px" center><el-select v-if="!qrDataUrl" v-model="qrClassroomId" filterable :placeholder="t('repairManagement.selectClassroom')" style="width:100%"><el-option v-for="room in classrooms" :key="room.id" :label="`${room.buildingName} · ${room.name}`" :value="room.id" /></el-select><el-button v-if="!qrDataUrl" type="primary" class="qr-generate" @click="showClassroomQr">{{ t('repairManagement.generateQr') }}</el-button><img v-if="qrDataUrl" :src="qrDataUrl" class="qr" :alt="t('repairManagement.qrAlt')"><p class="qr-hint">{{ t('repairManagement.qrHint') }}</p></el-dialog>
  </section>
</template>

<style scoped>
.page-shell { padding: 0; }.page-heading { display:flex; justify-content:space-between; gap:20px; align-items:flex-start; margin-bottom:0; }.heading-actions { display:flex; gap:10px; }.page-heading h1 { margin:7px 0; }.page-heading p { margin:0; color:var(--muted); }.eyebrow { color:var(--teal) !important; font-size:12px; font-weight:800; letter-spacing:.11em; }.toolbar { margin-bottom:0; }.toolbar .el-select { width:150px; }.qr { display:block; width:280px; margin:18px auto 0; }.qr-generate { width:100%; margin-top:14px; }.qr-hint { color:#728197; line-height:1.6; text-align:center; }.equipment-table { margin:16px 0; }.equipment-add { display:grid; grid-template-columns:1fr 110px auto; gap:10px; }.ticket-state{display:flex;align-items:center;gap:12px;margin-bottom:18px;color:#274a6c;font-weight:700}.page-shell :deep(.el-table__row){cursor:pointer} @media(max-width:600px){.page-shell{padding:0}.page-heading{display:block}.heading-actions{margin-top:14px}.equipment-add{grid-template-columns:1fr}}
</style>
