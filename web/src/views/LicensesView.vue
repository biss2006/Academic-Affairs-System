<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'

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
  try { await navigator.clipboard.writeText(status.value?.machineCode ?? ''); ElMessage.success('机器码已复制。') }
  catch { ElMessage.info('请手动复制机器码。') }
}
async function activate() {
  loading.value = true
  try {
    await http.post('/licenses/activate', { code: code.value.trim() })
    code.value = ''
    await load()
    ElMessage.success('授权激活成功。')
  } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { loading.value = false }
}
async function onlineActivate() {
  loading.value = true
  try {
    const { data } = await http.post<{ status: LicenseStatus; activationCode: string }>('/licenses/online-activate', {
      maintenanceOrganization: maintenanceOrganization.value.trim(), years: years.value, isAnnual: isAnnual.value,
    })
    status.value = data.status
    code.value = data.activationCode
    ElMessage.success('在线授权成功，激活码已显示并保存。')
  } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { loading.value = false }
}
onMounted(() => load().catch(error => ElMessage.error(apiErrorMessage(error))))
</script>

<template>
  <section class="license-page">
    <header class="page-heading"><div><h1>系统授权</h1></div></header>
    <el-card>
      <h2>当前授权</h2>
      <p v-if="status?.isLicensed">{{ status.isExpired ? '已过期' : '有效' }} · 到期时间：{{ new Date(status.expiresAt!).toLocaleString() }}</p>
      <p v-else>尚未激活有效授权</p>
      <p v-if="status?.maintenanceOrganization">购买的维护机构：<strong>{{ status.maintenanceOrganization }}</strong></p>
    </el-card>
    <el-card>
      <h2>在线激活</h2>
      <p>填写购买时对应的维护机构，系统将向已配置的在线授权服务申请并保存激活码。</p>
      <el-input v-model="maintenanceOrganization" maxlength="200" show-word-limit placeholder="维护机构名称" />
      <div class="online-options">
        <el-switch v-model="isAnnual" active-text="年度授权" inactive-text="自定义年限" />
        <el-input-number v-if="!isAnnual" v-model="years" :min="1" :max="30" />
      </div>
      <el-button type="primary" :loading="loading" :disabled="!maintenanceOrganization.trim()" @click="onlineActivate">在线申请并激活</el-button>
    </el-card>
    <el-card>
      <h2>本机机器码</h2>
      <p>将此机器码提供给授权服务以获取对应的激活码。</p>
      <code class="machine-code">{{ status?.machineCode ?? '读取中…' }}</code>
      <el-button :disabled="!status?.machineCode" @click="copyMachineCode">复制机器码</el-button>
    </el-card>
    <el-card>
      <h2>激活授权</h2>
      <p>粘贴由本地授权工具或在线授权服务生成的激活码。激活码会绑定当前机器。</p>
      <el-input v-model="code" type="textarea" :rows="4" placeholder="J1.…" />
      <el-button type="primary" :loading="loading" :disabled="!code.trim()" @click="activate">验证并激活</el-button>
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
