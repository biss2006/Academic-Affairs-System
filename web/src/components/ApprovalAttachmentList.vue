<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import AttachmentFileList from './AttachmentFileList.vue'

const props = defineProps<{ type: string; id: string }>()
const { t } = useI18n()
const files = ref<{ id: string; fileName: string; length: number }[]>([])
const loading = ref(true)
const loadError = ref('')
async function loadFiles() {
  loading.value = true
  loadError.value = ''
  try {
    files.value = (await http.get(`/approval-attachments/${props.type}/${props.id}`)).data
  } catch (error) {
    loadError.value = apiErrorMessage(error)
  } finally {
    loading.value = false
  }
}
onMounted(loadFiles)

async function download(file: { id: string; fileName: string }) {
  try {
    const response = await http.get(`/approval-attachments/${props.type}/${props.id}/${file.id}`, { responseType: 'blob' })
    const url = URL.createObjectURL(response.data); const link = document.createElement('a'); link.href = url; link.download = file.fileName; link.click(); setTimeout(() => URL.revokeObjectURL(url), 1000)
  } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
</script>
<template>
  <section>
    <strong>{{ t('approvalAttachments.title') }}</strong>
    <p v-if="loading" class="attachment-hint" role="status">{{ t('approvalAttachments.loading') }}</p>
    <div v-else-if="loadError" class="attachment-error">
      <span role="alert">{{ loadError }}</span>
      <el-button link type="primary" @click="loadFiles">{{ t('common.reload') }}</el-button>
    </div>
    <p v-else-if="!files.length" class="attachment-hint">{{ t('approvalAttachments.empty') }}</p>
    <AttachmentFileList v-else :files="files" @download="download" />
  </section>
</template>
