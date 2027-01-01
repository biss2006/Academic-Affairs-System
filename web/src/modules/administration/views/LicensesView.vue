<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../../../api/http'

const { t, locale } = useI18n()
interface LicenseStatus { machineCode: string; isLicensed: boolean; expiresAt: string | null; type: string | null; isExpired: boolean; maintenanceOrganization: string | null }
const status = ref<LicenseStatus | null>(null)
const code = ref('')
const maintenanceOrganization = ref('')
const years = ref(1)
const isAnnual = ref(true)
const loading = ref(false)
async function load() {
  const { data } = await http.get<LicenseStatus>('/licenses/status')
  status.value = data
}
async function copyMachineCode() {
  try { await navigator.clipboard.writeText(status.value?.machineCode ?? ''); ElMessage.success(t('licenses.machineCodeCopied')) }
  catch { ElMessage.info(t('licenses.copyMachineCodeManually')) }
}
async function activate() {
  loading.value = true
  try {
    await http.post('/licenses/activate', { code: code.value.trim() })
    code.value = ''
    await load()
    ElMessage.success(t('licenses.activated'))
  } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { loading.value = false }
}
async function onlineActivate() {
  loading.value = true
  try {
    const { data } = await http.post<LicenseStatus | { status: LicenseStatus; activationCode: string }>('/licenses/online-activate', {
      maintenanceOrganization: maintenanceOrganization.value.trim(), years: years.value, isAnnual: isAnnual.value,
    })
    if ('status' in data) {
      status.value = data.status
      code.value = data.activationCode
    } else {
      status.value = data
      code.value = ''
    }
    ElMessage.success(t('licenses.onlineActivated'))
  } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { loading.value = false }
}
onMounted(() => load().catch(error => ElMessage.error(apiErrorMessage(error))))
</script>

<template>
  <section class="license-page">
    <header class="page-heading"><div><h1>{{ t('licenses.title') }}</h1></div></header>
    <el-card>
      <h2>{{ t('licenses.current') }}</h2>
      <p v-if="status?.isLicensed">{{ t('licenses.statusWithExpiry', { status: t(status.isExpired ? 'licenses.expired' : 'licenses.valid'), expiry: new Date(status.expiresAt!).toLocaleString(locale) }) }}</p>
      <p v-else>{{ t('licenses.unlicensed') }}</p>
      <p v-if="status?.maintenanceOrganization">{{ t('licenses.purchasedFrom') }} <strong>{{ status.maintenanceOrganization }}</strong></p>
    </el-card>
    <el-card>
      <h2>{{ t('licenses.onlineActivation') }}</h2>
      <p>{{ t('licenses.onlineActivationHint') }}</p>
      <el-input v-model="maintenanceOrganization" maxlength="200" show-word-limit :placeholder="t('licenses.maintenanceOrganization')" />
      <div class="online-options">
        <el-switch v-model="isAnnual" :active-text="t('licenses.annual')" :inactive-text="t('licenses.customDuration')" />
        <el-input-number v-if="!isAnnual" v-model="years" :min="1" :max="30" />
      </div>
      <el-button type="primary" :loading="loading" :disabled="!maintenanceOrganization.trim()" @click="onlineActivate">{{ t('licenses.requestAndActivate') }}</el-button>
    </el-card>
    <el-card>
      <h2>{{ t('licenses.machineCode') }}</h2>
      <p>{{ t('licenses.machineCodeHint') }}</p>
      <code class="machine-code">{{ status?.machineCode ?? t('licenses.loading') }}</code>
      <el-button :disabled="!status?.machineCode" @click="copyMachineCode">{{ t('licenses.copyMachineCode') }}</el-button>
    </el-card>
    <el-card>
      <h2>{{ t('licenses.activate') }}</h2>
      <p>{{ t('licenses.activationHint') }}</p>
      <el-input v-model="code" type="textarea" :rows="4" placeholder="J1.…" />
      <el-button type="primary" :loading="loading" :disabled="!code.trim()" @click="activate">{{ t('licenses.validateAndActivate') }}</el-button>
    </el-card>
  </section>
</template>

<style scoped>
.license-page { display: grid; gap: 18px; max-width: 900px; }
h1, h2 { margin-top: 0; }
.el-button { margin-top: 12px; }
.machine-code { display: inline-block; margin-right: 14px; padding: 10px 12px; border-radius: var(--radius-control); background: #f2f5f7; font-size: 17px; letter-spacing: 1px; }
.online-options { display: flex; align-items: center; gap: 16px; margin-top: 12px; }
</style>
