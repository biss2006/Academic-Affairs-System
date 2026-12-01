<script setup lang="ts">
import { onMounted, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'

const policyHintId = useId()
const props = defineProps<{ type: string }>()
const emit = defineEmits<{ change: [files: File[]] }>()
const { locale } = useI18n()
const policy = ref({ allowedExtensions: '', maxFileBytes: 0, maxFileCount: 0 })
const ready = ref(false)
onMounted(async () => {
  try { policy.value = (await http.get(`/approval-attachments/policy/${props.type}`)).data; ready.value = true }
  catch (e) { ElMessage.error(apiErrorMessage(e)) }
})
function change(event: Event) {
  const input = event.target as HTMLInputElement
  const files = Array.from(input.files ?? [])
  const allowed = policy.value.allowedExtensions.split(',').map(x => x.trim().toLowerCase())
  if (files.length > policy.value.maxFileCount || files.reduce((sum, x) => sum + x.size, 0) > 104857600 || files.some(x => !x.size || x.size > policy.value.maxFileBytes || !allowed.some(ext => x.name.toLowerCase().endsWith(ext)))) {
    ElMessage.warning(locale.value.startsWith('zh') ? '附件格式、大小或数量不符合要求。' : 'Attachment type, size or count does not meet the requirements.')
    input.value = ''; emit('change', []); return
  }
  emit('change', files)
}
</script>
<template>
  <div class="attachment-picker">
    <input type="file" :aria-label="locale.startsWith('zh') ? '附件' : 'Attachments'" :aria-describedby="ready ? policyHintId : undefined" multiple :disabled="!ready" :accept="policy.allowedExtensions" @change="change" />
    <p v-if="ready" :id="policyHintId" class="attachment-hint">{{ policy.allowedExtensions }} · {{ (policy.maxFileBytes / 1048576).toFixed(1) }} MiB / {{ locale.startsWith('zh') ? '文件' : 'file' }} · {{ locale.startsWith('zh') ? '最多' : 'up to' }} {{ policy.maxFileCount }} · {{ locale.startsWith('zh') ? '总计不超过 100 MiB' : '100 MiB total' }}</p>
  </div>
</template>
