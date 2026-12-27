<script setup lang="ts">
import { ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { Bell } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../../../api/http'
import { defaultAcademicTermId, type AcademicTermLike } from '../../../utils/academicTerms'

interface Reminder {
  academicTermId: string
  sendAt: string
  processedAt: string | null
  notificationCount: number
}

const props = defineProps<{ batchId: string; batchName: string }>()
const { t } = useI18n()
const visible = ref(false)
const busy = ref(false)
const reminder = ref<Reminder | null>(null)
const terms = ref<AcademicTermLike[]>([])
const academicTermId = ref('')
const sendAt = ref('')
const requestPath = () => `/graduation-audits/batches/${props.batchId}/retake-grade-reminder`

function beijingDateInput(value: string) {
  return new Date(Date.parse(value) + 8 * 60 * 60 * 1000).toISOString().slice(0, 16)
}

async function open() {
  busy.value = true
  try {
    const [settings, termResponse] = await Promise.all([
      http.get<Reminder>(requestPath()),
      http.get<AcademicTermLike[]>('/base-data/terms'),
    ])
    reminder.value = settings.data || null
    terms.value = termResponse.data.filter(term => !term.isArchived || term.id === reminder.value?.academicTermId)
    academicTermId.value = reminder.value?.academicTermId ?? defaultAcademicTermId(terms.value) ?? ''
    sendAt.value = reminder.value ? beijingDateInput(reminder.value.sendAt) : ''
    visible.value = true
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    busy.value = false
  }
}

async function save() {
  if (!academicTermId.value || !sendAt.value) return
  busy.value = true
  try {
    await http.put(requestPath(), {
      academicTermId: academicTermId.value,
      sendAt: `${sendAt.value}:00+08:00`,
    })
    visible.value = false
    ElMessage.success(t('graduationRetakeReminder.saved'))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    busy.value = false
  }
}

async function cancelReminder() {
  busy.value = true
  try {
    await http.delete(requestPath())
    visible.value = false
    ElMessage.success(t('graduationRetakeReminder.cancelled'))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <el-button :icon="Bell" :loading="busy && !visible" @click="open">
    {{ t('graduationRetakeReminder.title') }}
  </el-button>
  <el-dialog v-model="visible" :title="t('graduationRetakeReminder.title')" width="min(520px, 94vw)">
    <p><strong>{{ batchName }}</strong></p>
    <p>{{ t('graduationRetakeReminder.description') }}</p>
    <el-alert
      v-if="reminder?.processedAt"
      :title="t('graduationRetakeReminder.processed', {
        date: beijingDateInput(reminder.processedAt).replace('T', ' '),
        count: reminder.notificationCount,
      })"
      type="success"
      :closable="false"
      show-icon
    />
    <el-form label-position="top" :disabled="busy || Boolean(reminder?.processedAt)">
      <el-form-item :label="t('graduationRetakeReminder.term')" required>
        <el-select v-model="academicTermId" filterable>
          <el-option v-for="term in terms" :key="term.id" :label="term.name" :value="term.id" :disabled="term.isArchived" />
        </el-select>
      </el-form-item>
      <el-form-item :label="t('graduationRetakeReminder.sendAt')" required>
        <el-date-picker v-model="sendAt" type="datetime" format="YYYY-MM-DD HH:mm" value-format="YYYY-MM-DDTHH:mm" />
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button :disabled="busy" @click="visible = false">{{ t('businessLabels.close') }}</el-button>
      <template v-if="!reminder?.processedAt">
        <el-button v-if="reminder" :disabled="busy" type="danger" plain @click="cancelReminder">
          {{ t('graduationRetakeReminder.cancelSchedule') }}
        </el-button>
        <el-button :loading="busy" :disabled="!academicTermId || !sendAt" type="primary" @click="save">
          {{ t('businessLabels.save') }}
        </el-button>
      </template>
    </template>
  </el-dialog>
</template>
