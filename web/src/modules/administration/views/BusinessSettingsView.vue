<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { onMounted, reactive, ref } from 'vue'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../../../api/http'
import { refreshBranding } from '../../../config/branding'
import FilePreviewSettings from '../../../components/FilePreviewSettings.vue'

const { t } = useI18n()
const form = reactive({ brandName: '', institutionName: '', productName: '', shortName: '', tagline: '', description: '', issuingOffice: '', documentNumberPrefix: '', gradeAppealWindowDays: 14 })
const loading = ref(false)
const saving = ref(false)
const notification = reactive({ emailEnabled: false, emailFromAddress: '', emailFromName: '', maxAttempts: 5 })
const savingNotification = ref(false)
const timeliness = reactive({ enabled: false })
const savingTimeliness = ref(false)
async function load() {
  loading.value = true
  try {
    const [businessResponse, notificationResponse, timelinessResponse] = await Promise.all([http.get('/business-settings'), http.get('/notification-settings'), http.get('/business-settings/approval-timeliness')])
    Object.assign(form, businessResponse.data)
    Object.assign(notification, notificationResponse.data)
    Object.assign(timeliness, timelinessResponse.data)
  }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { loading.value = false }
}
async function saveTimeliness() {
  savingTimeliness.value = true
  try { await http.put('/business-settings/approval-timeliness', timeliness); ElMessage.success(t('businessSettings.approvalSaved')) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { savingTimeliness.value = false }
}
async function saveNotification() {
  savingNotification.value = true
  try { await http.put('/notification-settings', notification); ElMessage.success(t('businessSettings.notificationsSaved')) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { savingNotification.value = false }
}
async function save() {
  saving.value = true
  try { await http.put('/business-settings', form); ElMessage.success(t('businessSettings.saved')); void refreshBranding().catch(() => {}) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { saving.value = false }
}
onMounted(load)
</script>

<template>
  <section v-loading="loading" class="settings-page page-stack">
    <header class="page-heading"><div><h1>{{ t('businessSettings.title') }}</h1><p>{{ t('businessSettings.description') }}</p></div></header>
    <el-form class="settings-form surface-card" label-position="top" @submit.prevent="save">
      <h2>{{ t('businessSettings.branding') }}</h2>
      <el-form-item :label="t('businessSettings.brandName')"><el-input v-model="form.brandName" maxlength="100" /></el-form-item>
      <el-form-item :label="t('businessSettings.institutionName')"><el-input v-model="form.institutionName" maxlength="100" /></el-form-item>
      <el-form-item :label="t('businessSettings.productName')"><el-input v-model="form.productName" maxlength="200" /></el-form-item>
      <el-form-item :label="t('businessSettings.shortName')"><el-input v-model="form.shortName" maxlength="100" /></el-form-item>
      <el-form-item :label="t('businessSettings.tagline')"><el-input v-model="form.tagline" maxlength="200" /></el-form-item>
      <el-form-item :label="t('businessSettings.about')"><el-input v-model="form.description" type="textarea" maxlength="500" /></el-form-item>
      <h2>{{ t('businessSettings.gradeAppeals') }}</h2>
      <el-form-item :label="t('businessSettings.gradeAppealWindow')"><el-input-number v-model="form.gradeAppealWindowDays" :min="1" :max="180" /></el-form-item>
      <h2>{{ t('businessSettings.documentIssuance') }}</h2>
      <el-form-item :label="t('businessSettings.issuingOffice')"><el-input v-model="form.issuingOffice" maxlength="100" /></el-form-item>
      <el-form-item :label="t('businessSettings.documentNumberPrefix')"><el-input v-model="form.documentNumberPrefix" maxlength="32" /></el-form-item>
      <el-button type="primary" native-type="submit" :loading="saving">{{ t('businessSettings.save') }}</el-button>
    </el-form>
    <FilePreviewSettings />
    <el-form class="settings-form surface-card" label-position="top" @submit.prevent="saveTimeliness">
      <h2>{{ t('businessSettings.approvalTimeliness') }}</h2>
      <p>{{ t('businessSettings.approvalTimelinessHint') }}</p>
      <el-form-item :label="t('businessSettings.approvalTimelinessEnabled')"><el-switch v-model="timeliness.enabled" /></el-form-item>
      <el-button type="primary" native-type="submit" :loading="savingTimeliness">{{ t('businessSettings.saveApproval') }}</el-button>
    </el-form>
    <el-form class="settings-form surface-card" label-position="top" @submit.prevent="saveNotification">
      <h2>{{ t('businessSettings.emailNotifications') }}</h2>
      <p>{{ t('businessSettings.emailNotificationsHint') }}</p>
      <el-form-item :label="t('businessSettings.emailEnabled')"><el-switch v-model="notification.emailEnabled" /></el-form-item>
      <el-form-item :label="t('businessSettings.emailFromAddress')"><el-input v-model="notification.emailFromAddress" maxlength="320" /></el-form-item>
      <el-form-item :label="t('businessSettings.emailFromName')"><el-input v-model="notification.emailFromName" maxlength="100" /></el-form-item>
      <el-form-item :label="t('businessSettings.maxDeliveryAttempts')"><el-input-number v-model="notification.maxAttempts" :min="1" :max="20" /></el-form-item>
      <el-button type="primary" native-type="submit" :loading="savingNotification">{{ t('businessSettings.saveNotifications') }}</el-button>
    </el-form>
  </section>
</template>

<style scoped>
.settings-page { max-width: 800px; }
.settings-form { padding: 20px; }
.settings-page p { color: var(--el-text-color-secondary); line-height: 1.6; }
.settings-page h2 { margin-top: 28px; font-size: 18px; }
.settings-form h2:first-child { margin-top: 0; }
</style>
