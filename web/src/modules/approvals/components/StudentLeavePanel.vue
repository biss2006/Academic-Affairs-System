<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../../../api/http'
import AttachmentPicker from '../../../components/AttachmentPicker.vue'
import RecordAttachmentList from '../../../components/RecordAttachmentList.vue'
import { downloadApiFile } from '../../../api/excel'

const props = defineProps<{ student: boolean; manager: boolean }>()
const emit = defineEmits<{ reviewed: [] }>()
const { t, te, locale } = useI18n()
const types = ["Sick", "Personal", "Official", "Bereavement", "Other"] as const
function label(section: string, value: string) {
  const key = `studentLeave.${section}.${value}`
  return te(key) ? t(key) : value
}
const form = reactive({ type: 'Sick', startAt: '', endAt: '', reason: '' })
const rows = ref<any[]>([])
const dialog = ref(false)
const busy = ref(false)
const files = ref<File[]>([])
const attachmentPicker = ref<InstanceType<typeof AttachmentPicker> | null>(null)
const attachmentDialog = ref(false)
const attachmentLeaveId = ref('')
function showAttachments(id: string) {
  attachmentLeaveId.value = id
  attachmentDialog.value = true
}
async function downloadForm(row: any) {
  try { await downloadApiFile(`/student-leaves/${row.id}/form.docx`, 'student-leave.docx') }
  catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
const formatTime = (value: string) => new Date(value.endsWith('Z') ? value : value + 'Z').toLocaleString(locale.value)
async function load() {
  try { rows.value = (await http.get(props.student ? '/student-leaves/mine' : '/student-leaves/pending')).data }
  catch (e) { ElMessage.error(apiErrorMessage(e) || t('studentLeave.couldNotLoadLeaveRequests')) }
}
async function focusLeave(id: string) {
  try { rows.value = (await http.get('/student-leaves/pending', { params: { id } })).data }
  catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
defineExpose({ focusLeave })
async function submit() {
  if (!form.startAt || !form.endAt || !form.reason.trim() || new Date(form.endAt) <= new Date(form.startAt)) {
    ElMessage.warning(t('studentLeave.enterAValidTimeRangeAndReason')); return
  }
  busy.value = true
  try {
    const data = new FormData()
    data.append('type', form.type); data.append('startAt', new Date(form.startAt).toISOString()); data.append('endAt', new Date(form.endAt).toISOString()); data.append('reason', form.reason)
    files.value.forEach(file => data.append('files', file))
    await http.post('/student-leave-attachments', data, { timeout: 120000 })
    files.value = []
    attachmentPicker.value?.reset()
    dialog.value = false; form.reason = ''; form.startAt = ''; form.endAt = ''; await load()
    ElMessage.success(t('studentLeave.requestSubmitted'))
  } catch (e) { ElMessage.error(apiErrorMessage(e) || t('studentLeave.submissionFailed')) } finally { busy.value = false }
}
async function withdraw(row: any) {
  try { await ElMessageBox.confirm(t('studentLeave.withdrawThisRequest')); await http.post(`/student-leaves/${row.id}/withdraw`); await load() }
  catch (e) { if (e !== 'cancel' && e !== 'close') ElMessage.error(apiErrorMessage(e) || t('studentLeave.couldNotWithdraw')) }
}
async function review(row: any, approved: boolean) {
  try {
    const result = await ElMessageBox.prompt(t('studentLeave.reviewCommentRequiredWhenRejecting'), t('studentLeave.reviewLeave'), {
      inputValidator: (value: string) => approved || !!value?.trim() || t('studentLeave.enterAReason'), inputType: 'textarea',
    })
    await http.post(`/student-leaves/${row.id}/review`, { approved, comment: result.value }); await load(); emit('reviewed')
    ElMessage.success(t('studentLeave.reviewSaved'))
  } catch (e) { if (e !== 'cancel' && e !== 'close') ElMessage.error(apiErrorMessage(e) || t('studentLeave.reviewFailed')) }
}
onMounted(load)
</script>

<template>
  <section class="leave-panel">
    <div class="leave-heading"><div><h2>{{ t('studentLeave.studentLeave') }}</h2><p>{{ t('studentLeave.attendanceIsRecordedSeparatelyByTheTeacher') }}</p></div>
      <el-button v-if="student" type="primary" @click="dialog = true">{{ t('studentLeave.requestLeave') }}</el-button>
      <el-button v-else @click="load">{{ t('studentLeave.refresh') }}</el-button>
    </div>
    <el-table :data="rows" :empty-text="t('studentLeave.noLeaveRequests')">
      <el-table-column v-if="manager && !student" prop="studentName" :label="t('studentLeave.student')" min-width="100" />
      <el-table-column v-if="manager && !student" prop="studentNumber" :label="t('studentLeave.studentNumber')" min-width="120" />
      <el-table-column :label="t('studentLeave.type')" min-width="100"><template #default="{ row }">{{ label('types', row.type) }}</template></el-table-column>
      <el-table-column :label="t('studentLeave.period')" min-width="240"><template #default="{ row }">{{ formatTime(row.startAt) }} — {{ formatTime(row.endAt) }}</template></el-table-column>
      <el-table-column prop="reason" :label="t('studentLeave.reason')" min-width="150" show-overflow-tooltip />
      <el-table-column v-if="student" :label="t('studentLeave.status')" min-width="100"><template #default="{ row }">{{ label('statuses', row.status) }}</template></el-table-column>
      <el-table-column v-if="student" prop="reviewComment" :label="t('studentLeave.reviewComment')" min-width="120" show-overflow-tooltip />
      <el-table-column :label="t('studentLeave.actions')" min-width="150"><template #default="{ row }">
        <el-button link @click="showAttachments(row.id)">{{ t('studentLeave.attachments') }}</el-button>
        <el-button link @click="downloadForm(row)">{{ t('studentLeave.downloadForm') }}</el-button>
        <el-button v-if="student && row.status === 'Submitted'" link @click="withdraw(row)">{{ t('studentLeave.withdraw') }}</el-button>
        <template v-if="manager && !student"><el-button link type="primary" @click="review(row, true)">{{ t('studentLeave.approve') }}</el-button><el-button link type="danger" @click="review(row, false)">{{ t('studentLeave.reject') }}</el-button></template>
      </template></el-table-column>
    </el-table>
    <el-dialog v-model="dialog" :title="t('studentLeave.requestLeave')" width="min(560px, 95vw)">
      <el-form label-position="top">
        <el-form-item :label="t('studentLeave.leaveType')"><el-select v-model="form.type"><el-option v-for="key in types" :key="key" :value="key" :label="label('types', key)" /></el-select></el-form-item>
        <el-form-item :label="t('studentLeave.start')"><el-date-picker v-model="form.startAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ss" /></el-form-item>
        <el-form-item :label="t('studentLeave.end')"><el-date-picker v-model="form.endAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ss" /></el-form-item>
        <el-form-item :label="t('studentLeave.leaveReason')"><el-input v-model="form.reason" type="textarea" maxlength="500" show-word-limit /></el-form-item>
        <el-form-item :label="t('studentLeave.attachments')">
          <AttachmentPicker
            ref="attachmentPicker"
            policy-endpoint="/student-leave-attachments/policy"
            @change="files = $event"
          />
        </el-form-item>
      </el-form>
      <template #footer><el-button @click="dialog = false">{{ t('studentLeave.cancel') }}</el-button><el-button type="primary" :loading="busy" @click="submit">{{ t('studentLeave.submit') }}</el-button></template>
    </el-dialog>
    <el-dialog v-model="attachmentDialog" :title="t('studentLeave.attachments')" width="min(560px, 95vw)">
      <RecordAttachmentList
        v-if="attachmentDialog"
        :key="attachmentLeaveId"
        :endpoint="`/student-leave-attachments/${attachmentLeaveId}`"
      />
    </el-dialog>
  </section>
</template>

<style scoped>
.leave-panel { padding: 20px; margin: 20px 0; background: var(--el-bg-color); border: 1px solid var(--el-border-color-light); border-radius: var(--radius-card); }
.leave-heading { display: flex; justify-content: space-between; align-items: center; gap: 16px; }
@media (max-width: 600px) {
  .leave-heading { flex-direction: column; align-items: flex-start; gap: 8px; margin-bottom: 12px; }
}
.leave-heading h2 { margin: 0; font-size: 18px; }.leave-heading p { color: var(--el-text-color-secondary); font-size: 13px; }
</style>
