<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import { refreshBranding } from '../config/branding'
import FilePreviewSettings from '../components/FilePreviewSettings.vue'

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
  try { await http.put('/business-settings/approval-timeliness', timeliness); ElMessage.success('审批时限设置已保存') }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { savingTimeliness.value = false }
}
async function saveNotification() {
  savingNotification.value = true
  try { await http.put('/notification-settings', notification); ElMessage.success('通知设置已保存') }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { savingNotification.value = false }
}
async function save() {
  saving.value = true
  try { await http.put('/business-settings', form); ElMessage.success('设置已保存'); void refreshBranding().catch(() => {}) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { saving.value = false }
}
onMounted(load)
</script>

<template>
  <section v-loading="loading" class="settings-page page-stack">
    <header class="page-heading"><div><h1>业务设置</h1><p>设置学校品牌、成绩异议期限和证明签发信息。修改期限后，新的申请按当前期限判断；已签发证明保留原有信息。</p></div></header>
    <el-form class="settings-form surface-card" label-position="top" @submit.prevent="save">
      <h2>学校与平台</h2>
      <el-form-item label="品牌名称"><el-input v-model="form.brandName" maxlength="100" /></el-form-item>
      <el-form-item label="学校名称"><el-input v-model="form.institutionName" maxlength="100" /></el-form-item>
      <el-form-item label="产品名称"><el-input v-model="form.productName" maxlength="200" /></el-form-item>
      <el-form-item label="简称"><el-input v-model="form.shortName" maxlength="100" /></el-form-item>
      <el-form-item label="标语"><el-input v-model="form.tagline" maxlength="200" /></el-form-item>
      <el-form-item label="介绍"><el-input v-model="form.description" type="textarea" maxlength="500" /></el-form-item>
      <h2>成绩异议</h2>
      <el-form-item label="发布后可提出异议的天数"><el-input-number v-model="form.gradeAppealWindowDays" :min="1" :max="180" /></el-form-item>
      <h2>证明签发</h2>
      <el-form-item label="发证部门"><el-input v-model="form.issuingOffice" maxlength="100" /></el-form-item>
      <el-form-item label="证明编号前缀"><el-input v-model="form.documentNumberPrefix" maxlength="32" /></el-form-item>
      <el-button type="primary" native-type="submit" :loading="saving">保存设置</el-button>
    </el-form>
    <FilePreviewSettings />
    <el-form class="settings-form surface-card" label-position="top" @submit.prevent="saveTimeliness">
      <h2>审批处理时限</h2>
      <p>启用后，待办按时间先后排列并显示目标时限。北京时间 16:00 前提交的事项须当日处理；16:00 起提交的事项次日中午 12:00 前优先处理。周末和校历中已同步的节假日顺延至下一工作日中午 12:00，调休上班日按工作日计算。请在校历中同步相关年份的节假日；未同步时仅按周末判断。多级审批以申请时间为共同目标；部分旧事项缺少提交时间时使用创建或更新时间。</p>
      <el-form-item label="启用审批时限提示"><el-switch v-model="timeliness.enabled" /></el-form-item>
      <el-button type="primary" native-type="submit" :loading="savingTimeliness">保存审批设置</el-button>
    </el-form>
    <el-form class="settings-form surface-card" label-position="top" @submit.prevent="saveNotification">
      <h2>邮件通知</h2>
      <p>SMTP 服务器和凭据由部署环境配置。关闭后，已排队的邮件暂停投递；关闭期间生成的通知不会补发邮件。修改通常在下一次投递扫描时生效。</p>
      <el-form-item label="启用邮件投递"><el-switch v-model="notification.emailEnabled" /></el-form-item>
      <el-form-item label="发件地址"><el-input v-model="notification.emailFromAddress" maxlength="320" /></el-form-item>
      <el-form-item label="发件人名称"><el-input v-model="notification.emailFromName" maxlength="100" /></el-form-item>
      <el-form-item label="最大投递尝试次数（邮件与 Web Push）"><el-input-number v-model="notification.maxAttempts" :min="1" :max="20" /></el-form-item>
      <el-button type="primary" native-type="submit" :loading="savingNotification">保存通知设置</el-button>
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
