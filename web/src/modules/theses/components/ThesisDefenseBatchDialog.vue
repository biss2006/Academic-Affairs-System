<script setup lang="ts">
import { reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import ThesisTeacherPicker from './ThesisTeacherPicker.vue'
import http, { apiErrorMessage } from '../../../api/http'
import type { DefensePanel, DefenseResult, ThesisProgress } from '../types/graduationTheses'

interface BatchResult {
  id: string
  revision: string
  title: string | null
  studentName: string
  studentNumber: string
  progress: ThesisProgress
  resultPublishedAt: string | null
  result: DefenseResult | null
}
type BatchTab = 'panels' | 'results'
const props = defineProps<{ batchId: string | null; tab: BatchTab }>()
const emit = defineEmits<{ close: []; changed: [] }>()
const { t, locale } = useI18n()
const panels = ref<DefensePanel[]>([])
const results = ref<BatchResult[]>([])
const loading = ref(false)
const saving = ref(false)
const formVisible = ref(false)
const editing = ref<DefensePanel>()
const form = reactive({ name: '', location: '', startsAt: '', chairId: '', memberIds: [] as string[] })
const selected = ref<BatchResult[]>([])
const page = ref(1)
const total = ref(0)
const pageSize = ref(50)
const errorText = ref('')
let requestId = 0

watch(() => [props.batchId, props.tab] as const, ([id]) => {
  requestId++
  loading.value = false
  selectionReset()
  formVisible.value = false
  panels.value = []
  results.value = []
  page.value = 1
  total.value = 0
  errorText.value = ''
  if (id) void load()
}, { immediate: true })

function selectionReset() {
  selected.value = []
}

function endpoint(id: string) {
  return `/graduation-theses/batches/${id}`
}

function displayTime(value: string) {
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Shanghai',
  }).format(new Date(value))
}

function beijingInput(value: string) {
  const date = new Intl.DateTimeFormat('en-CA', {
    year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit',
    hourCycle: 'h23', timeZone: 'Asia/Shanghai',
  }).formatToParts(new Date(value))
  const read = (type: Intl.DateTimeFormatPartTypes) => date.find(part => part.type === type)?.value
  return `${read('year')}-${read('month')}-${read('day')}T${read('hour')}:${read('minute')}`
}

function edit(panel?: DefensePanel) {
  editing.value = panel
  Object.assign(form, {
    name: panel?.name ?? '',
    startsAt: panel ? beijingInput(panel.startsAt) : '',
    location: panel?.location ?? '',
    chairId: panel?.chairId ?? '',
    memberIds: panel?.members.map(member => member.id).filter(id => id !== panel.chairId) ?? [],
  })
  formVisible.value = true
}

async function load() {
  const id = props.batchId
  if (!id) return
  const request = ++requestId
  loading.value = true
  errorText.value = ''
  try {
    if (props.tab === 'panels') {
      const { data } = await http.get<DefensePanel[]>(`${endpoint(id)}/defense-panels`)
      if (request === requestId) panels.value = data
    } else {
      const { data } = await http.get<{ items: BatchResult[]; page: number; total: number; pageSize: number }>(
        `${endpoint(id)}/results`, { params: { page: page.value } })
      if (request === requestId) {
        results.value = data.items
        page.value = data.page
        total.value = data.total
        pageSize.value = data.pageSize
        selectionReset()
      }
    }
  } catch (error) {
    if (request === requestId) errorText.value = apiErrorMessage(error)
  } finally {
    if (request === requestId) loading.value = false
  }
}

async function run(action: (id: string) => Promise<void>, message: string) {
  if (!props.batchId || saving.value) return
  saving.value = true
  try {
    await action(props.batchId)
    ElMessage.success(t(message))
    await load()
    emit('changed')
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}

async function savePanel() {
  const members = form.memberIds.filter(id => id !== form.chairId)
  if (!form.name.trim() || !form.location.trim() || !form.startsAt || !form.chairId || !members.length) {
    ElMessage.warning(t('thesis.required'))
    return
  }
  await run(async id => {
    const payload = {
      ...form, memberIds: members, startsAt: new Date(`${form.startsAt}+08:00`).toISOString(), revision: editing.value?.revision,
    }
    if (editing.value) await http.put(`${endpoint(id)}/defense-panels/${editing.value.id}`, payload)
    else await http.post(`${endpoint(id)}/defense-panels`, payload)
    formVisible.value = false
  }, 'thesis.saved')
}

async function publish() {
  const items = selected.value.map(({ id, revision }) => ({ id, revision }))
  if (!items.length) return
  await run(async id => {
    await ElMessageBox.confirm(t('thesisDefense.publishConfirm', { count: items.length }), t('thesisDefense.publish'), { type: 'warning' })
    await http.post(`${endpoint(id)}/publish-results`, { results: items })
  }, 'thesisDefense.publishSuccess')
}
</script>

<template>
  <el-dialog :model-value="Boolean(batchId)" :title="t(tab === 'panels' ? 'thesisDefense.panels' : 'thesisDefense.results')"
    width="min(940px, 95vw)" :close-on-click-modal="false" :show-close="!saving" :close-on-press-escape="!saving"
    @close="emit('close')">
    <div v-loading="loading" class="defense-batch-content">
      <el-alert v-if="errorText" :title="errorText" type="error" :closable="false" show-icon />
      <template v-if="tab === 'panels'">
        <div v-if="!formVisible" class="defense-batch-toolbar">
          <el-button type="primary" @click="edit()">{{ t('thesisDefense.createPanel') }}</el-button>
        </div>
        <el-form v-if="formVisible && batchId" class="defense-panel-form" label-position="top" @submit.prevent="savePanel">
          <el-form-item :label="t('thesisDefense.panelName')" required>
            <el-input v-model="form.name" maxlength="120" />
          </el-form-item>
          <el-form-item :label="t('thesisDefense.startsAt')" required>
            <el-input v-model="form.startsAt" type="datetime-local" />
          </el-form-item>
          <el-form-item :label="t('thesisDefense.location')" required>
            <el-input v-model="form.location" maxlength="200" />
          </el-form-item>
          <el-form-item :label="t('thesisDefense.chair')" required>
            <ThesisTeacherPicker :batch-id="batchId" :model-value="form.chairId"
              :selected="editing ? [{ id: editing.chairId, name: editing.chairName }] : []"
              @update:model-value="form.chairId = String($event)" />
          </el-form-item>
          <el-form-item :label="t('thesisDefense.members')" required>
            <ThesisTeacherPicker :batch-id="batchId" :model-value="form.memberIds" multiple :selected="editing?.members"
              @update:model-value="form.memberIds = Array.isArray($event) ? $event : []" />
          </el-form-item>
          <div class="defense-batch-toolbar">
            <el-button :disabled="saving" @click="formVisible = false">{{ t('thesis.cancel') }}</el-button>
            <el-button native-type="submit" type="primary" :loading="saving">{{ t('thesis.save') }}</el-button>
          </div>
        </el-form>
        <el-table :data="panels" row-key="id" :empty-text="t('thesisDefense.noPanels')">
          <el-table-column prop="name" :label="t('thesisDefense.panelName')" min-width="110" />
          <el-table-column :label="t('thesisDefense.startsAt')" min-width="165">
            <template #default="{ row }">{{ displayTime(row.startsAt) }}</template>
          </el-table-column>
          <el-table-column prop="location" :label="t('thesisDefense.location')" min-width="120" />
          <el-table-column prop="chairName" :label="t('thesisDefense.chair')" min-width="90" />
          <el-table-column prop="assignedCount" :label="t('thesisDefense.assignedCount')" min-width="90" />
          <el-table-column :label="t('thesisDefense.actions')" min-width="120">
            <template #default="{ row }">
              <el-button v-if="row.canEdit" link type="primary" @click="edit(row as DefensePanel)">{{ t('thesisDefense.editPanel') }}</el-button>
            </template>
          </el-table-column>
        </el-table>
      </template>
      <template v-else>
        <div class="defense-batch-toolbar">
          <span>{{ t('thesisDefense.selectResult') }}</span>
          <el-button type="primary" :disabled="!selected.length" :loading="saving" @click="publish">{{ t('thesisDefense.publish') }}</el-button>
        </div>
        <el-table :data="results" row-key="id" :empty-text="t('thesisDefense.noResults')" @selection-change="selected = $event as BatchResult[]">
          <el-table-column type="selection" :selectable="row => row.progress === 'ReadyToPublish'" width="48" />
          <el-table-column prop="studentNumber" :label="t('thesis.studentNumber')" min-width="95" />
          <el-table-column prop="studentName" :label="t('thesis.studentName')" min-width="100" />
          <el-table-column prop="title" :label="t('thesis.thesisTitle')" min-width="135" />
          <el-table-column :label="t('thesisDefense.decision')" min-width="105">
            <template #default="{ row }">{{ row.result?.decision ? t(`thesisDefense.decisions.${row.result.decision}`) : '—' }}</template>
          </el-table-column>
          <el-table-column :label="t('thesisQuality.resultScore')" prop="result.score" min-width="90" />
          <el-table-column :label="t('thesisQuality.advisorScore')" prop="result.advisorScore" min-width="90" />
          <el-table-column :label="t('thesisQuality.reviewerScore')" prop="result.reviewerScore" min-width="90" />
          <el-table-column :label="t('thesisQuality.defenseScore')" prop="result.defenseScore" min-width="130" />
          <el-table-column :label="t('thesisDefense.decisionNote')" prop="result.note" min-width="145" />
          <el-table-column :label="t('thesisDefense.result')" min-width="125">
            <template #default="{ row }">{{ row.progress ? t(`thesisDefense.progress.${row.progress}`) : '' }}</template>
          </el-table-column>
        </el-table>
        <el-pagination v-if="total > pageSize" v-model:current-page="page" :total="total" :page-size="pageSize"
          layout="prev, pager, next" @current-change="load" />
      </template>
    </div>
  </el-dialog>
</template>

<style scoped>
.defense-batch-content { min-height: 72px; display: grid; gap: 12px; }
.defense-batch-toolbar { display: flex; flex-wrap: wrap; align-items: center; justify-content: flex-end; gap: 8px; }
.defense-batch-toolbar span { margin-inline-end: auto; }
.defense-panel-form { border: 1px solid var(--line); border-radius: var(--radius-card, 12px); padding: 14px; }
</style>
