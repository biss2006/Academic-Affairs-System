<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
const props = defineProps<{ type: string; id: string }>()
const { locale } = useI18n()
const files = ref<{ id: string; fileName: string; length: number }[]>([])
onMounted(async () => { try { files.value = (await http.get(`/approval-attachments/${props.type}/${props.id}`)).data } catch (e) { ElMessage.error(apiErrorMessage(e)) } })
async function download(file: { id: string; fileName: string }) {
  try {
    const response = await http.get(`/approval-attachments/${props.type}/${props.id}/${file.id}`, { responseType: 'blob' })
    const url = URL.createObjectURL(response.data); const link = document.createElement('a'); link.href = url; link.download = file.fileName; link.click(); setTimeout(() => URL.revokeObjectURL(url), 1000)
  } catch (e) { ElMessage.error(apiErrorMessage(e)) }
}
</script>
<template>
  <section><strong>{{ locale.startsWith('zh') ? '附件' : 'Attachments' }}</strong><p v-if="!files.length">{{ locale.startsWith('zh') ? '暂无附件' : 'No attachments' }}</p><div v-for="file in files" :key="file.id"><el-button link type="primary" @click="download(file)">{{ file.fileName }}</el-button> ({{ (file.length / 1024).toFixed(1) }} KiB)</div></section>
</template>
