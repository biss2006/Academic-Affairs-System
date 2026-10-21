<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { nativePlaceCandidatesForPostcode, postcodeForNativePlace } from '../data/nativePlaceLookup'

const postcode = defineModel<string>({ default: '' })
const nativePlace = defineModel<string>('nativePlace', { default: '' })
const props = defineProps<{ linked?: boolean; disabled?: boolean }>()

const candidates = ref<string[]>([])
const suggestedPostcode = ref<string>()
const lockedPrefix = computed(() => suggestedPostcode.value?.slice(0, 4) ?? '')
const suffix = computed({
  get: () => lockedPrefix.value && postcode.value.startsWith(lockedPrefix.value) ? postcode.value.slice(4, 6) : '',
  set: (value: string) => { postcode.value = `${lockedPrefix.value}${value.replace(/\D/g, '').slice(0, 2)}` },
})

function normalize(value: string) {
  return value.replace(/\D/g, '').slice(0, 6)
}

function updatePostcode(value: string) {
  postcode.value = normalize(value)
}

function selectCandidate(value: string) {
  nativePlace.value = value
  candidates.value = []
}

let suggestionRequest = 0
watch([nativePlace, () => props.linked], async ([place, linked]) => {
  const request = ++suggestionRequest
  let suggested: string | undefined
  try {
    suggested = linked === false ? undefined : await postcodeForNativePlace(place)
  } catch {
    suggested = undefined
  }
  if (request !== suggestionRequest) return
  suggestedPostcode.value = suggested
  if (suggested && !postcode.value.startsWith(suggested.slice(0, 4))) postcode.value = suggested
}, { immediate: true })

let candidatesRequest = 0
watch(postcode, async (value) => {
  const request = ++candidatesRequest
  if (props.linked === false || nativePlace.value || lockedPrefix.value) return
  let matches: string[]
  try {
    matches = await nativePlaceCandidatesForPostcode(value)
  } catch {
    matches = []
  }
  if (request !== candidatesRequest || nativePlace.value || postcode.value !== value) return
  candidates.value = matches
  if (matches.length === 1) selectCandidate(matches[0])
})

watch(() => props.linked, (linked) => {
  if (linked === false) candidates.value = []
})
</script>

<template>
  <div class="postcode-control">
    <template v-if="linked !== false && lockedPrefix">
      <el-input :model-value="lockedPrefix" disabled class="postcode-prefix" aria-label="邮政编码前四位" />
      <el-input v-model="suffix" inputmode="numeric" maxlength="2" :disabled="disabled" placeholder="后两位" aria-label="邮政编码后两位" />
    </template>
    <el-input v-else-if="linked !== false" :model-value="postcode" inputmode="numeric" maxlength="6" :disabled="disabled" placeholder="6位邮政编码" @update:model-value="updatePostcode" />
    <el-input v-else v-model="postcode" maxlength="20" :disabled="disabled" placeholder="邮政编码" />
    <el-select v-if="linked !== false && candidates.length > 1" :disabled="disabled" placeholder="请选择匹配的区县" @update:model-value="selectCandidate">
      <el-option v-for="candidate in candidates" :key="candidate" :label="candidate" :value="candidate" />
    </el-select>
  </div>
</template>

<style scoped>
.postcode-control { display: grid; grid-template-columns: minmax(0, 1fr); gap: 8px; width: 100%; }
.postcode-prefix { width: 100%; }
.postcode-control:has(.postcode-prefix) { grid-template-columns: 1fr 1fr; }
@media (max-width: 480px) { .postcode-control:has(.postcode-prefix) { grid-template-columns: 1fr; } }
</style>
