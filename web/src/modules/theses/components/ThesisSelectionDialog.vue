<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'
import ThesisTeacherPicker from './ThesisTeacherPicker.vue'

interface Topic { id: string; title: string; requirements: string; capacity: number; occupied: number; status: string; reviewNote: string | null; revision: string; isMine: boolean; advisorName: string }
interface Application { id: string; title: string; statement: string; status: string; revision: string; studentName: string; studentNumber: string; advisorName: string; advisorNote: string | null; collegeNote: string | null; isMine: boolean; isAdvisor: boolean }
interface Detail { selectionDeadline: string; isClosed: boolean; canManage: boolean; canPropose: boolean; project: { id: string; revision: string; title: string | null } | null; topics: Topic[]; applications: Application[] }
const props = defineProps<{ preferredBatch?: string }>()
const emit = defineEmits<{ close: []; changed: [] }>()
const { t } = useI18n()
const batches = ref<{ id: string; name: string }[]>([])
const batchId = ref('')
const detail = ref<Detail>()
const loading = ref(false)
const saving = ref(false)
const error = ref('')
const topicForm = reactive({ id: '', revision: '', title: '', requirements: '', capacity: 1 })
const showTopicForm = ref(false)
const applyForm = reactive({ topicId: '', advisorId: '', title: '', statement: '' })
const showApplyForm = ref(false)
let requestId = 0
const canApply = computed(() => detail.value?.project && !detail.value.project.title && !detail.value.isClosed &&
  !detail.value.applications.some(a => a.isMine && ['Pending', 'Accepted', 'Confirmed'].includes(a.status)))

async function initialize() {
  loading.value = true
  error.value = ''
  try {
    batches.value = (await http.get('/graduation-theses/selection-batches')).data
    batchId.value = batches.value.find(b => b.id === props.preferredBatch)?.id ?? batches.value[0]?.id ?? ''
    if (batchId.value) await load()
  } catch (cause) { error.value = apiErrorMessage(cause) }
  finally { loading.value = false }
}
onMounted(initialize)
async function load() {
  const request = ++requestId
  detail.value = undefined
  showTopicForm.value = false
  showApplyForm.value = false
  error.value = ''
  loading.value = true
  try {
    const { data } = await http.get<Detail>(`/graduation-theses/batches/${batchId.value}/selection`)
    if (request === requestId) detail.value = data
  } catch (cause) { if (request === requestId) error.value = apiErrorMessage(cause) }
  finally { if (request === requestId) loading.value = false }
}
async function run(action: () => Promise<unknown>) {
  if (saving.value) return
  saving.value = true
  try { await action(); ElMessage.success(t('thesis.saved')); await load(); emit('changed') }
  catch (cause) { if (cause !== 'cancel' && cause !== 'close') ElMessage.error(apiErrorMessage(cause)) }
  finally { saving.value = false }
}
function editTopic(topic?: Topic) {
  Object.assign(topicForm, { id: topic?.id ?? '', revision: topic?.revision ?? '', title: topic?.title ?? '', requirements: topic?.requirements ?? '', capacity: topic?.capacity ?? 1 })
  showTopicForm.value = true
}
async function saveTopic() {
  if (!topicForm.title.trim() || !topicForm.requirements.trim()) return ElMessage.warning(t('thesis.required'))
  await run(() => topicForm.id ? http.put(`/graduation-theses/topics/${topicForm.id}`, topicForm)
    : http.post(`/graduation-theses/batches/${batchId.value}/topics`, { ...topicForm, revision: null }))
}
function apply(topic?: Topic) {
  Object.assign(applyForm, { topicId: topic?.id ?? '', advisorId: '', title: topic?.title ?? '', statement: '' })
  showApplyForm.value = true
}
async function submitApplication() {
  const project = detail.value?.project
  if (!project || !applyForm.statement.trim() || !applyForm.topicId && (!applyForm.title.trim() || !applyForm.advisorId)) return ElMessage.warning(t('thesis.required'))
  await run(() => http.post(`/graduation-theses/projects/${project.id}/selection-applications`, {
    ...applyForm, topicId: applyForm.topicId || null, advisorId: applyForm.advisorId || '00000000-0000-0000-0000-000000000000', revision: project.revision,
  }))
}
async function decide(kind: 'topics' | 'selection-applications', item: Topic | Application, action: string, approved?: boolean) {
  await run(async () => {
    let note = ''
    if (approved === false) {
      const response = await ElMessageBox.prompt(t('thesisSelection.reason'), t('thesisSelection.review'), { inputType: 'textarea', inputValidator: value => Boolean(value?.trim()) && value.trim().length <= 1000 })
      note = response.value.trim()
    } else {
      await ElMessageBox.confirm(t('thesisSelection.confirmAction'), t('thesisSelection.review'), { type: 'warning' })
    }
    return http.post(`/graduation-theses/${kind}/${item.id}/${action}`, { revision: item.revision, approved, note })
  })
}
</script>

<template>
  <el-dialog :model-value="true" :title="t('thesisSelection.title')" width="min(1000px, 96vw)" :close-on-click-modal="false"
    :show-close="!saving" :close-on-press-escape="!saving" @close="emit('close')">
    <div v-loading="loading" class="selection-content">
      <el-select v-if="batches.length" v-model="batchId" :disabled="saving || loading" :aria-label="t('thesis.batch')" @change="load">
        <el-option v-for="b in batches" :key="b.id" :value="b.id" :label="b.name" />
      </el-select>
      <el-button v-if="batchId" :disabled="saving || loading" @click="load">{{ t('common.reload') }}</el-button>
      <el-alert v-if="error" type="error" :title="error" :closable="false">
        <el-button link @click="initialize">{{ t('common.reload') }}</el-button>
      </el-alert>
      <el-empty v-if="!loading && !error && !batches.length" :description="t('thesisSelection.noBatch')" />
      <template v-if="detail">
        <el-alert :closable="false" :type="detail.isClosed ? 'warning' : 'info'"
          :title="t('thesisSelection.deadlineText', { date: detail.selectionDeadline })" />
        <p>{{ t('thesisSelection.hint') }}</p>
        <p v-if="detail.project?.title">{{ t('thesisSelection.assigned') }}：{{ detail.project.title }}</p>
        <div class="selection-actions">
          <el-button v-if="detail.canPropose && !detail.isClosed" :disabled="saving" @click="editTopic()">{{ t('thesisSelection.propose') }}</el-button>
          <el-button v-if="canApply" :disabled="saving" @click="apply()">{{ t('thesisSelection.custom') }}</el-button>
        </div>
        <el-form v-if="showTopicForm" :disabled="saving" label-position="top" @submit.prevent="saveTopic">
          <el-form-item :label="t('thesis.thesisTitle')" required><el-input v-model="topicForm.title" maxlength="200" /></el-form-item>
          <el-form-item :label="t('thesisSelection.requirements')" required><el-input v-model="topicForm.requirements" type="textarea" :rows="4" maxlength="4000" /></el-form-item>
          <el-form-item :label="t('thesisSelection.capacity')" required><el-input-number v-model="topicForm.capacity" :min="1" :max="100" :precision="0" /></el-form-item>
          <el-button native-type="submit" type="primary">{{ t('thesis.save') }}</el-button>
          <el-button @click="showTopicForm = false">{{ t('thesis.cancel') }}</el-button>
        </el-form>
        <el-form v-if="showApplyForm" :disabled="saving" label-position="top" @submit.prevent="submitApplication">
          <el-form-item :label="t('thesis.thesisTitle')" required><el-input v-model="applyForm.title" :disabled="Boolean(applyForm.topicId)" maxlength="200" /></el-form-item>
          <el-form-item v-if="!applyForm.topicId" :label="t('thesis.supervisor')" required>
            <ThesisTeacherPicker :batch-id="batchId" v-model="applyForm.advisorId" />
          </el-form-item>
          <el-form-item :label="t('thesisSelection.statement')" required><el-input v-model="applyForm.statement" type="textarea" :rows="4" maxlength="4000" /></el-form-item>
          <el-button native-type="submit" type="primary">{{ t('thesisSelection.apply') }}</el-button>
          <el-button @click="showApplyForm = false">{{ t('thesis.cancel') }}</el-button>
        </el-form>
        <h3>{{ t('thesisSelection.topics') }}</h3>
        <el-table :data="detail.topics" row-key="id" :empty-text="t('thesisSelection.empty')">
          <el-table-column type="expand"><template #default="{ row }"><p class="selection-note">{{ row.requirements }}</p><p v-if="row.reviewNote" class="selection-note">{{ row.reviewNote }}</p></template></el-table-column>
          <el-table-column prop="title" :label="t('thesis.thesisTitle')" min-width="180" />
          <el-table-column prop="advisorName" :label="t('thesis.supervisor')" min-width="100" />
          <el-table-column :label="t('thesisSelection.capacity')" width="110"><template #default="{ row }">{{ row.occupied }} / {{ row.capacity }}</template></el-table-column>
          <el-table-column :label="t('thesisSelection.status')" min-width="100"><template #default="{ row }">{{ t(`thesisSelection.topicStatus.${row.status}`) }}</template></el-table-column>
          <el-table-column :label="t('thesis.rowActions')" min-width="180"><template #default="{ row }">
            <el-button v-if="canApply && row.status === 'Approved'" link type="primary" :disabled="saving || row.occupied >= row.capacity" @click="apply(row as Topic)">{{ t('thesisSelection.apply') }}</el-button>
            <el-button v-if="row.isMine && row.status === 'Returned' && !detail.isClosed" link :disabled="saving" @click="editTopic(row as Topic)">{{ t('thesis.edit') }}</el-button>
            <template v-if="detail.canManage && row.status === 'Pending'">
              <el-button link type="primary" :disabled="saving" @click="decide('topics', row as Topic, 'review', true)">{{ t('thesisSelection.approve') }}</el-button>
              <el-button link :disabled="saving" @click="decide('topics', row as Topic, 'review', false)">{{ t('thesis.return') }}</el-button>
            </template>
          </template></el-table-column>
        </el-table>
        <h3>{{ t('thesisSelection.applications') }}</h3>
        <el-table :data="detail.applications" row-key="id" :empty-text="t('thesisSelection.empty')">
          <el-table-column type="expand"><template #default="{ row }"><p class="selection-note">{{ row.statement }}</p><p class="selection-note">{{ row.advisorNote }}</p><p class="selection-note">{{ row.collegeNote }}</p></template></el-table-column>
          <el-table-column prop="studentNumber" :label="t('thesis.studentNumber')" min-width="110" />
          <el-table-column prop="studentName" :label="t('thesis.studentName')" min-width="100" />
          <el-table-column prop="title" :label="t('thesis.thesisTitle')" min-width="180" />
          <el-table-column prop="advisorName" :label="t('thesis.supervisor')" min-width="100" />
          <el-table-column :label="t('thesisSelection.status')" min-width="140"><template #default="{ row }">{{ t(`thesisSelection.applicationStatus.${row.status}`) }}</template></el-table-column>
          <el-table-column :label="t('thesis.rowActions')" min-width="180"><template #default="{ row }">
            <el-button v-if="row.isMine && !detail.isClosed && ['Pending', 'Accepted'].includes(row.status)" link :disabled="saving" @click="decide('selection-applications', row as Application, 'withdraw')">{{ t('thesisSelection.withdraw') }}</el-button>
            <template v-if="row.isAdvisor && row.status === 'Pending'">
              <el-button link type="primary" :disabled="saving" @click="decide('selection-applications', row as Application, 'advisor-review', true)">{{ t('thesisSelection.accept') }}</el-button>
              <el-button link :disabled="saving" @click="decide('selection-applications', row as Application, 'advisor-review', false)">{{ t('thesisSelection.reject') }}</el-button>
            </template>
            <template v-if="detail.canManage && row.status === 'Accepted'">
              <el-button link type="primary" :disabled="saving" @click="decide('selection-applications', row as Application, 'confirm', true)">{{ t('thesisSelection.confirm') }}</el-button>
              <el-button link :disabled="saving" @click="decide('selection-applications', row as Application, 'confirm', false)">{{ t('thesis.return') }}</el-button>
            </template>
          </template></el-table-column>
        </el-table>
      </template>
    </div>
  </el-dialog>
</template>

<style scoped>
.selection-content { display: grid; gap: 12px; min-height: 100px; }
.selection-actions { display: flex; flex-wrap: wrap; gap: 8px; }
.selection-note { white-space: pre-wrap; overflow-wrap: anywhere; padding: 0 16px; }
</style>
