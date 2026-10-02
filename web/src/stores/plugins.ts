import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import http from '../api/http'

export interface PluginRuntimeItem {
  id: string
  name: string
  description: string
  version: string
  category: string
  isEnabled: boolean
  navigationPaths: string[]
  capabilities: string[]
  stateChangedAt?: string
  source: 'built-in' | 'package'
  status: string
  requiresRestart: boolean
}

export const usePluginStore = defineStore('plugins', () => {
  const items = ref<PluginRuntimeItem[]>([])
  const loaded = ref(false)
  let loadingPromise: Promise<void> | undefined

  const byId = computed(() => new Map(items.value.map((item) => [item.id, item])))

  function isEnabled(pluginId?: string) {
    if (!pluginId || !loaded.value) return true
    return byId.value.get(pluginId)?.isEnabled ?? false
  }

  async function load(force = false) {
    if (loaded.value && !force) return
    if (loadingPromise && !force) return loadingPromise
    loadingPromise = http.get<PluginRuntimeItem[]>('/plugins/runtime')
      .then(({ data }) => {
        items.value = data
        loaded.value = true
      })
      .finally(() => {
        loadingPromise = undefined
      })
    return loadingPromise
  }

  function update(item: PluginRuntimeItem) {
    const index = items.value.findIndex((candidate) => candidate.id === item.id)
    if (index >= 0) items.value[index] = item
    else items.value.push(item)
    loaded.value = true
  }

  function reset() {
    items.value = []
    loaded.value = false
    loadingPromise = undefined
  }

  return { items, loaded, isEnabled, load, update, reset }
})
