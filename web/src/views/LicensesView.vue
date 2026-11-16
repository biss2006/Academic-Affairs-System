<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'

interface LicenseStatus { machineCode: string; isLicensed: boolean; expiresAt: string | null; type: string | null; isExpired: boolean }
const status = ref<LicenseStatus | null>(null)
const code = ref('')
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
onMounted(() => load().catch(error => ElMessage.error(apiErrorMessage(error))))
</script>

<template>
  <section class="license-page">
    <h1>系统授权</h1>
    <el-card>
      <h2>当前授权</h2>
      <p v-if="status?.isLicensed">{{ status.isExpired ? '已过期' : '有效' }} · 到期时间：{{ new Date(status.expiresAt!).toLocaleString() }}</p>
      <p v-else>尚未激活有效授权</p>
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
</style>
