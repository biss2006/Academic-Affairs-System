<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'
import ThesisTeacherPicker from './ThesisTeacherPicker.vue'

type Kind = 'TaskBook' | 'Guidance' | 'Midterm' | 'Extension' | 'AssignmentChange'
interface ProcessRecord { id: string; kind: Kind; status: string; content: string; createdAt: string; createdByName: string | null; revision: string; canWithdraw: boolean; isCurrentAssignment: boolean; assignmentTitle: string; proposedTitle: string | null; proposedAdvisorId: string | null; extendProposal: boolean; requestedDeadline: string | null; advisorNote: string | null; collegeNote: string | null }
interface Detail { id: string; batchId: string; title: string; revision: string; processManagementEnabled: boolean; isStudent: boolean; isAdvisor: boolean; canManage: boolean; canEdit: boolean; canChange: boolean; canSubmitMidterm: boolean; taskReady: boolean; midtermReady: boolean; proposalDeadline: string; manuscriptDeadline: string | null; records: ProcessRecord[] }
const props = defineProps<{ projectId: string | null }>()
const emit = defineEmits<{ close: []; changed: [] }>()
const { t, locale } = useI18n()
const detail = ref<Detail>()
const loading = ref(false)
const saving = ref(false)
const error = ref('')
const showForm = ref(false)
const form = reactive({ kind: 'Guidance' as Kind, content: '', proposedTitle: '', proposedAdvisorId: '', extendProposal: true, requestedDeadline: '' })
let requestId = 0
const kinds = computed<Kind[]>(() => {
  const d = detail.value
  if (!d?.canEdit) return []
  const result: Kind[] = []
  if (d.isAdvisor) {
    if (!d.processManagementEnabled || !d.taskReady) result.push('TaskBook')
    result.push('Guidance')
  }
  if (d.isStudent) {
    if (!result.includes('Guidance')) result.push('Guidance')
    if (d.canSubmitMidterm) result.push('Midterm')
    result.push('Extension')
    if (d.canChange) result.push('AssignmentChange')
  }
  return result.filter(kind => kind === 'Guidance' || !d.records.some(record => record.kind === kind && record.isCurrentAssignment && ['Pending', 'AwaitingCollege'].includes(record.status)))
})
watch(() => props.projectId, id => { requestId++; detail.value = undefined; error.value = ''; showForm.value = false; if (id) void load(id) }, { immediate: true })
async function load(id: string) {
  const request = ++requestId
  loading.value = true; error.value = ''
  try { const { data } = await http.get<Detail>(`/graduation-theses/projects/${id}/process`); if (request === requestId) detail.value = data }
  catch (cause) { if (request === requestId) error.value = apiErrorMessage(cause) }
  finally { if (request === requestId) loading.value = false }
}
async function run(action: () => Promise<unknown>) {
  const id = props.projectId
  if (!id || saving.value) return
  saving.value = true
  try { await action(); ElMessage.success(t('thesis.saved')); if (id === props.projectId) { showForm.value = false; await load(id) } emit('changed') }
  catch (cause) { if (cause !== 'cancel' && cause !== 'close') ElMessage.error(apiErrorMessage(cause)) }
  finally { saving.value = false }
}
function openForm() {
  Object.assign(form, { kind: kinds.value[0] ?? 'Guidance', content: '', proposedTitle: detail.value?.title ?? '', proposedAdvisorId: '', extendProposal: true, requestedDeadline: '' })
  showForm.value = true
}
async function submit() {
  const d = detail.value
  if (!d || !form.content.trim() || form.kind === 'Extension' && !form.requestedDeadline || form.kind === 'AssignmentChange' && (!form.proposedTitle.trim() || !form.proposedAdvisorId)) return ElMessage.warning(t('thesis.required'))
  await run(() => http.post(`/graduation-theses/projects/${d.id}/process`, { ...form, revision: d.revision,
    proposedAdvisorId: form.kind === 'AssignmentChange' ? form.proposedAdvisorId : null, requestedDeadline: form.kind === 'Extension' ? form.requestedDeadline : null }))
}
async function review(record: ProcessRecord, action: string, approved: boolean) {
  const id = props.projectId
  await run(async () => {
    let note = ''
    if (!approved) { const response = await ElMessageBox.prompt(t('thesisSelection.reason'), t('thesisProcess.review'), { inputType: 'textarea', inputValidator: value => Boolean(value?.trim()) && value.trim().length <= 1000 }); note = response.value.trim() }
    else await ElMessageBox.confirm(t('thesisSelection.confirmAction'), t('thesisProcess.review'), { type: 'warning' })
    return http.post(`/graduation-theses/projects/${id}/process/${record.id}/${action}`, { approved, note, revision: record.revision })
  })
}
async function withdraw(record: ProcessRecord) {
  const id = props.projectId
  if (!id || !record.canWithdraw) return
  await run(async () => {
    await ElMessageBox.confirm(t('thesisProcess.withdrawConfirm'), t('thesisProcess.withdraw'), { type: 'warning' })
    return http.post(`/graduation-theses/projects/${id}/process/${record.id}/withdraw`, { revision: record.revision })
  })
}
function actions(record: ProcessRecord) {
  const d = detail.value
  if (!d?.canEdit || !record.isCurrentAssignment) return ''
  if (record.kind === 'TaskBook' && record.status === 'Pending' && d.isStudent) return 'acknowledge'
  if (['Midterm', 'Extension', 'AssignmentChange'].includes(record.kind) && record.status === 'Pending' && d.isAdvisor) return 'advisor-review'
  if (['Extension', 'AssignmentChange'].includes(record.kind) && record.status === 'AwaitingCollege' && d.canManage) return 'college-review'
  return ''
}
function dateText(date: string) { return new Intl.DateTimeFormat(locale.value, { dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Shanghai' }).format(new Date(date)) }
</script>

<template>
  <el-dialog :model-value="Boolean(projectId)" :title="t('thesisProcess.title')" width="min(800px, 96vw)" :close-on-click-modal="false" :show-close="!saving" :close-on-press-escape="!saving" @close="emit('close')">
    <div v-loading="loading" class="process-content">
      <el-alert v-if="error" type="error" :title="error" :closable="false"><el-button v-if="projectId" link @click="load(projectId)">{{ t('common.reload') }}</el-button></el-alert>
      <template v-if="detail">
        <h3>{{ detail.title }}</h3>
        <p>{{ t('thesis.viewDeadline', { date: detail.proposalDeadline }) }}<template v-if="detail.manuscriptDeadline"> · {{ t('thesisDefense.manuscriptDeadline') }} {{ detail.manuscriptDeadline }}</template></p>
        <el-alert v-if="detail.processManagementEnabled" :title="t('thesisProcess.gateHint')" type="info" :closable="false" />
        <div v-if="detail.processManagementEnabled" class="process-actions">
          <el-tag :type="detail.taskReady ? 'success' : 'warning'">{{ t(detail.taskReady ? 'thesisProcess.taskReady' : 'thesisProcess.taskPending') }}</el-tag>
          <el-tag :type="detail.midtermReady ? 'success' : 'warning'">{{ t(detail.midtermReady ? 'thesisProcess.midtermReady' : 'thesisProcess.midtermPending') }}</el-tag>
        </div>
        <el-button v-if="kinds.length && !showForm" :disabled="saving" @click="openForm">{{ t('thesisProcess.create') }}</el-button>
        <el-form v-if="showForm" :disabled="saving" label-position="top" @submit.prevent="submit">
          <el-form-item :label="t('thesisProcess.kind')"><el-select v-model="form.kind"><el-option v-for="kind in kinds" :key="kind" :value="kind" :label="t(`thesisProcess.kinds.${kind}`)" /></el-select></el-form-item>
          <template v-if="form.kind === 'Extension'">
            <el-form-item :label="t('thesisProcess.stage')"><el-select v-model="form.extendProposal"><el-option :value="true" :label="t('thesis.deadline')" /><el-option :value="false" :label="t('thesisDefense.manuscriptDeadline')" /></el-select></el-form-item>
            <el-form-item :label="t('thesisProcess.requestedDeadline')" required><el-input v-model="form.requestedDeadline" type="date" /></el-form-item>
          </template>
          <template v-if="form.kind === 'AssignmentChange'">
            <el-alert :title="t('thesisProcess.changeHint')" type="warning" :closable="false" />
            <el-form-item :label="t('thesis.thesisTitle')" required><el-input v-model="form.proposedTitle" maxlength="200" /></el-form-item>
            <el-form-item :label="t('thesis.supervisor')" required><ThesisTeacherPicker :batch-id="detail.batchId" v-model="form.proposedAdvisorId" /></el-form-item>
          </template>
          <el-form-item :label="t('thesisProcess.content')" required><el-input v-model="form.content" type="textarea" :rows="6" maxlength="4000" show-word-limit :placeholder="t(`thesisProcess.hints.${form.kind}`)" /></el-form-item>
          <el-button native-type="submit" type="primary" :loading="saving">{{ t('thesis.save') }}</el-button><el-button @click="showForm = false">{{ t('thesis.cancel') }}</el-button>
        </el-form>
        <el-empty v-if="!detail.records.length" :description="t('thesisSelection.empty')" />
        <article v-for="record in detail.records" :key="record.id" class="process-record">
          <div class="process-actions"><strong>{{ t(`thesisProcess.kinds.${record.kind}`) }}</strong><el-tag>{{ t(`thesisProcess.statuses.${record.status}`) }}</el-tag><span>{{ record.createdByName }} · {{ dateText(record.createdAt) }}</span></div>
          <small v-if="!record.isCurrentAssignment">{{ t('thesisProcess.previousAssignment') }}：{{ record.assignmentTitle }}</small>
          <p>{{ record.content }}</p>
          <p v-if="record.proposedTitle">{{ t('thesis.thesisTitle') }}：{{ record.proposedTitle }}</p>
          <p v-if="record.requestedDeadline">{{ t(record.extendProposal ? 'thesis.deadline' : 'thesisDefense.manuscriptDeadline') }} → {{ record.requestedDeadline }}</p>
          <p v-if="record.advisorNote">{{ t('thesis.reviewNote') }}：{{ record.advisorNote }}</p><p v-if="record.collegeNote">{{ t('thesisProcess.collegeNote') }}：{{ record.collegeNote }}</p>
          <div v-if="actions(record)" class="process-actions">
            <el-button type="primary" :disabled="saving" @click="review(record, actions(record), true)">{{ t(record.kind === 'TaskBook' ? 'thesisProcess.acknowledge' : 'thesisProcess.approve') }}</el-button>
            <el-button :disabled="saving" @click="review(record, actions(record), false)">{{ t('thesis.return') }}</el-button>
          </div>
          <el-button v-if="record.canWithdraw" :disabled="saving" @click="withdraw(record)">{{ t('thesisProcess.withdraw') }}</el-button>
        </article>
      </template>
    </div>
  </el-dialog>
</template>

<style scoped>
.process-content { display: grid; gap: 12px; min-height: 80px; }
.process-actions { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
.process-record { border-top: 1px solid var(--line); padding-top: 12px; }
.process-record p { white-space: pre-wrap; overflow-wrap: anywhere; }
.process-record small { color: var(--muted); }
</style>
