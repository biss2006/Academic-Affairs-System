<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'

const { t } = useI18n()
const emit = defineEmits<{ saved: [] }>()
const saving = ref(false)
const termId = ref('')
const settingDialog = ref(false)
const settingForm = reactive({ gradeDeadline: '', experimentGradeDeadline: '', reminderCooldownHours: 24 })

function open(id: string, setting: typeof settingForm) {
  if (!id || !setting || saving.value) return
  termId.value = id
  settingForm.gradeDeadline = setting.gradeDeadline.slice(0, 16)
  settingForm.experimentGradeDeadline = setting.experimentGradeDeadline.slice(0, 16)
  settingForm.reminderCooldownHours = setting.reminderCooldownHours
  settingDialog.value = true
}

async function saveSetting() {
  if (saving.value) return
  saving.value = true
  try {
    await http.put(`/teaching-monitoring/settings/${termId.value}`, {
      gradeDeadline: new Date(settingForm.gradeDeadline).toISOString(),
      experimentGradeDeadline: new Date(settingForm.experimentGradeDeadline).toISOString(),
      reminderCooldownHours: settingForm.reminderCooldownHours,
    })
    settingDialog.value = false
    ElMessage.success(t('teachingMonitoring.saved'))
    emit('saved')
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}

defineExpose({ open })
</script>

<template>
  <el-dialog v-model="settingDialog" :title="t('teachingMonitoring.settingsTitle')" width="560px">
    <el-form label-position="top">
      <el-form-item :label="t('teachingMonitoring.gradeDeadline')"><el-date-picker v-model="settingForm.gradeDeadline" type="datetime" value-format="YYYY-MM-DDTHH:mm" /></el-form-item>
      <el-form-item :label="t('teachingMonitoring.labDeadlineSetting')"><el-date-picker v-model="settingForm.experimentGradeDeadline" type="datetime" value-format="YYYY-MM-DDTHH:mm" /></el-form-item>
      <el-form-item :label="t('teachingMonitoring.cooldown')"><el-input-number v-model="settingForm.reminderCooldownHours" :min="1" :max="168" /></el-form-item>
    </el-form>
    <template #footer><el-button @click="settingDialog=false">{{ t('businessLabels.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="saveSetting">{{ t('businessLabels.save') }}</el-button></template>
  </el-dialog>
</template>
