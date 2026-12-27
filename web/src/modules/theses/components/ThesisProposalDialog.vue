<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import AttachmentPicker from '../../../components/AttachmentPicker.vue'
import AttachmentFileList from '../../../components/AttachmentFileList.vue'
import http, { apiErrorMessage } from '../../../api/http'
import { downloadApiFile } from '../../../api/excel'
import type { ProposalDetail, ProposalFile, ProposalVersion } from '../types/graduationTheses'

const props = defineProps<{ projectId: string | null; mode: 'manage' | 'student' | 'advisor' }>()
const emit = defineEmits<{ close: []; changed: [] }>()
const { t, locale } = useI18n()
const project = ref<ProposalDetail>()
const loading = ref(false)
const saving = ref(false)
const error = ref('')
const note = ref('')
const files = ref<File[]>([])
const showForm = ref(false)
const latest = computed(() => project.value?.submissions[0])
let requestId = 0

watch(() => props.projectId, id => {
  requestId++
  project.value = undefined
  note.value = ''
  files.value = []
  showForm.value = false
  error.value = ''
  loading.value = false
  if (id) void load(id)
}, { immediate: true })

async function load(id: string) {
  const request = ++requestId
  loading.value = true
  error.value = ''
  try {
    const { data } = await http.get<ProposalDetail>(`/graduation-theses/projects/${id}`)
    if (request === requestId) project.value = data
  } catch (cause) {
    if (request === requestId) error.value = apiErrorMessage(cause)
  } finally {
    if (request === requestId) loading.value = false
  }
}

function dateText(value: string) {
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Shanghai',
  }).format(new Date(value))
}

async function download(submission: ProposalVersion, file: ProposalFile) {
  try {
    await downloadApiFile(`/graduation-theses/projects/${project.value?.id}/proposals/${submission.id}/attachments/${file.id}`,
      file.fileName, undefined, file.fileName)
  } catch (cause) {
    ElMessage.error(apiErrorMessage(cause))
  }
}

async function save(approved?: boolean) {
  const current = project.value
  if (!current || saving.value) return
  const path = `/graduation-theses/projects/${current.id}/proposals`
  const comment = note.value.trim()
  if (approved === undefined && !files.value.length) return ElMessage.warning(t('thesis.uploadRequired'))
  if (approved === false && !comment) return ElMessage.warning(t('thesis.reviewNoteRequired'))
  saving.value = true
  try {
    if (approved === undefined) {
      const form = new FormData()
      form.append('Revision', current.revision)
      form.append('Note', comment)
      for (const file of files.value) form.append('Files', file)
      await http.post(path, form)
    } else if (latest.value) {
      await http.post(`${path}/${latest.value.id}/review`, { approved, note: comment, revision: current.revision })
    } else return
    ElMessage.success(t(approved === undefined ? 'thesis.submitted' : 'thesis.reviewed'))
    if (props.projectId === current.id) {
      showForm.value = false
      note.value = ''
      files.value = []
      await load(current.id)
    }
    emit('changed')
  } catch (cause) {
    ElMessage.error(apiErrorMessage(cause))
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <el-dialog
    :model-value="Boolean(projectId)" :title="t('thesis.proposal')"
    width="min(680px, 94vw)" :close-on-click-modal="false" :show-close="!saving"
    :close-on-press-escape="!saving" @close="emit('close')"
  >
    <div v-loading="loading" class="proposal-detail">
      <el-alert v-if="error" :title="error" type="error" show-icon :closable="false">
        <el-button v-if="projectId" link type="primary" @click="load(projectId)">{{ t('common.reload') }}</el-button>
      </el-alert>
      <template v-if="project">
        <el-alert v-if="project.taskReady === false" :title="t('thesisProcess.gateHint')" type="info" :closable="false" />
        <header class="proposal-heading">
          <div>
            <h3>{{ project.title || t('thesis.unassigned') }}</h3>
            <p>{{ project.batchName }} · {{ project.studentName }}（{{ project.studentNumber }}）</p>
            <p>{{ project.advisorName || t('thesis.unassigned') }} · {{ t('thesis.viewDeadline', { date: project.proposalDeadline }) }}</p>
          </div>
          <el-tag>{{ t(`thesis.statuses.${project.proposalStatus}`) }}</el-tag>
        </header>

        <el-form v-if="showForm && mode === 'student' && project.canSubmit" label-position="top" @submit.prevent="save()">
          <el-form-item :label="t('thesis.note')">
            <el-input v-model="note" type="textarea" :rows="3" maxlength="1000" show-word-limit />
          </el-form-item>
          <AttachmentPicker policy-endpoint="/graduation-theses/proposal-policy" @change="files = $event" />
          <div class="proposal-actions">
            <el-button :disabled="saving" @click="showForm = false; files = []">{{ t('thesis.cancel') }}</el-button>
            <el-button native-type="submit" type="primary" :loading="saving" :disabled="!files.length">{{ t('thesis.submit') }}</el-button>
          </div>
        </el-form>
        <el-form v-else-if="mode === 'advisor' && project.canReview" label-position="top" @submit.prevent>
          <el-form-item :label="t('thesis.reviewNote')">
            <el-input v-model="note" type="textarea" :rows="3" maxlength="1000" show-word-limit />
          </el-form-item>
          <div class="proposal-actions">
            <el-button :disabled="saving" @click="save(false)">{{ t('thesis.return') }}</el-button>
            <el-button type="primary" :loading="saving" @click="save(true)">{{ t('thesis.approve') }}</el-button>
          </div>
        </el-form>
        <el-button v-else-if="mode === 'student' && project.canSubmit" type="primary" @click="showForm = true">
          {{ t(project.proposalStatus === 'Returned' ? 'thesis.resubmit' : 'thesis.submit') }}
        </el-button>
        <el-alert v-else-if="mode === 'student' && project.deadlinePassed && (project.proposalStatus === 'NotSubmitted' || project.proposalStatus === 'Returned')"
          :title="t('thesis.closedHint')" type="warning" show-icon :closable="false" />

        <section>
          <h4>{{ t('thesis.sheetEntry') }}</h4>
          <p v-if="!project.submissions.length">{{ t('thesis.noSubmissions') }}</p>
          <article v-for="submission in project.submissions" :key="submission.id" class="proposal-version">
            <div class="proposal-version-header">
              <strong>{{ t('thesis.version', { number: submission.version }) }} · {{ submission.title }}</strong>
              <el-tag effect="plain">{{ t(`thesis.statuses.${submission.status}`) }}</el-tag>
            </div>
            <time :datetime="submission.createdAt">{{ dateText(submission.createdAt) }}</time>
            <p v-if="submission.note">{{ submission.note }}</p>
            <AttachmentFileList :files="submission.files" @download="file => download(submission, file)" />
            <div v-if="submission.reviewedAt" class="proposal-comment">
              <strong>{{ t('thesis.reviewNote') }}</strong>
              <time :datetime="submission.reviewedAt">{{ dateText(submission.reviewedAt) }}</time>
              <p v-if="submission.reviewNote">{{ submission.reviewNote }}</p>
            </div>
          </article>
        </section>
      </template>
    </div>
  </el-dialog>
</template>

<style scoped>
.proposal-detail { min-height: 72px; display: grid; gap: 18px; }
.proposal-heading, .proposal-version-header { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 8px 16px; }
.proposal-heading h3 { margin: 0; font-size: 18px; color: var(--text); overflow-wrap: anywhere; }
.proposal-heading p { margin: 4px 0 0; }
.proposal-actions { display: flex; justify-content: flex-end; margin-top: 12px; }
.proposal-detail h4 { margin: 0 0 8px; }
.proposal-version { border-top: 1px solid var(--line); padding: 12px 0; }
.proposal-version p { white-space: pre-wrap; overflow-wrap: anywhere; margin: 6px 0; }
.proposal-version time { color: var(--muted); display: block; font-size: 12px; }
.proposal-comment { margin-top: 8px; padding-inline-start: 12px; border-inline-start: 2px solid var(--line); }
</style>
