<script setup lang="ts">
import { getDisplayLocale } from '../../../i18n'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'
import { reactive, ref } from 'vue'

interface RiskCase {
  id: string
  studentName: string
  studentNumber: string
  warningDetail: string
  status: number
  followUpDueDate: string
  reviewDate?: string
  entries: { id: string; occurredAt: string; type: number; recordedByName: string; content: string }[]
}

const { t } = useI18n()
const emit = defineEmits<{ changed: [] }>()
const saving = ref(false)
let detailRequest = 0
const riskDialogVisible = ref(false)
const selectedRiskCase = ref<RiskCase | null>(null)
const riskEntry = reactive({ type: 1, content: '', occurredAt: '' })

async function open(id: string) {
  const request = ++detailRequest
  try {
    const { data } = await http.get<RiskCase>(`/warnings/risk-cases/${id}`)
    if (request !== detailRequest) return
    selectedRiskCase.value = data
    Object.assign(riskEntry, { type: 1, content: '', occurredAt: '' })
    riskDialogVisible.value = true
  } catch (error) {
    if (request === detailRequest) ElMessage.error(apiErrorMessage(error))
  }
}

async function saveRiskCase() {
  const c = selectedRiskCase.value
  if (!c || saving.value) return
  saving.value = true
  try {
    await http.put(`/warnings/risk-cases/${c.id}`, { status: c.status, followUpDueDate: c.followUpDueDate, reviewDate: c.reviewDate || null })
    ElMessage.success(t('warningsPage.taskUpdated'))
    emit('changed')
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}

async function addRiskEntry() {
  const current = selectedRiskCase.value
  if (!current || saving.value) return
  if (!riskEntry.content.trim()) {
    ElMessage.warning(t('warningsPage.contentRequired'))
    return
  }
  saving.value = true
  try {
    await http.post(`/warnings/risk-cases/${current.id}/entries`, {
      type: riskEntry.type, content: riskEntry.content, occurredAt: riskEntry.occurredAt || null,
    })
    emit('changed')
    ElMessage.success(t('warningsPage.entrySaved'))
    if (current !== selectedRiskCase.value) return
    Object.assign(riskEntry, { type: 1, content: '', occurredAt: '' })
    const { data } = await http.get<RiskCase>(`/warnings/risk-cases/${current.id}`)
    current.entries = data.entries
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}

defineExpose({ open })
</script>

<template>
  <el-dialog v-model="riskDialogVisible" :title="t('warningsPage.riskDialog')" width="680px" destroy-on-close>
    <template v-if="selectedRiskCase">
      <p class="risk-warning"><b>{{ selectedRiskCase.studentName }}</b>（{{ selectedRiskCase.studentNumber }}） · {{ selectedRiskCase.warningDetail }}</p>
      <el-form label-width="90px" :disabled="saving" class="risk-form">
        <el-form-item :label="t('warningsPage.followUpStatus')"><el-select v-model="selectedRiskCase.status"><el-option :value="1" :label="t('warningsPage.pendingFollowUp')"/><el-option :value="2" :label="t('warningsPage.inProgress')"/><el-option :value="3" :label="t('warningsPage.pendingReview')"/><el-option :value="4" :label="t('warningsPage.closed')"/></el-select></el-form-item>
        <el-form-item :label="t('warningsPage.followUpDue')"><el-date-picker v-model="selectedRiskCase.followUpDueDate" type="date" value-format="YYYY-MM-DD" /></el-form-item>
        <el-form-item :label="t('warningsPage.reviewDate')"><el-date-picker v-model="selectedRiskCase.reviewDate" type="date" clearable value-format="YYYY-MM-DD" /></el-form-item>
        <el-form-item><el-button type="primary" @click="saveRiskCase">{{ t('warningsPage.saveTask') }}</el-button></el-form-item>
      </el-form>
      <el-divider>{{ t('warningsPage.addEntry') }}</el-divider>
      <el-form label-width="90px" :disabled="saving">
        <el-form-item :label="t('warningsPage.entryType')"><el-radio-group v-model="riskEntry.type"><el-radio :value="1">{{ t('warningsPage.interview') }}</el-radio><el-radio :value="2">{{ t('warningsPage.support') }}</el-radio><el-radio :value="3">{{ t('warningsPage.reviewEntry') }}</el-radio></el-radio-group></el-form-item>
        <el-form-item :label="t('warningsPage.occurredAt')"><el-date-picker v-model="riskEntry.occurredAt" type="datetime" clearable value-format="YYYY-MM-DDTHH:mm:ss" /></el-form-item>
        <el-form-item :label="t('warningsPage.content')"><el-input v-model="riskEntry.content" type="textarea" maxlength="2000" show-word-limit :rows="4" :placeholder="t('warningsPage.entryPlaceholder')" /></el-form-item>
        <el-form-item><el-button type="primary" @click="addRiskEntry">{{ t('businessLabels.saveRecords') }}</el-button></el-form-item>
      </el-form>
      <el-divider>{{ t('warningsPage.history') }}</el-divider><el-timeline><el-timeline-item v-for="entry in selectedRiskCase.entries" :key="entry.id" :timestamp="new Date(entry.occurredAt).toLocaleString(getDisplayLocale())"><b>{{ ['',t('warningsPage.interview'),t('warningsPage.support'),t('warningsPage.reviewEntry')][entry.type] }}</b> · {{ entry.recordedByName }}<p>{{ entry.content }}</p></el-timeline-item></el-timeline>
    </template>
  </el-dialog>
</template>

<style scoped>
.risk-warning { background:#fff7e6; padding:10px 12px; border-radius:var(--radius-xs); }
.risk-form { max-width:420px; }
</style>
