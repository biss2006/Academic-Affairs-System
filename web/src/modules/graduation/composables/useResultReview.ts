import { reactive, ref, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'

interface ReviewTarget {
  id: string
  studentNumber: string
  name: string
  conclusion: string
  calculatedConclusion: string
  reviewComment?: string | null
}

export function useResultReview<T extends ReviewTarget>(
  resource: 'graduation-audits' | 'degree-awards',
  saved: () => void,
) {
  const { t } = useI18n()
  const audit = resource === 'graduation-audits'
  const dialog = ref(false)
  const target = shallowRef<T>()
  const form = reactive({ conclusion: '', comment: '' })
  const saving = ref(false)

  function open(row: T) {
    if (saving.value) return
    target.value = row
    form.conclusion = row.conclusion
    form.comment = row.reviewComment ?? ''
    dialog.value = true
  }

  async function save() {
    if (!target.value || saving.value) return
    if (form.comment.trim().length < 5) {
      ElMessage.warning(audit
        ? t('graduationAudits.messages.commentRequired')
        : t('degreeAwards.messages.commentRequired'))
      return
    }
    saving.value = true
    try {
      await http.put(`/${resource}/results/${target.value.id}`, { ...form })
      dialog.value = false
      ElMessage.success(audit
        ? t('graduationAudits.messages.reviewSaved')
        : t('degreeAwards.messages.reviewSaved'))
      saved()
    } catch (error) {
      ElMessage.error(apiErrorMessage(error))
    } finally {
      saving.value = false
    }
  }

  return { dialog, target, form, saving, open, save }
}

export type { ReviewTarget }
