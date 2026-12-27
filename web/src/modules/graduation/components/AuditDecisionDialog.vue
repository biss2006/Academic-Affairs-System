<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { useResultReview, type ReviewTarget } from '../composables/useResultReview'

interface AuditResult extends ReviewTarget {
  majorName: string
  earnedCredits: number
  requiredCredits: number
}

const { t } = useI18n()
const emit = defineEmits<{ saved: [] }>()
const { dialog, target, form, saving, open, save } =
  useResultReview<AuditResult>('graduation-audits', () => emit('saved'))
const conclusionLabel = (value: string) => t(`graduationAudits.conclusions.${value}`)
defineExpose({ open })
</script>

<template>
  <el-dialog v-model="dialog" :title="t('graduationAudits.reviewTitle')" width="620px">
    <div v-if="target" class="review-target">
      <span>{{ target.studentNumber }}</span><b>{{ target.name }} · {{ target.majorName }}</b>
      <p>{{ t('graduationAudits.ruleConclusion', { conclusion: conclusionLabel(target.calculatedConclusion), earned: target.earnedCredits, required: target.requiredCredits }) }}</p>
    </div>
    <el-form label-position="top">
      <el-form-item :label="t('graduationAudits.reviewConclusion')">
        <el-radio-group v-model="form.conclusion">
          <el-radio-button value="Eligible">{{ conclusionLabel('Eligible') }}</el-radio-button>
          <el-radio-button value="Ineligible">{{ conclusionLabel('Ineligible') }}</el-radio-button>
        </el-radio-group>
      </el-form-item>
      <el-form-item :label="t('graduationAudits.reviewComment')"><el-input v-model="form.comment" type="textarea" :rows="4" maxlength="500" show-word-limit /></el-form-item>
    </el-form>
    <template #footer><el-button @click="dialog = false">{{ t('graduationAudits.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="save">{{ t('graduationAudits.saveReview') }}</el-button></template>
  </el-dialog>
</template>
