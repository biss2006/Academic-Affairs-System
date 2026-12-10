<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import AttachmentPicker from './AttachmentPicker.vue'
import AttachmentFileList from './AttachmentFileList.vue'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import type { ProposalFile, ThesisArchiveStatus } from '../types/graduationTheses'

interface FinalVersion {
  id: string
  version: number
  status: ThesisArchiveStatus
  createdAt: string
  reviewedAt: string | null
  studentNote: string | null
  reviewNote: string | null
  files: ProposalFile[]
}

interface ArchiveDetail {
  eligible: boolean
  revision: string
  canSubmit: boolean
  canReview: boolean
  versions: FinalVersion[]
}

const props = defineProps<{ projectId: string }>()
const emit = defineEmits<{ changed: [] }>()
const { t, locale } = useI18n()
const archive = ref<ArchiveDetail>()
const errorText = ref('')
const loading = ref(false)
const saving = ref(false)
const upload = ref(false)
const note = ref('')
const files = ref<File[]>([])
const base = `/graduation-theses/projects/${props.projectId}`

function dateText(value: string) {
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Shanghai',
  }).format(new Date(value))
}

async function load() {
  loading.value = true
  errorText.value = ''
  try {
    archive.value = (await http.get<ArchiveDetail>(`${base}/archive`)).data
  } catch (error) {
    errorText.value = apiErrorMessage(error)
  } finally {
    loading.value = false
  }
}

onMounted(load)

async function save(action: () => Promise<unknown>, message: string) {
  if (saving.value) return
  saving.value = true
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
  await save(() => http.post(`${base}/final-submissions`, form), 'thesisArchive.submitted')
}

async function review(approved: boolean) {
  const current = archive.value
  const version = current?.versions[0]
  if (!current?.canReview || !version) return
  if (!approved && !note.value.trim()) return ElMessage.warning(t('thesisArchive.returnReason'))
  await save(async () => {
    if (approved)
      await ElMessageBox.confirm(t('thesisArchive.lockConfirm'), t('thesisArchive.lock'), { type: 'warning' })
    return http.post(`${base}/final-submissions/${version.id}/review`, {
      approved, note: note.value.trim(), revision: current.revision,
    })
  }, approved ? 'thesisArchive.locked' : 'thesisArchive.returned')
}

async function download(version: FinalVersion, file: ProposalFile) {
  try {
    await downloadApiFile(`${base}/final-submissions/${version.id}/attachments/${file.id}`, file.fileName, undefined, file.fileName)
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
      <p v-if="!archive.versions.length">{{ t('thesisArchive.waiting') }}</p>
      <el-button v-if="archive.canSubmit && !upload" type="primary" @click="upload = true">{{ t('thesisArchive.submit') }}</el-button>
      <el-form v-if="archive.canSubmit && upload" label-position="top" @submit.prevent="submit">
        <el-form-item :label="t('thesis.note')">
          <el-input v-model="note" type="textarea" :rows="2" maxlength="1000" />
        </el-form-item>
        <AttachmentPicker policy-endpoint="/graduation-theses/final-policy" @change="files = $event" />
        <el-button native-type="submit" type="primary" :loading="saving" :disabled="files.length !== 1">{{ t('thesisArchive.submit') }}</el-button>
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
      </article>
      <el-form v-if="archive.canReview" label-position="top" @submit.prevent>
        <el-form-item :label="t('thesis.reviewNote')">
          <el-input v-model="note" type="textarea" :rows="2" maxlength="1000" />
        </el-form-item>
        <el-button :disabled="saving" @click="review(false)">{{ t('thesisArchive.return') }}</el-button>
        <el-button type="primary" :loading="saving" @click="review(true)">{{ t('thesisArchive.lock') }}</el-button>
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
