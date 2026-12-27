<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import AttachmentPicker from '../../../components/AttachmentPicker.vue'
import AttachmentFileList from '../../../components/AttachmentFileList.vue'
import http, { apiErrorMessage } from '../../../api/http'
import { downloadApiFile } from '../../../api/excel'
import type { ProposalFile, ThesisArchiveStatus } from '../types/graduationTheses'

interface FinalVersion {
  id: string
  version: number
  status: ThesisArchiveStatus
  createdAt: string
  reviewedAt: string | null
  studentNote: string | null
  reviewNote: string | null
  advisorApproved: boolean | null
  advisorNote: string | null
  files: ProposalFile[]
}

interface ArchiveDetail {
  eligible: boolean
  revision: string
  canSubmit: boolean
  canReview: boolean
  canAdvise: boolean
  qualityManagementEnabled: boolean
  checklist: { key: string; complete: boolean; required: boolean }[]
  versions: FinalVersion[]
}

const props = defineProps<{ projectId: string }>()
const emit = defineEmits<{ changed: []; busy: [value: boolean] }>()
const { t, locale } = useI18n()
const archive = ref<ArchiveDetail>()
const errorText = ref('')
const loading = ref(false)
const saving = ref(false)
const upload = ref(false)
const note = ref('')
const files = ref<File[]>([])
const checklistReady = computed(() => !archive.value?.qualityManagementEnabled || archive.value.checklist.every(item => !item.required || item.complete))
function path(id = props.projectId) { return `/graduation-theses/projects/${id}` }
let requestId = 0

function dateText(value: string) {
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Shanghai',
  }).format(new Date(value))
}

async function load() {
  const request = ++requestId
  const id = props.projectId
  loading.value = true
  errorText.value = ''
  try {
    const { data } = await http.get<ArchiveDetail>(`${path(id)}/archive`)
    if (request === requestId) archive.value = data
  } catch (error) {
    if (request === requestId) errorText.value = apiErrorMessage(error)
  } finally {
    if (request === requestId) loading.value = false
  }
}

watch(() => props.projectId, () => {
  archive.value = undefined
  upload.value = false
  files.value = []
  note.value = ''
  void load()
}, { immediate: true })

async function save(action: () => Promise<unknown>, message: string) {
  if (saving.value) return
  saving.value = true
  emit('busy', true)
  try {
    await action()
    ElMessage.success(t(message))
    upload.value = false
    files.value = []
    note.value = ''
    await load()
    emit('changed')
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
    emit('busy', false)
  }
}

async function submit() {
  const current = archive.value
  const file = files.value[0]
  if (!current?.canSubmit || !file) return
  const form = new FormData()
  form.append('Revision', current.revision)
  form.append('Note', note.value.trim())
  form.append('Files', file)
  const id = props.projectId
  await save(() => http.post(`${path(id)}/final-submissions`, form), 'thesisArchive.submitted')
}

async function review(approved: boolean) {
  const current = archive.value
  const version = current?.versions[0]
  if ((!current?.canReview && !current?.canAdvise) || !version) return
  if (!approved && !note.value.trim()) return ElMessage.warning(t('thesisArchive.returnReason'))
  const id = props.projectId
  const comment = note.value.trim()
  await save(async () => {
    if (approved && current.canReview)
      await ElMessageBox.confirm(t('thesisArchive.lockConfirm'), t('thesisArchive.lock'), { type: 'warning' })
    return http.post(`${path(id)}/final-submissions/${version.id}/${current.canAdvise ? 'advisor-review' : 'review'}`, {
      approved, note: comment, revision: current.revision,
    })
  }, approved ? current.canAdvise ? 'thesisQuality.finalConfirmed' : 'thesisArchive.locked' : 'thesisArchive.returned')
}

async function download(version: FinalVersion, file: ProposalFile) {
  try {
    await downloadApiFile(`${path()}/final-submissions/${version.id}/attachments/${file.id}`, file.fileName, undefined, file.fileName)
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}
</script>

<template>
  <section v-if="loading || errorText || archive?.eligible" v-loading="loading" class="thesis-archive">
    <h4>{{ t('thesisArchive.title') }}</h4>
    <el-alert v-if="errorText" :title="errorText" type="error" :closable="false">
      <el-button link @click="load">{{ t('common.reload') }}</el-button>
    </el-alert>
    <template v-if="archive?.eligible">
      <section v-if="archive.checklist?.length">
        <h4>{{ t('thesisQuality.checklistTitle') }}</h4>
        <p v-for="item in archive.checklist" :key="item.key">
          {{ t(`thesisQuality.checklist.${item.key}`) }} · {{ t(item.complete ? 'thesisQuality.complete' : item.required ? 'thesisQuality.incomplete' : 'thesisQuality.optional') }}
        </p>
      </section>
      <p v-if="!archive.versions.length">{{ t('thesisArchive.waiting') }}</p>
      <el-button v-if="archive.canSubmit && !upload" type="primary" @click="upload = true">{{ t('thesisArchive.submit') }}</el-button>
      <el-form v-if="archive.canSubmit && upload" :disabled="saving" label-position="top" @submit.prevent="submit">
        <el-form-item :label="t('thesis.note')">
          <el-input v-model="note" type="textarea" :rows="2" maxlength="1000" />
        </el-form-item>
        <AttachmentPicker policy-endpoint="/graduation-theses/final-policy" @change="files = $event" />
        <el-button native-type="submit" type="primary" :loading="saving" :disabled="files.length !== 1">{{ t('thesisArchive.submit') }}</el-button>
        <el-button :disabled="saving" @click="upload = false; files = []; note = ''">{{ t('thesis.cancel') }}</el-button>
      </el-form>
      <article v-for="version in archive.versions" :key="version.id" class="archive-version">
        <div class="archive-heading">
          <strong>{{ t('thesis.version', { number: version.version }) }}</strong>
          <el-tag :type="version.status === 'Locked' ? 'success' : version.status === 'Returned' ? 'warning' : 'info'">
            {{ t(`thesisArchive.status.${version.status}`) }}
          </el-tag>
          <time :datetime="version.createdAt">{{ dateText(version.createdAt) }}</time>
        </div>
        <p v-if="version.studentNote">{{ version.studentNote }}</p>
        <AttachmentFileList :files="version.files" @download="file => download(version, file)" />
        <p v-if="version.reviewedAt">{{ t('thesisArchive.reviewedAt', { date: dateText(version.reviewedAt) }) }}</p>
        <p v-if="version.reviewNote">{{ version.reviewNote }}</p>
        <p v-if="version.advisorApproved != null">{{ t(version.advisorApproved ? 'thesisQuality.finalConfirmed' : 'thesisArchive.returned') }}<template v-if="version.advisorNote"> · {{ version.advisorNote }}</template></p>
      </article>
      <el-form v-if="archive.canReview || archive.canAdvise" :disabled="saving" label-position="top" @submit.prevent>
        <el-form-item :label="t('thesis.reviewNote')">
          <el-input v-model="note" type="textarea" :rows="2" maxlength="1000" />
        </el-form-item>
        <el-button :disabled="saving" @click="review(false)">{{ t('thesisArchive.return') }}</el-button>
        <el-button type="primary" :loading="saving" :disabled="archive.canReview && !checklistReady" @click="review(true)">{{ t(archive.canAdvise ? 'thesisQuality.confirmFinal' : 'thesisArchive.lock') }}</el-button>
      </el-form>
    </template>
  </section>
</template>

<style scoped>
.thesis-archive { min-height: 45px; border-top: 1px solid var(--line); padding-top: 12px; }
.archive-version { margin-top: 10px; padding: 8px 0; border-top: 1px solid var(--line); }
.archive-heading { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; }
.archive-heading time { color: var(--muted); }
.archive-version p { white-space: pre-wrap; overflow-wrap: anywhere; }
</style>
