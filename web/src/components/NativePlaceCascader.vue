<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { loadNativePlaceRows } from '../data/nativePlaceData'

const model = defineModel<string>({ default: '' })
defineProps<{ disabled?: boolean }>()
const { t } = useI18n()

type Place = {
  id: number
  pid: number
  deep: number
  name: string
}

const loading = ref(true)
const loadError = ref('')
const places = ref<Place[]>([])
const placesById = ref(new Map<number, Place>())
const childrenByParent = ref(new Map<number, Place[]>())

const selectedIds = ref<number[]>([])
const syncing = ref(false)
const levelLabels = computed(() => ['province', 'city', 'district', 'town'].map(level => t(`shared.nativePlace.${level}`)))

function optionsFor(level: number) {
  return computed(() => {
    if (level === 0) return childrenByParent.value.get(0) ?? []
    const parentId = selectedIds.value[level - 1]
    return parentId ? (childrenByParent.value.get(parentId) ?? []) : []
  })
}

const provinceOptions = optionsFor(0)
const cityOptions = optionsFor(1)
const districtOptions = optionsFor(2)
const townOptions = optionsFor(3)

function pathFor(place: Place) {
  const path = [place]
  let parent = placesById.value.get(place.pid)
  while (parent) {
    path.unshift(parent)
    parent = placesById.value.get(parent.pid)
  }
  return path
}

function selectedName() {
  return selectedIds.value
    .map((id) => placesById.value.get(id)?.name)
    .filter((name): name is string => Boolean(name))
    .join(' / ')
}

function syncFromModel(value: string) {
  const normalized = value.trim()
  const matched = places.value.find((place) =>
    pathFor(place).map((item) => item.name).join(' / ') === normalized,
  )
  selectedIds.value = matched ? pathFor(matched).map((place) => place.id) : []
}

function changeLevel(level: number, id?: number) {
  selectedIds.value = id ? [...selectedIds.value.slice(0, level), id] : selectedIds.value.slice(0, level)
  if (!syncing.value) {
    model.value = selectedName()
  }
}

watch(model, (value) => {
  if (!syncing.value) {
    syncing.value = true
    syncFromModel(value)
    syncing.value = false
  }
}, { immediate: true })

onMounted(async () => {
  try {
    const rows = await loadNativePlaceRows()
    const loadedPlaces = rows.map(([id, pid, deep, name]) => ({ id, pid, deep, name }))
    const loadedById = new Map<number, Place>(loadedPlaces.map((place) => [place.id, place]))
    const loadedChildren = new Map<number, Place[]>()
    for (const place of loadedPlaces) {
      const children = loadedChildren.get(place.pid) ?? []
      children.push(place)
      loadedChildren.set(place.pid, children)
    }
    for (const children of loadedChildren.values()) {
      children.sort((left, right) => left.name.localeCompare(right.name, 'zh-CN'))
    }
    places.value = loadedPlaces
    placesById.value = loadedById
    childrenByParent.value = loadedChildren
    syncFromModel(model.value)
  } catch {
    loadError.value = t('shared.nativePlace.loadFailed')
  } finally {
    loading.value = false
  }
})
</script>

<template>
  <div class="native-place-cascader">
    <el-select :model-value="selectedIds[0]" :placeholder="levelLabels[0]" filterable clearable :loading="loading" :no-data-text="loadError || t('shared.noData')" :disabled="disabled || loading" @update:model-value="(value) => changeLevel(0, value)">
      <el-option v-for="option in provinceOptions" :key="option.id" :label="option.name" :value="option.id" />
    </el-select>
    <el-select :model-value="selectedIds[1]" :placeholder="levelLabels[1]" filterable clearable :disabled="disabled || !selectedIds[0]" @update:model-value="(value) => changeLevel(1, value)">
      <el-option v-for="option in cityOptions" :key="option.id" :label="option.name" :value="option.id" />
    </el-select>
    <el-select :model-value="selectedIds[2]" :placeholder="levelLabels[2]" filterable clearable :disabled="disabled || !selectedIds[1]" @update:model-value="(value) => changeLevel(2, value)">
      <el-option v-for="option in districtOptions" :key="option.id" :label="option.name" :value="option.id" />
    </el-select>
    <el-select :model-value="selectedIds[3]" :placeholder="levelLabels[3]" filterable clearable :disabled="disabled || !selectedIds[2]" @update:model-value="(value) => changeLevel(3, value)">
      <el-option v-for="option in townOptions" :key="option.id" :label="option.name" :value="option.id" />
    </el-select>
  </div>
</template>

<style scoped>
.native-place-cascader { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; width: 100%; }
@media (max-width: 720px) { .native-place-cascader { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
</style>
