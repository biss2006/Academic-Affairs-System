<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'

interface AuditResult {
  id: string
  name: string
  studentNumber: string
  majorName: string
  earnedCredits: number
  requiredCredits: number
  calculatedConclusion: string
  conclusion: string
  reviewComment?: string
}

const { t } = useI18n()
const emit = defineEmits<{ saved: [] }>()
const saving = ref(false)
const decisionDialog = ref(false)
const decisionTarget = ref<AuditResult | null>(null)
const decisionForm = reactive({ conclusion: 'Ineligible', comment: '' })
const conclusionLabel = (value: string) => t(`graduationAudits.conclusions.${value}`)
function openDecision(row: AuditResult) {
  decisionTarget.value = row
  decisionForm.conclusion = row.conclusion
  decisionForm.comment = row.reviewComment ?? ''
  decisionDialog.value = true
}
async function saveDecision() {
  if (!decisionTarget.value || saving.value) return
  if (decisionForm.comment.trim().length < 5) {
    ElMessage.warning(t('graduationAudits.messages.commentRequired'))
    return
  }
  saving.value = true
  try {
    await http.put(`/graduation-audits/results/${decisionTarget.value.id}`, decisionForm)
    decisionDialog.value = false
    ElMessage.success(t('graduationAudits.messages.reviewSaved'))
    emit('saved')
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}
defineExpose({ openDecision })
</script>

<template>
  <el-dialog v-model="decisionDialog" :title="t('graduationAudits.reviewTitle')" width="620px">
    <div v-if="decisionTarget" class="review-target">
      <span>{{ decisionTarget.studentNumber }}</span><b>{{ decisionTarget.name }} · {{ decisionTarget.majorName }}</b>
      <p>{{ t('graduationAudits.ruleConclusion', { conclusion: conclusionLabel(decisionTarget.calculatedConclusion), earned: decisionTarget.earnedCredits, required: decisionTarget.requiredCredits }) }}</p>
    </div>
    <el-form label-position="top">
      <el-form-item :label="t('graduationAudits.reviewConclusion')">
        <el-radio-group v-model="decisionForm.conclusion">
          <el-radio-button value="Eligible">{{ conclusionLabel('Eligible') }}</el-radio-button>
          <el-radio-button value="Ineligible">{{ conclusionLabel('Ineligible') }}</el-radio-button>
        </el-radio-group>
      </el-form-item>
      <el-form-item :label="t('graduationAudits.reviewComment')"><el-input v-model="decisionForm.comment" type="textarea" :rows="4" maxlength="500" show-word-limit /></el-form-item>
    </el-form>
    <template #footer><el-button @click="decisionDialog = false">{{ t('graduationAudits.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="saveDecision">{{ t('graduationAudits.saveReview') }}</el-button></template>
  </el-dialog>
</template>
