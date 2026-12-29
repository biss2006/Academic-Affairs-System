<script setup lang="ts">
import { defineAsyncComponent, onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../../../api/http'

const PortalRichTextEditor = defineAsyncComponent(() => import('../../../components/PortalRichTextEditor.vue'))
interface Announcement { isRichText: boolean; id: string; title: string; content: string; category: string; publisher: string; isPublished: boolean; isPinned: boolean; startsAt: string | null; endsAt: string | null }
const { t } = useI18n()
const page = ref(1), total = ref(0)
const items = ref<Announcement[]>([]), loading = ref(false), saving = ref(false), open = ref(false), editing = ref<string | null>(null)
const form = reactive<Omit<Announcement, 'id'>>({ isRichText: true, title: '', content: '', category: 'General', publisher: '', isPublished: false, isPinned: false, startsAt: null, endsAt: null })
async function load() { loading.value = true; try { const result = await http.get<{ items: Announcement[]; total: number }>('/portal-announcements/manage', { params: { page: page.value } }); items.value = result.data.items; total.value = result.data.total } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { loading.value = false } }
function editById(id: string) { const item = items.value.find(entry => entry.id === id); if (item) edit(item) }
function localInput(value: string | null): string | null {
  if (!value) return null
  const date = new Date(/[zZ]|[+-]\d\d:\d\d$/.test(value) ? value : `${value}Z`)
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}`
}
function plainTextToHtml(value: string) {
  const element = document.createElement('div')
  element.textContent = value
  return `<p>${element.innerHTML.replace(/\r?\n/g, '<br>')}</p>`
}
function edit(item?: Announcement) { editing.value = item?.id ?? null; Object.assign(form, item ? { ...item, content: item.isRichText ? item.content : plainTextToHtml(item.content), isRichText: true, startsAt: localInput(item.startsAt), endsAt: localInput(item.endsAt) } : { isRichText: true, title: '', content: '', category: 'General', publisher: '', isPublished: false, isPinned: false, startsAt: null, endsAt: null }); open.value = true }
async function save() {
  const text = document.createElement('div')
  text.innerHTML = form.content
  if (!form.title.trim() || (!(text.textContent ?? '').replace(/\u00a0/g, ' ').trim() && !text.querySelector('img')) || !form.publisher.trim()) { ElMessage.warning(t('portal.required')); return }
  if (form.content.length > 10000) { ElMessage.warning(t('portal.contentTooLong')); return }
  saving.value = true
  try { const payload = { isRichText: true, title: form.title, content: form.content, category: form.category, publisher: form.publisher, isPublished: form.isPublished, isPinned: form.isPinned, startsAt: form.startsAt ? new Date(form.startsAt).toISOString() : null, endsAt: form.endsAt ? new Date(form.endsAt).toISOString() : null }; if (editing.value) await http.put(`/portal-announcements/${editing.value}`, payload); else await http.post('/portal-announcements', payload); open.value = false; ElMessage.success(t('portal.saved')); await load() } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { saving.value = false }
}
onMounted(load)
</script>
<template><div class="portal-management"><h1>{{ t('portal.manage') }}</h1><el-button type="primary" @click="edit()">{{ t('portal.new') }}</el-button><el-table v-loading="loading" :data="items" style="margin-top: 20px"><el-table-column prop="title" :label="t('portal.title')" min-width="220"/><el-table-column :label="t('portal.category')"><template #default="scope">{{ t(`portal.${scope.row.category}`) }}</template></el-table-column><el-table-column prop="publisher" :label="t('portal.publisher')"/><el-table-column :label="t('portal.status')"><template #default="scope">{{ t(scope.row.isPublished ? 'portal.active' : 'portal.draft') }}</template></el-table-column><el-table-column><template #default="scope"><el-button @click="editById(scope.row.id)">{{ t('portal.edit') }}</el-button></template></el-table-column></el-table><div class="pager"><el-button :disabled="page <= 1" @click="page--; load()">{{ t('portal.previous') }}</el-button><span>{{ page }}</span><el-button :disabled="page * 20 >= total" @click="page++; load()">{{ t('portal.next') }}</el-button></div>
<el-dialog v-model="open" :title="t(editing ? 'portal.edit' : 'portal.new')" width="min(720px, 95vw)"><el-form label-position="top" @submit.prevent="save"><el-form-item :label="t('portal.title')" required><el-input v-model="form.title" maxlength="120" /></el-form-item><el-form-item :label="t('portal.publisher')" required><el-input v-model="form.publisher" maxlength="120" /></el-form-item><el-form-item :label="t('portal.category')"><el-select v-model="form.category"><el-option v-for="key in ['General','Teaching','Exams']" :key="key" :label="t(`portal.${key}`)" :value="key" /></el-select></el-form-item><el-form-item :label="t('portal.content')" required><PortalRichTextEditor v-if="open" v-model="form.content" /><p class="editor-hint">{{ t('portal.richTextLimit') }}</p></el-form-item><el-form-item :label="t('portal.start')"><el-date-picker v-model="form.startsAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ss" clearable /></el-form-item><el-form-item :label="t('portal.end')"><el-date-picker v-model="form.endsAt" type="datetime" value-format="YYYY-MM-DDTHH:mm:ss" clearable /></el-form-item><el-checkbox v-model="form.isPublished">{{ t('portal.published') }}</el-checkbox><el-checkbox v-model="form.isPinned">{{ t('portal.pinned') }}</el-checkbox></el-form><template #footer><el-button @click="open = false">{{ t('portal.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="save">{{ t('portal.save') }}</el-button></template></el-dialog></div></template>
<style scoped>.portal-management{padding:24px}h1{margin:0 0 20px}.editor-hint{width:100%;margin:6px 0;color:var(--el-text-color-secondary);font-size:12px}.pager{display:flex;align-items:center;justify-content:center;gap:12px;margin-top:20px}</style>
