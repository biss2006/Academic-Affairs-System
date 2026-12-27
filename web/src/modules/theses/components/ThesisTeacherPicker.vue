<script setup lang="ts">
import { ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'

interface TeacherOption { id: string; name: string; teacherNumber?: string }
const props = defineProps<{
  batchId: string
  modelValue: string | string[]
  multiple?: boolean
  selected?: TeacherOption[]
}>()
const emit = defineEmits<{ 'update:modelValue': [value: string | string[]] }>()
const { t } = useI18n()
const options = ref<TeacherOption[]>([])
const loading = ref(false)
let requestId = 0

async function search(keyword = '') {
  const request = ++requestId
  loading.value = true
  try {
    const { data } = await http.get<TeacherOption[]>(`/graduation-theses/batches/${props.batchId}/advisors`, { params: { keyword } })
    if (request !== requestId) return
    const selected = new Set(Array.isArray(props.modelValue) ? props.modelValue : [props.modelValue])
    const byId = new Map([...options.value, ...(props.selected ?? [])].filter(item => selected.has(item.id)).map(item => [item.id, item]))
    for (const item of data) byId.set(item.id, item)
    options.value = [...byId.values()]
  } catch (error) {
    if (request === requestId) ElMessage.error(apiErrorMessage(error))
  } finally {
    if (request === requestId) loading.value = false
  }
}

watch(() => props.batchId, () => {
  options.value = props.selected ?? []
  void search()
}, { immediate: true })
</script>

<template>
  <el-select :model-value="modelValue" :multiple="multiple" filterable remote :remote-method="search"
    :loading="loading" :placeholder="t('thesis.searchAdvisor')" @update:model-value="emit('update:modelValue', $event)">
    <el-option v-for="item in options" :key="item.id" :value="item.id"
      :label="item.teacherNumber ? `${item.name} · ${item.teacherNumber}` : item.name" />
  </el-select>
</template>
