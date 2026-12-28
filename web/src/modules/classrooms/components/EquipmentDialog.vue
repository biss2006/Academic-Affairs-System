<script setup lang="ts">
import { ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'

defineProps<{ classrooms: { id: string; buildingName: string; name: string }[] }>()
const equipmentVisible = defineModel<boolean>({ required: true })
const { t } = useI18n()
const saving = ref(false)
const equipmentRows = ref<{ name: string; isAvailable: boolean }[]>([])
const equipmentClassroomId = ref('')
const equipmentForm = ref({ name: '', category: 1, notes: '' })
let requestId = 0

async function loadEquipment() {
  const request = ++requestId
  equipmentRows.value = []
  if (!equipmentClassroomId.value) return
  try {
    const { data } = await http.get(`/classroom-repairs/classrooms/${equipmentClassroomId.value}/equipment`)
    if (request === requestId) equipmentRows.value = data
  } catch (error) {
    if (request === requestId) ElMessage.error(apiErrorMessage(error))
  }
}

async function addEquipment() {
  if (saving.value || !equipmentClassroomId.value) return
  if (!equipmentForm.value.name.trim()) {
    ElMessage.warning(t('repairManagement.messages.equipmentRequired'))
    return
  }
  saving.value = true
  try {
    await http.post(`/classroom-repairs/classrooms/${equipmentClassroomId.value}/equipment`, equipmentForm.value)
    equipmentForm.value = { name: '', category: 1, notes: '' }
    await loadEquipment()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <el-dialog v-model="equipmentVisible" :title="t('repairManagement.equipmentTitle')" width="620px">
      <el-select v-model="equipmentClassroomId" :disabled="saving" filterable :placeholder="t('repairManagement.selectClassroom')" style="width:100%" @change="loadEquipment">
      <el-option v-for="room in classrooms" :key="room.id" :label="`${room.buildingName} · ${room.name}`" :value="room.id" /></el-select>
      <template v-if="equipmentClassroomId">
      <el-table :data="equipmentRows" size="small" class="equipment-table">
      <el-table-column prop="name" :label="t('repairManagement.equipment')"/>
      <el-table-column :label="t('repairManagement.availability')" width="100">
      <template #default="{ row }">
      <el-tag :type="row.isAvailable ? 'success' : 'danger'">{{ row.isAvailable ? t('repairManagement.available') : t('repairManagement.unavailable') }}</el-tag></template></el-table-column>
      <el-table-column prop="notes" :label="t('repairManagement.notes')"/></el-table>
      <div class="equipment-add">
      <el-input :disabled="saving" v-model="equipmentForm.name" :placeholder="t('repairManagement.equipmentPlaceholder')"/>
      <el-select :disabled="saving" v-model="equipmentForm.category">
      <el-option :label="t('repairManagement.categories.multimedia')" :value="1"/>
      <el-option :label="t('repairManagement.categories.furniture')" :value="2"/>
      <el-option :label="t('repairManagement.categories.utilities')" :value="3"/>
      <el-option :label="t('repairManagement.categories.hvac')" :value="4"/>
      <el-option :label="t('repairManagement.categories.other')" :value="5"/></el-select>
      <el-button type="primary" :loading="saving" @click="addEquipment">{{ t('repairManagement.add') }}</el-button></div></template>
  </el-dialog>
</template>

<style scoped>
.equipment-table { margin:16px 0; }.equipment-add { display:grid; grid-template-columns:1fr 110px auto; gap:10px; }
@media(max-width:600px){.equipment-add{grid-template-columns:1fr}}
</style>
