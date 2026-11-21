<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import { refreshBranding } from '../config/branding'

const form = reactive({ brandName: '', institutionName: '', productName: '', shortName: '', tagline: '', description: '', issuingOffice: '', documentNumberPrefix: '', gradeAppealWindowDays: 14 })
const loading = ref(false)
const saving = ref(false)
async function load() {
  loading.value = true
  try { const { data } = await http.get('/business-settings'); Object.assign(form, data) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { loading.value = false }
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
  <section v-loading="loading" class="settings-page">
    <h1>业务设置</h1>
    <p>设置学校品牌、成绩异议期限和证明签发信息。修改期限后，新的申请按当前期限判断；已签发证明保留原有信息。</p>
    <el-form label-position="top" @submit.prevent="save">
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
  </section>
</template>

<style scoped>
.settings-page { max-width: 800px; padding: 24px; }
.settings-page p { color: var(--el-text-color-secondary); line-height: 1.6; }
.settings-page h2 { margin-top: 28px; font-size: 18px; }
</style>
