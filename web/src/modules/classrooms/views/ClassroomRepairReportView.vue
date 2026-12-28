<script setup lang="ts">
import { computed, watch, ref } from 'vue'
import { useRoute } from 'vue-router'
import { ElMessage } from 'element-plus'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'

const route = useRoute()
const { t } = useI18n()
const classroomId = computed(() => String(route.params.classroomId))
const loading = ref(true)
const submitting = ref(false)
const classroom = ref<any>()
const equipment = ref<any[]>([])
const emptyForm = () => ({ classroomEquipmentId: '', category: 1, faultItem: '', description: '', reporterName: '', reporterContact: '' })
const form = ref(emptyForm())

let requestId = 0
async function load() {
  const request = ++requestId
  loading.value = true
  try {
    const { data } = await http.get(`/classroom-repairs/report/${classroomId.value}`)
    if (request !== requestId) return
    classroom.value = data.classroom
    equipment.value = data.equipment
  } catch {
    if (request === requestId) ElMessage.error(t('repairReport.messages.notFound'))
  } finally {
    if (request === requestId) loading.value = false
  }
}

async function submit() {
  if (submitting.value || !classroom.value) return
  const request = requestId
  if (!form.value.faultItem || !form.value.description || !form.value.reporterName || !form.value.reporterContact) {
    ElMessage.warning(t('repairReport.messages.required'))
    return
  }
  submitting.value = true
  try {
    await http.post(`/classroom-repairs/report/${classroomId.value}`, {
      ...form.value,
      classroomEquipmentId: form.value.classroomEquipmentId || null,
    })
    if (request !== requestId) return
    ElMessage.success(t('repairReport.messages.submitted'))
    form.value = emptyForm()
    await load()
  } catch (error) {
    if (request === requestId) ElMessage.error(apiErrorMessage(error))
  } finally {
    submitting.value = false
  }
}

watch(classroomId, () => {
  classroom.value = undefined
  equipment.value = []
  form.value = emptyForm()
  void load()
}, { immediate: true })
</script>

<template>
  <main class="repair-report" v-loading="loading">
    <section v-if="classroom" class="report-card surface-card">
      <p class="eyebrow">{{ t('repairReport.eyebrow') }}</p>
      <h1>{{ classroom.buildingName }} · {{ classroom.name }}</h1>
      <p class="subtle">{{ t('repairReport.description', { code: classroom.code }) }}</p>
      <el-form label-position="top" @submit.prevent="submit">
        <el-form-item :label="t('repairReport.equipment')">
          <el-select v-model="form.classroomEquipmentId" clearable :placeholder="t('repairReport.equipmentPlaceholder')">
            <el-option v-for="item in equipment" :key="item.id" :label="`${item.name}${item.isAvailable ? '' : t('repairReport.unavailable')}`" :value="item.id" />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('repairReport.category')">
          <el-select v-model="form.category">
            <el-option :label="t('repairReport.categories.multimedia')" :value="1" />
            <el-option :label="t('repairReport.categories.furniture')" :value="2" />
            <el-option :label="t('repairReport.categories.utilities')" :value="3" />
            <el-option :label="t('repairReport.categories.hvac')" :value="4" />
            <el-option :label="t('repairReport.categories.other')" :value="5" />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('repairReport.item')"><el-input v-model="form.faultItem" maxlength="80" :placeholder="t('repairReport.itemPlaceholder')" /></el-form-item>
        <el-form-item :label="t('repairReport.details')"><el-input v-model="form.description" type="textarea" :rows="4" maxlength="2000" show-word-limit :placeholder="t('repairReport.detailsPlaceholder')" /></el-form-item>
        <div class="contact-row">
          <el-form-item :label="t('repairReport.reporter')"><el-input v-model="form.reporterName" maxlength="50" /></el-form-item>
          <el-form-item :label="t('repairReport.contact')"><el-input v-model="form.reporterContact" maxlength="100" /></el-form-item>
        </div>
        <el-button type="primary" native-type="submit" :loading="submitting">{{ t('repairReport.submit') }}</el-button>
      </el-form>
    </section>
  </main>
</template>

<style scoped>
.repair-report { min-height: 100vh; display: grid; place-items: start center; padding: 8vh 20px; background: linear-gradient(145deg, #edf5ff, #f7fafc); }
.report-card { width: min(680px, 100%); padding: 34px; }
.eyebrow { margin: 0; color: var(--teal); font-weight: 700; letter-spacing: .08em; font-size: 13px; }
h1 { margin: 10px 0; font-size: clamp(24px, 5vw, 34px); color: var(--ink); }.subtle { line-height: 1.7; color: var(--muted); margin-bottom: 24px; }
.contact-row { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; } .contact-row :deep(.el-form-item) { margin-bottom: 18px; }
@media (max-width: 520px) { .report-card { padding: 24px 18px; border-radius: var(--radius-card); }.contact-row { grid-template-columns: 1fr; gap: 0; } }
</style>
