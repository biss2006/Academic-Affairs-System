<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { identityOptionLabel } from '../data/studentIdentityOptions'
import http, { apiErrorMessage } from '../api/http'

const props = defineProps<{ reviewer?: boolean }>()
const { t, te, locale } = useI18n()
const rows = ref<any[]>([])
const busy = ref(false)
function label(section: string, value: string) {
  const key = `identityChanges.${section}.${value}`
  return te(key) ? t(key) : value
}
const status = (value: string) => label('statuses', value)
function value(field: string, value: string | null) {
  if (!value) return '—'
  switch (field) {
    case 'Nationality': return identityOptionLabel('nationality', value)
    case 'Ethnicity': return identityOptionLabel('ethnicity', value)
    case 'PoliticalStatus': return identityOptionLabel('politicalStatus', value)
    case 'Gender': return label('values', value)
    default: return value
  }
}
async function load() {
  try { rows.value = (await http.get(`/student-identity-changes/${props.reviewer ? 'pending' : 'mine'}`)).data }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function review(row: any, approved: boolean) {
  try {
    const result = await ElMessageBox.prompt(t(approved ? 'identityChanges.optionalComment' : 'identityChanges.enterRejectionReason'), t(approved ? 'identityChanges.approveTitle' : 'identityChanges.rejectTitle'), {
      inputType: 'textarea', inputValidator: (v: string) => approved || !!v?.trim() || t('identityChanges.aReasonIsRequired'),
    })
    busy.value = true
    await http.post(`/student-identity-changes/${row.id}/review`, { approved, comment: result.value || null })
    ElMessage.success(t('identityChanges.reviewCompleted'))
    await load()
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
  finally { busy.value = false }
}
onMounted(load)
defineExpose({ load })
</script>

<template>
  <section class="identity-changes surface-card">
    <h3>{{ t(reviewer ? 'identityChanges.pendingTitle' : 'identityChanges.historyTitle') }}</h3>
    <p v-if="reviewer">{{ t('identityChanges.pendingScopeHint') }}</p>
    <p v-if="!rows.length">{{ t('identityChanges.noRecords') }}</p>
    <article v-for="row in rows" :key="row.id" class="identity-change">
      <b v-if="reviewer">{{ row.studentName }} · {{ row.studentNumber }} · {{ row.className }}</b>
      <el-tag v-else>{{ status(row.status) }}</el-tag>
      <small> {{ new Date(row.createdAt + (/[zZ]|[+-]\d\d:\d\d$/.test(row.createdAt) ? '' : 'Z')).toLocaleString(locale) }}</small>
      <div v-for="change in row.changes" :key="change.field">{{ label('fields', change.field) }}: {{ value(change.field, change.oldValue) }} → {{ value(change.field, change.newValue) }}</div>
      <p v-if="row.reviewComment">{{ t('identityChanges.reviewComment') }}: {{ row.reviewComment }}</p>
      <div v-if="reviewer"><el-button type="success" :disabled="busy" @click="review(row, true)">{{ t('identityChanges.approve') }}</el-button><el-button type="danger" plain :disabled="busy" @click="review(row, false)">{{ t('identityChanges.reject') }}</el-button></div>
    </article>
  </section>
</template>

<style scoped>
.identity-changes { padding: 20px; }
.identity-change { border-top: 1px solid var(--line); padding: 14px 0; line-height: 1.9; overflow-wrap: anywhere; }
.identity-change small { color: var(--muted); }
</style>
