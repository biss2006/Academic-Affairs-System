<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { ElMessage } from 'element-plus'
import http from '../api/http'

const route = useRoute()
const classroomId = computed(() => String(route.params.classroomId))
const loading = ref(true)
const submitting = ref(false)
const classroom = ref<any>()
const equipment = ref<any[]>([])
const form = ref({ classroomEquipmentId: '', category: 1, faultItem: '', description: '', reporterName: '', reporterContact: '' })

async function load() {
  loading.value = true
  try {
    const { data } = await http.get(`/classroom-repairs/report/${classroomId.value}`)
    classroom.value = data.classroom
    equipment.value = data.equipment
  } catch (_) { ElMessage.error('未找到该教室，请核对二维码。') } finally { loading.value = false }
}

async function submit() {
  if (!form.value.faultItem || !form.value.description || !form.value.reporterName || !form.value.reporterContact) {
    ElMessage.warning('请完整填写故障现象和联系方式。')
    return
  }
  submitting.value = true
  try {
    await http.post(`/classroom-repairs/report/${classroomId.value}`, {
      ...form.value,
      classroomEquipmentId: form.value.classroomEquipmentId || null,
    })
    ElMessage.success('报修已提交，维修部门将尽快处理。')
    form.value = { classroomEquipmentId: '', category: 1, faultItem: '', description: '', reporterName: '', reporterContact: '' }
    await load()
  } finally { submitting.value = false }
}

onMounted(load)
</script>

<template>
  <main class="repair-report" v-loading="loading">
    <section v-if="classroom" class="report-card">
      <p class="eyebrow">教室服务 · 扫码报修</p>
      <h1>{{ classroom.buildingName }} · {{ classroom.name }}</h1>
      <p class="subtle">{{ classroom.code }}。提交后将生成维修工单，并提醒受影响的后续授课教师办理调换教室。</p>
      <el-form label-position="top" @submit.prevent="submit">
        <el-form-item label="故障设施">
          <el-select v-model="form.classroomEquipmentId" clearable placeholder="选择具体设备；基础设施可不选">
            <el-option v-for="item in equipment" :key="item.id" :label="`${item.name}${item.isAvailable ? '' : '（不可用）'}`" :value="item.id" />
          </el-select>
        </el-form-item>
        <el-form-item label="故障类型">
          <el-select v-model="form.category">
            <el-option label="多媒体（投影仪、幕布、电子白板等）" :value="1" />
            <el-option label="课桌椅" :value="2" />
            <el-option label="水、电、暖等基础设施" :value="3" />
            <el-option label="空调与通风" :value="4" />
            <el-option label="其他" :value="5" />
          </el-select>
        </el-form-item>
        <el-form-item label="故障项目"><el-input v-model="form.faultItem" maxlength="80" placeholder="例如：投影仪无法开机、第三排座椅损坏" /></el-form-item>
        <el-form-item label="详细说明"><el-input v-model="form.description" type="textarea" :rows="4" maxlength="2000" show-word-limit placeholder="请说明故障表现、位置、发生时间和可能影响，便于针对性维修。" /></el-form-item>
        <div class="contact-row">
          <el-form-item label="报修人"><el-input v-model="form.reporterName" maxlength="50" /></el-form-item>
          <el-form-item label="联系方式"><el-input v-model="form.reporterContact" maxlength="100" /></el-form-item>
        </div>
        <el-button type="primary" native-type="submit" :loading="submitting">提交报修</el-button>
      </el-form>
    </section>
  </main>
</template>

<style scoped>
.repair-report { min-height: 100vh; display: grid; place-items: start center; padding: 8vh 20px; background: linear-gradient(145deg, #edf5ff, #f7fafc); }
.report-card { width: min(680px, 100%); padding: 34px; border-radius: 22px; background: #fff; box-shadow: 0 18px 55px rgb(31 67 117 / 12%); }
.eyebrow { margin: 0; color: #2770c8; font-weight: 700; letter-spacing: .08em; font-size: 13px; }
h1 { margin: 10px 0; font-size: clamp(24px, 5vw, 34px); color: #17355d; }.subtle { line-height: 1.7; color: #66788e; margin-bottom: 24px; }
.contact-row { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; } .contact-row :deep(.el-form-item) { margin-bottom: 18px; }
@media (max-width: 520px) { .report-card { padding: 24px 18px; border-radius: 16px; }.contact-row { grid-template-columns: 1fr; gap: 0; } }
</style>
