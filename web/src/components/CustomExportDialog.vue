<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'

const { t } = useI18n()
defineProps<{ hint?: string }>()
const emit = defineEmits<{ export: [columns: number[], filename: string, format: string] }>()
const visible = ref(false)
const headers = ref<string[]>([])
const selected = ref<number[]>([])
const filename = ref('')
const format = ref('xlsx')
const dragging = ref<number | null>(null)
const available = computed(() => headers.value.map((label, index) => ({ label, index })).filter(item => !selected.value.includes(item.index)))

function open(columns: string[], defaultName: string) {
  headers.value = columns
  selected.value = columns.map((_, index) => index)
  filename.value = defaultName.replace(/\.(xlsx|txt|dbf)$/i, '')
  format.value = 'xlsx'
  visible.value = true
}
function move(from: number, to: number) {
  if (to < 0 || to >= selected.value.length || from === to) return
  const [item] = selected.value.splice(from, 1)
  if (item !== undefined) selected.value.splice(to, 0, item)
}
function submit() {
  const name = filename.value.trim().replace(/[\\/:*?"<>|]/g, '_').replace(/\.(xlsx|txt|dbf)$/i, '')
  if (!selected.value.length || !name) return
  emit('export', [...selected.value], `${name}.${format.value}`, format.value)
  visible.value = false
}
defineExpose({ open })
</script>

<template>
  <el-dialog v-model="visible" :title="t('customExport.title')" width="760px" class="custom-export-dialog" destroy-on-close>
    <p class="export-hint">{{ hint ?? t('customExport.hint') }}</p>
    <div class="export-columns">
      <section class="column-panel">
        <div class="panel-heading"><strong>{{ t('customExport.available') }}</strong><el-button link type="primary" @click="selected = headers.map((_, index) => index)">{{ t('customExport.addAll') }}</el-button></div>
        <div class="column-list">
          <button v-for="item in available" :key="item.index" class="column-item available-item" type="button" @click="selected.push(item.index)"><span>{{ item.label }}</span><span aria-hidden="true">＋</span></button>
          <p v-if="!available.length" class="empty">{{ t('customExport.noneAvailable') }}</p>
        </div>
      </section>
      <section class="column-panel">
        <div class="panel-heading"><strong>{{ t('customExport.selected') }} ({{ selected.length }})</strong><el-button link type="primary" @click="selected = []">{{ t('customExport.clear') }}</el-button></div>
        <div class="column-list">
          <div v-for="(index, position) in selected" :key="index" class="column-item" draggable="true" @dragstart="dragging = position" @dragend="dragging = null" @dragover.prevent @drop.prevent="dragging !== null && move(dragging, position); dragging = null">
            <span class="column-label"><span aria-hidden="true" class="drag-handle">⠿</span> {{ headers[index] }}</span>
            <span class="column-actions"><button type="button" :aria-label="t('customExport.up')" :disabled="position === 0" @click="move(position, position - 1)">↑</button><button type="button" :aria-label="t('customExport.down')" :disabled="position === selected.length - 1" @click="move(position, position + 1)">↓</button><button type="button" :aria-label="t('customExport.remove')" @click="selected.splice(position, 1)">×</button></span>
          </div>
          <p v-if="!selected.length" class="empty">{{ t('customExport.noneSelected') }}</p>
        </div>
      </section>
    </div>
    <el-form label-position="top" class="export-options">
      <el-form-item :label="t('customExport.format')"><el-radio-group v-model="format"><el-radio value="xlsx">{{ t('displayLabels.excel') }}</el-radio><el-radio value="txt">{{ t('displayLabels.txt') }}</el-radio><el-radio value="dbf">{{ t('displayLabels.dbf') }}</el-radio></el-radio-group></el-form-item>
      <p v-if="format === 'dbf'" class="export-hint">{{ t('customExport.dbfHint') }}</p>
      <el-form-item :label="t('customExport.filename')"><el-input v-model="filename" maxlength="120"><template #append>.{{ format }}</template></el-input></el-form-item>
    </el-form>
    <template #footer><el-button @click="visible = false">{{ t('businessLabels.cancel') }}</el-button><el-button type="primary" :disabled="!selected.length || !filename.trim()" @click="submit">{{ t('baseData.export') }}</el-button></template>
  </el-dialog>
</template>

<style scoped>
.export-hint { margin: 0 0 16px; color: var(--muted); }
.export-columns { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; }
.column-panel { border: 1px solid var(--line); border-radius: var(--radius-card); overflow: hidden; min-width: 0; }
.panel-heading { display: flex; align-items: center; justify-content: space-between; padding: 10px 14px; background: var(--surface-muted); }
.column-list { max-height: 320px; overflow-y: auto; padding: 10px; }
.column-item { display: flex; align-items: center; justify-content: space-between; gap: 8px; width: 100%; margin-bottom: 8px; padding: 8px 10px; border: 1px solid var(--line); border-radius: var(--radius-control); background: var(--surface); color: var(--ink); text-align: left; }
.available-item { cursor: pointer; overflow-wrap: anywhere; }
.available-item:hover { border-color: var(--el-color-primary); color: var(--el-color-primary); }
.column-label { min-width: 0; overflow-wrap: anywhere; }
.drag-handle { cursor: grab; color: var(--muted); }
.column-actions { display: flex; flex-shrink: 0; gap: 3px; }
.column-actions button { min-width: 32px; min-height: 32px; border-radius: var(--radius-sm); border: 0; background: transparent; color: var(--el-color-primary); cursor: pointer; font-size: 16px; }
.column-actions button:enabled:hover { background: var(--selection-surface); }
.column-actions button:disabled { color: var(--button-disabled-text); cursor: not-allowed; }
.empty { color: var(--muted); text-align: center; }
.export-options { margin-top: 16px; }
@media (max-width: 600px) { .export-columns { grid-template-columns: 1fr; } .column-list { max-height: 180px; } }
</style>
