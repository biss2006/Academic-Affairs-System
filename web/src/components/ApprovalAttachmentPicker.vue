<script setup lang="ts">
import { onMounted, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'

const policyHintId = useId()
const props = defineProps<{ type: string }>()
const emit = defineEmits<{ change: [files: File[]] }>()
const { t } = useI18n()
const policy = ref<{ allowedExtensions: string; maxFileBytes: number; maxFileCount: number }>()
const loadError = ref('')
async function loadPolicy() {
  loadError.value = ''
  try {
    policy.value = (await http.get(`/approval-attachments/policy/${props.type}`)).data
  } catch (error) {
    loadError.value = apiErrorMessage(error)
  }
}
onMounted(loadPolicy)

function change(event: Event) {
  const limits = policy.value
  if (!limits) return
  const input = event.target as HTMLInputElement
  const files = Array.from(input.files ?? [])
  const allowed = limits.allowedExtensions.split(',').map(x => x.trim().toLowerCase())
  if (files.length > limits.maxFileCount || files.reduce((sum, x) => sum + x.size, 0) > 104857600 || files.some(x => !x.size || x.size > limits.maxFileBytes || !allowed.some(ext => x.name.toLowerCase().endsWith(ext)))) {
    ElMessage.warning(t('approvalAttachments.invalid'))
    input.value = ''; emit('change', []); return
  }
  emit('change', files)
}
</script>
<template>
  <div class="attachment-picker">
    <input type="file" :aria-label="t('approvalAttachments.title')" :aria-describedby="policyHintId" multiple :disabled="!policy" :accept="policy?.allowedExtensions" @change="change" />
    <p v-if="policy" :id="policyHintId" class="attachment-hint">
      {{ policy.allowedExtensions }} · {{ t('approvalAttachments.limits', { size: (policy.maxFileBytes / 1048576).toFixed(1), count: policy.maxFileCount }) }}
    </p>
    <div v-else-if="loadError" class="attachment-error">
      <span :id="policyHintId" role="alert">{{ loadError }}</span>
      <el-button link type="primary" @click="loadPolicy">{{ t('common.reload') }}</el-button>
    </div>
    <p v-else :id="policyHintId" class="attachment-hint" role="status">{{ t('approvalAttachments.loadingPolicy') }}</p>
  </div>
</template>
