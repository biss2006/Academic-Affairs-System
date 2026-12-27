<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http from '../../../api/http'
import type { ThesisProject } from '../types/graduationTheses'
import ThesisTeacherPicker from './ThesisTeacherPicker.vue'

const props = defineProps<{
  saving: boolean
  refresh: () => Promise<void>
  mutate: (action: () => Promise<void>) => Promise<void>
}>()
const { t } = useI18n()
const assignment = ref<ThesisProject>()
const assignmentForm = reactive({ title: '', advisorId: '', changeReason: '' })
function openAssignment(row: ThesisProject) {
  assignment.value = row
  assignmentForm.title = row.title ?? ''
  assignmentForm.advisorId = row.advisorId ?? ''
  assignmentForm.changeReason = ''
}

function setAdvisor(value: string | string[]) {
  if (typeof value === 'string') assignmentForm.advisorId = value
}

async function saveAssignment() {
  const row = assignment.value
  if (!row) return
  if (!assignmentForm.title.trim() || !assignmentForm.advisorId ||
    (row.title && (row.title !== assignmentForm.title.trim() || row.advisorId !== assignmentForm.advisorId) && !assignmentForm.changeReason.trim())) {
    ElMessage.warning(t('thesis.required'))
    return
  }
  await props.mutate(async () => {
    await http.put(`/graduation-theses/projects/${row.id}/assignment`, { ...assignmentForm, revision: row.revision })
    assignment.value = undefined
    await props.refresh()
  })
}

defineExpose({ openAssignment })
</script>

<template>
  <el-dialog :model-value="Boolean(assignment)" :title="t(assignment?.title ? 'thesis.reassign' : 'thesis.assign')"
    width="min(540px, 94vw)" @close="assignment = undefined">
    <p v-if="assignment">{{ assignment.studentName }}（{{ assignment.studentNumber }}）</p>
    <el-form label-position="top" @submit.prevent="saveAssignment">
      <el-form-item :label="t('thesis.thesisTitle')" required>
        <el-input v-model="assignmentForm.title" maxlength="200" />
      </el-form-item>
      <el-form-item :label="t('thesis.supervisor')" required>
        <ThesisTeacherPicker
          v-if="assignment"
          :key="assignment.id"
          :batch-id="assignment.batchId"
          :model-value="assignmentForm.advisorId"
          :selected="assignment.advisorId && assignment.advisorName ? [{ id: assignment.advisorId, name: assignment.advisorName }] : []"
          @update:model-value="setAdvisor"
        />
      </el-form-item>
      <el-form-item v-if="assignment?.title" :label="t('thesis.reason')">
        <el-input v-model="assignmentForm.changeReason" type="textarea" :rows="3" maxlength="500" />
      </el-form-item>
      <div class="thesis-dialog-actions">
        <el-button @click="assignment = undefined">{{ t('thesis.cancel') }}</el-button>
        <el-button type="primary" native-type="submit" :loading="saving">{{ t('thesis.save') }}</el-button>
      </div>
    </el-form>
  </el-dialog>
</template>

<style scoped>
.thesis-dialog-actions { display: flex; justify-content: flex-end; gap: 8px; }
.thesis-dialog-actions .el-button + .el-button { margin-left: 0; }
</style>
