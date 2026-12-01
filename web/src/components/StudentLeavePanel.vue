<script setup lang="ts">
import { computed, onMounted, reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import AttachmentFileList from './AttachmentFileList.vue'
import { downloadApiFile } from '../api/excel'

const policyHintId = useId()
const props = defineProps<{ student: boolean; manager: boolean }>()
const emit = defineEmits<{ reviewed: [] }>()
const { locale } = useI18n()
const zh = computed(() => locale.value.startsWith('zh'))
const tr = (cn: string, en: string) => zh.value ? cn : en
const types: Record<string, [string, string]> = { Sick: ['病假', 'Sick leave'], Personal: ['事假', 'Personal leave'], Official: ['公假', 'Official leave'], Bereavement: ['丧假', 'Bereavement leave'], Other: ['其他', 'Other'] }
const statuses: Record<string, [string, string]> = { Submitted: ['待审核', 'Pending'], Approved: ['已通过', 'Approved'], Rejected: ['已驳回', 'Rejected'], Withdrawn: ['已撤回', 'Withdrawn'] }
const label = (map: Record<string, [string, string]>, key: string) => map[key]?.[zh.value ? 0 : 1] ?? key
const form = reactive({ type: 'Sick', startAt: '', endAt: '', reason: '' })
const rows = ref<any[]>([])
const dialog = ref(false)
const busy = ref(false)
const files = ref<File[]>([])
const fileInput = ref<HTMLInputElement | null>(null)
const filePolicy = ref({ allowedExtensions: '.pdf,.jpg,.jpeg,.png', maxFileBytes: 10485760, maxFileCount: 5 })
const attachmentDialog = ref(false)
const attachments = ref<{ id: string; fileName: string; length: number }[]>([])
const attachmentLeaveId = ref('')
function selectFiles(event: Event) {
  files.value = Array.from((event.target as HTMLInputElement).files ?? [])
}
async function showAttachments(row: any) {
  try {
    attachments.value = (await http.get(`/student-leave-attachments/${row.id}`)).data
    attachmentLeaveId.value = row.id
    attachmentDialog.value = true
  } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
async function downloadAttachment(file: { id: string; fileName: string }) {
  try {
    const response = await http.get(`/student-leave-attachments/${attachmentLeaveId.value}/${file.id}`, { responseType: 'blob' })
    const url = URL.createObjectURL(response.data)
    const link = document.createElement('a'); link.href = url; link.download = file.fileName; link.click()
    setTimeout(() => URL.revokeObjectURL(url), 1000)
  } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
async function downloadForm(row: any) {
  try { await downloadApiFile(`/student-leaves/${row.id}/form.docx`, 'student-leave.docx') }
  catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
const formatTime = (value: string) => new Date(value.endsWith('Z') ? value : value + 'Z').toLocaleString()
async function load() {
  try { rows.value = (await http.get(props.student ? '/student-leaves/mine' : '/student-leaves/pending')).data }
  catch (e) { ElMessage.error(apiErrorMessage(e) || tr('加载请假记录失败', 'Could not load leave requests')) }
}
async function focusLeave(id: string) {
  try { rows.value = (await http.get('/student-leaves/pending', { params: { id } })).data }
  catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
defineExpose({ focusLeave })
async function submit() {
  if (!form.startAt || !form.endAt || !form.reason.trim() || new Date(form.endAt) <= new Date(form.startAt)) {
    ElMessage.warning(tr('请填写有效的起止时间和事由', 'Enter a valid time range and reason')); return
  }
  const allowed = filePolicy.value.allowedExtensions.split(',').map(x => x.trim().toLowerCase())
  if (files.value.length > filePolicy.value.maxFileCount || files.value.reduce((total, file) => total + file.size, 0) > 104857600 || files.value.some(file => file.size === 0 || file.size > filePolicy.value.maxFileBytes || !allowed.some(ext => file.name.toLowerCase().endsWith(ext)))) {
    ElMessage.warning(tr('附件格式、大小或数量不符合要求', 'Attachment type, size or count does not meet the requirements')); return
  }
  busy.value = true
  try {
    const data = new FormData()
    data.append('type', form.type); data.append('startAt', new Date(form.startAt).toISOString()); data.append('endAt', new Date(form.endAt).toISOString()); data.append('reason', form.reason)
    files.value.forEach(file => data.append('files', file))
    await http.post('/student-leave-attachments', data, { timeout: 120000 })
    files.value = []; if (fileInput.value) fileInput.value.value = ''
    dialog.value = false; form.reason = ''; form.startAt = ''; form.endAt = ''; await load()
    ElMessage.success(tr('申请已提交', 'Request submitted'))
  } catch (e) { ElMessage.error(apiErrorMessage(e) || tr('提交失败', 'Submission failed')) } finally { busy.value = false }
}
async function withdraw(row: any) {
  try { await ElMessageBox.confirm(tr('确定撤回该申请？', 'Withdraw this request?')); await http.post(`/student-leaves/${row.id}/withdraw`); await load() }
  catch (e) { if (e !== 'cancel' && e !== 'close') ElMessage.error(apiErrorMessage(e) || tr('撤回失败', 'Could not withdraw')) }
}
async function review(row: any, approved: boolean) {
  try {
    const result = await ElMessageBox.prompt(tr('请填写审核意见（驳回时必填）', 'Review comment (required when rejecting)'), tr('审核请假', 'Review leave'), {
      inputValidator: (value: string) => approved || !!value?.trim() || tr('请填写驳回原因', 'Enter a reason'), inputType: 'textarea',
    })
    await http.post(`/student-leaves/${row.id}/review`, { approved, comment: result.value }); await load(); emit('reviewed')
    ElMessage.success(tr('审核完成', 'Review saved'))
  } catch (e) { if (e !== 'cancel' && e !== 'close') ElMessage.error(apiErrorMessage(e) || tr('审核失败', 'Review failed')) }
}
onMounted(async () => {
  await load()
  if (props.student) {
    try { filePolicy.value = (await http.get('/student-leave-attachments/policy')).data }
    catch (e) { ElMessage.error(apiErrorMessage(e)) }
  }
})
</script>

<template>
  <section class="leave-panel">
    <div class="leave-heading"><div><h2>{{ tr('学生请假', 'Student leave') }}</h2><p>{{ tr('请假审批通过后，考勤仍由教师按实际情况登记。', 'Attendance is recorded separately by the teacher.') }}</p></div>
      <el-button v-if="student" type="primary" @click="dialog = true">{{ tr('申请请假', 'Request leave') }}</el-button>
      <el-button v-else @click="load">{{ tr('刷新', 'Refresh') }}</el-button>
    </div>
    <el-table :data="rows" :empty-text="tr('暂无请假记录', 'No leave requests')">
      <el-table-column v-if="manager && !student" prop="studentName" :label="tr('学生', 'Student')" min-width="100" />
      <el-table-column v-if="manager && !student" prop="studentNumber" :label="tr('学号', 'Student number')" min-width="120" />
      <el-table-column :label="tr('类型', 'Type')" min-width="100"><template #default="{ row }">{{ label(types, row.type) }}</template></el-table-column>
      <el-table-column :label="tr('起止时间', 'Period')" min-width="240"><template #default="{ row }">{{ formatTime(row.startAt) }} — {{ formatTime(row.endAt) }}</template></el-table-column>
      <el-table-column prop="reason" :label="tr('事由', 'Reason')" min-width="150" show-overflow-tooltip />
      <el-table-column v-if="student" :label="tr('状态', 'Status')" min-width="100"><template #default="{ row }">{{ label(statuses, row.status) }}</template></el-table-column>
      <el-table-column v-if="student" prop="reviewComment" :label="tr('审核意见', 'Review comment')" min-width="120" show-overflow-tooltip />
      <el-table-column :label="tr('操作', 'Actions')" min-width="150"><template #default="{ row }">
        <el-button link @click="showAttachments(row)">{{ tr('附件', 'Attachments') }}</el-button>
        <el-button link @click="downloadForm(row)">{{ tr('下载申请表', 'Download form') }}</el-button>
        <el-button v-if="student && row.status === 'Submitted'" link @click="withdraw(row)">{{ tr('撤回', 'Withdraw') }}</el-button>
        <template v-if="manager && !student"><el-button link type="primary" @click="review(row, true)">{{ tr('通过', 'Approve') }}</el-button><el-button link type="danger" @click="review(row, false)">{{ tr('驳回', 'Reject') }}</el-button></template>
      </template></el-table-column>
    </el-table>
    <el-dialog v-model="dialog" :title="tr('申请请假', 'Request leave')" width="min(560px, 95vw)">
      <el-form label-position="top">
        <el-form-item :label="tr('请假类型', 'Leave type')"><el-select v-model="form.type"><el-option v-for="(_, key) in types" :key="key" :value="key" :label="label(types, key)" /></el-select></el-form-item>
        <el-form-item :label="tr('开始时间', 'Start')"><el-date-picker v-model="form.startAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ss" /></el-form-item>
        <el-form-item :label="tr('结束时间', 'End')"><el-date-picker v-model="form.endAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ss" /></el-form-item>
        <el-form-item :label="tr('请假事由', 'Reason')"><el-input v-model="form.reason" type="textarea" maxlength="500" show-word-limit /></el-form-item>
        <el-form-item :label="tr('附件', 'Attachments')">
          <div class="attachment-picker">
            <input ref="fileInput" :aria-label="tr('附件', 'Attachments')" :aria-describedby="policyHintId" type="file" multiple :accept="filePolicy.allowedExtensions" @change="selectFiles" />
            <p :id="policyHintId" class="attachment-hint">{{ tr('允许格式', 'Allowed') }}: {{ filePolicy.allowedExtensions }}；{{ tr('单文件最大', 'Maximum per file') }}: {{ (filePolicy.maxFileBytes / 1048576).toFixed(1) }} MiB；{{ tr('最多', 'Maximum') }} {{ filePolicy.maxFileCount }}；{{ tr('单次请求总大小不超过约 100 MiB', 'Total request size is limited to about 100 MiB') }}</p>
          </div>
        </el-form-item>
      </el-form>
      <template #footer><el-button @click="dialog = false">{{ tr('取消', 'Cancel') }}</el-button><el-button type="primary" :loading="busy" @click="submit">{{ tr('提交', 'Submit') }}</el-button></template>
    </el-dialog>
    <el-dialog v-model="attachmentDialog" :title="tr('附件', 'Attachments')" width="min(560px, 95vw)">
      <el-empty v-if="!attachments.length" :description="tr('暂无附件', 'No attachments')" />
      <AttachmentFileList v-else :files="attachments" @download="downloadAttachment" />
    </el-dialog>
  </section>
</template>

<style scoped>
.leave-panel { padding: 20px; margin: 20px 0; background: var(--el-bg-color); border: 1px solid var(--el-border-color-light); border-radius: var(--radius-card); }
.leave-heading { display: flex; justify-content: space-between; align-items: center; gap: 16px; }
.leave-heading h2 { margin: 0; font-size: 18px; }.leave-heading p { color: var(--el-text-color-secondary); font-size: 13px; }
</style>
