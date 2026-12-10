<script setup lang="ts">
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
import { Download } from '@element-plus/icons-vue'

interface Attachment {
  id: string
  fileName: string
  length: number
}

defineProps<{ files: Attachment[] }>()
defineEmits<{ download: [file: Attachment] }>()
</script>

<template>
  <ul class="attachment-files">
    <li v-for="file in files" :key="file.id">
      <button type="button" @click="$emit('download', file)">
        <el-icon aria-hidden="true"><Download /></el-icon>
        <span>{{ file.fileName }}</span>
      </button>
      <small>{{ (file.length / 1024).toFixed(1) }} {{ t('displayLabels.kibibytes') }}</small>
    </li>
  </ul>
</template>

<style scoped>
.attachment-files { list-style: none; margin: 8px 0 0; padding: 0; }
.attachment-files li {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto;
  align-items: center;
  gap: 12px;
  padding: 4px 0;
  border-bottom: 1px solid var(--line);
}
.attachment-files button {
  display: flex;
  align-items: center;
  gap: 8px;
  min-height: 36px;
  padding: 4px 8px;
  border: 0;
  border-radius: var(--radius-control);
  color: var(--action-primary);
  background: transparent;
  text-align: start;
}
.attachment-files button:hover { background: var(--selection-surface); }
.attachment-files button span { min-width: 0; overflow-wrap: anywhere; }
.attachment-files small { color: var(--muted); font-variant-numeric: tabular-nums; }
</style>
