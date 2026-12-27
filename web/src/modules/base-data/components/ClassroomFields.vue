<script setup lang="ts">
import { useI18n } from 'vue-i18n'

defineProps<{
  buildings: { id: string; campusName: string; name: string }[]
  venueNatureOptions: { label: string; value: number }[]
}>()
const buildingId = defineModel<string>('buildingId')
const capacity = defineModel<number>('capacity')
const floor = defineModel<number>('floor')
const roomType = defineModel<string>('roomType')
const equipment = defineModel<string>('equipment')
const teachingVenueNatures = defineModel<number[]>('teachingVenueNatures', { required: true })
const { t } = useI18n()
</script>

<template>
  <el-form-item :label="t('baseData.parentBuilding')" required>
    <el-select v-model="buildingId">
      <el-option v-for="item in buildings" :key="item.id" :label="`${item.campusName} · ${item.name}`" :value="item.id" />
    </el-select>
  </el-form-item>
  <div class="form-grid">
    <el-form-item :label="t('businessLabels.capacity')"><el-input-number v-model="capacity" :min="1" :max="1000" /></el-form-item>
    <el-form-item :label="t('baseData.locatedFloor')"><el-input-number v-model="floor" :min="1" :max="99" /></el-form-item>
    <el-form-item :label="t('baseData.roomType')"><el-input v-model="roomType" /></el-form-item>
  </div>
  <el-form-item :label="t('baseData.teachingVenueNature')" required>
    <el-checkbox-group v-model="teachingVenueNatures">
      <el-checkbox v-for="item in venueNatureOptions" :key="item.value" :value="item.value">{{ item.label }}</el-checkbox>
    </el-checkbox-group>
  </el-form-item>
  <el-form-item :label="t('baseData.equipment')"><el-input v-model="equipment" /></el-form-item>
</template>
