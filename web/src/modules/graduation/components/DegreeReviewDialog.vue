<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { useResultReview, type ReviewTarget } from '../composables/useResultReview'

interface DegreeResult extends ReviewTarget {
  averageGradePoint: number
}

const { t } = useI18n()
const emit = defineEmits<{ saved: [] }>()
const { dialog, target, form, saving, open, save } =
  useResultReview<DegreeResult>('degree-awards', () => emit('saved'))
const conclusionLabel = (value: string) => t(`degreeAwards.conclusions.${value}`)
defineExpose({ open })
</script>

<template>
  <el-dialog v-model="dialog" :title="t('degreeAwards.reviewTitle')" width="620px">
    <div v-if="target" class="review-target">
      <span>{{ target.studentNumber }}</span><b>{{ t('degreeAwards.reviewStudent', { name: target.name, gpa: target.averageGradePoint }) }}</b>
      <p>{{ t('degreeAwards.ruleConclusion', { conclusion: conclusionLabel(target.calculatedConclusion) }) }}</p>
    </div>
    <el-form label-position="top">
      <el-form-item :label="t('degreeAwards.reviewConclusion')">
        <el-radio-group v-model="form.conclusion">
          <el-radio-button value="Granted">{{ conclusionLabel('Granted') }}</el-radio-button>
          <el-radio-button value="NotGranted">{{ conclusionLabel('NotGranted') }}</el-radio-button>
        </el-radio-group>
      </el-form-item>
      <el-form-item :label="t('degreeAwards.reviewComment')"><el-input v-model="form.comment" type="textarea" :rows="4" maxlength="500" show-word-limit /></el-form-item>
    </el-form>
    <template #footer><el-button @click="dialog = false">{{ t('degreeAwards.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="save">{{ t('degreeAwards.saveReview') }}</el-button></template>
  </el-dialog>
</template>
