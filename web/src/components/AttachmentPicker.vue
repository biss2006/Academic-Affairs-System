<script setup lang="ts">
import { onMounted, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../api/http'

const policyHintId = useId()
const props = defineProps<{ policyEndpoint: string }>()
const emit = defineEmits<{ change: [files: File[]] }>()
const { t } = useI18n()
const policy = ref<{ allowedExtensions: string; maxFileBytes: number; maxFileCount: number }>()
const loadError = ref('')
const invalidSelection = ref(false)
const fileInput = ref<HTMLInputElement | null>(null)

function reset() {
  if (fileInput.value) fileInput.value.value = ''
  invalidSelection.value = false
}
defineExpose({ reset })
async function loadPolicy() {
  loadError.value = ''
  try {
    policy.value = (await http.get(props.policyEndpoint)).data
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
  const allowed = limits.allowedExtensions.split(',').map(ext => ext.trim().toLowerCase())
  const totalBytes = files.reduce((total, file) => total + file.size, 0)
  const invalidFile = files.some(file => !file.size || file.size > limits.maxFileBytes ||
    !allowed.some(ext => file.name.toLowerCase().endsWith(ext)))
  invalidSelection.value = files.length > limits.maxFileCount || totalBytes > 104857600 || invalidFile
  if (invalidSelection.value) input.value = ''
  emit('change', invalidSelection.value ? [] : files)
}
</script>
<template>
  <div class="attachment-picker">
    <input ref="fileInput" type="file" :aria-invalid="invalidSelection || undefined" :aria-label="t('approvalAttachments.title')" :aria-describedby="invalidSelection ? `${policyHintId} ${policyHintId}-error` : policyHintId" multiple :disabled="!policy" :accept="policy?.allowedExtensions" @change="change" />
    <p v-if="policy" :id="policyHintId" class="attachment-hint">
      {{ policy.allowedExtensions }} · {{ t('approvalAttachments.limits', { size: (policy.maxFileBytes / 1048576).toFixed(1), count: policy.maxFileCount }) }}
    </p>
    <div v-else-if="loadError" class="attachment-error">
      <span :id="policyHintId" role="alert">{{ loadError }}</span>
      <el-button link type="primary" @click="loadPolicy">{{ t('common.reload') }}</el-button>
    </div>
    <p v-else :id="policyHintId" class="attachment-hint" role="status">{{ t('approvalAttachments.loadingPolicy') }}</p>
    <p v-if="invalidSelection" :id="`${policyHintId}-error`" class="attachment-error" role="alert">
      {{ t('approvalAttachments.invalid') }}
    </p>
  </div>
</template>
