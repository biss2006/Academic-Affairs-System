<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'
import { downloadApiPostFile } from '../../../api/excel'

const buildings = ref<any[]>([])
const classrooms = ref<any[]>([])
const buildingId = ref('')
const classroomId = ref('')
const { locale, t } = useI18n()
const selectedClassrooms = ref<string[]>([]); const selectedBuildings = ref<string[]>([]); const announcements = ref<any[]>([]); const campuses = ref<any[]>([]); const editingId = ref<string>(); const dialogVisible = ref(false); const saving = ref(false)
const form = ref<any>(emptyForm())
const origin = window.location.origin
const classroomUrl = computed(() => classroomId.value ? `${origin}/venue-display/classroom/${classroomId.value}` : '')
const buildingUrl = computed(() => buildingId.value ? `${origin}/venue-display/building/${buildingId.value}` : '')
const targetOptions = computed(() => form.value.scope === 2 ? campuses.value : form.value.scope === 3 ? buildings.value : classrooms.value)
function emptyForm() { return { title: '', content: '', scope: 1, targetId: '', isPublished: true, isPinned: false, isUrgent: false, priority: 0, startsAt: '', endsAt: '' } }
function scopeLabel(scope: number) { return t(`venueManager.scopes.${scope}`) }
function targetLabel(item: any) { if (item.scope === 1) return t('venueManager.allDisplays'); const collection = item.scope === 2 ? campuses.value : item.scope === 3 ? buildings.value : classrooms.value; const target = collection.find((x: any) => x.id === item.targetId); return target ? (target.buildingName ? `${target.buildingName} · ${target.name}` : target.name) : t('venueManager.targetRemoved') }
function toInput(value?: string) { return value ? value.slice(0, 16) : '' }
let loadRequest = 0
async function load() {
  const request = ++loadRequest
  try {
    const [options, messages] = await Promise.all([
      http.get('/venue-display-announcements/options'),
      http.get('/venue-display-announcements'),
    ])
    if (request !== loadRequest) return
    campuses.value = options.data.campuses
    buildings.value = options.data.buildings
    classrooms.value = options.data.classrooms
    announcements.value = messages.data
  } catch (error) {
    if (request === loadRequest) ElMessage.error(apiErrorMessage(error))
  }
}
async function copy(value: string) { await window.navigator.clipboard.writeText(value); ElMessage.success(t('venueManager.messages.copied')) }
async function exportLinks() { if (!selectedClassrooms.value.length && !selectedBuildings.value.length) return ElMessage.warning(t('venueManager.messages.selectExport')); await downloadApiPostFile('/timetables/management/display-links/export.xlsx', { classroomIds: selectedClassrooms.value, buildingIds: selectedBuildings.value }, t('venueManager.exportFilename')) }
function edit(item?: any) { editingId.value = item?.id; form.value = item ? { ...item, targetId: item.targetId ?? '', startsAt: toInput(item.startsAt), endsAt: toInput(item.endsAt) } : emptyForm(); dialogVisible.value = true }
async function save() { if (!form.value.title.trim() || !form.value.content.trim()) return ElMessage.warning(t('venueManager.messages.required')); if (form.value.scope !== 1 && !form.value.targetId) return ElMessage.warning(t('venueManager.messages.selectTarget')); saving.value = true; try { const payload = { ...form.value, targetId: form.value.scope === 1 ? null : form.value.targetId, startsAt: form.value.startsAt ? new Date(form.value.startsAt).toISOString() : null, endsAt: form.value.endsAt ? new Date(form.value.endsAt).toISOString() : null }; if (editingId.value) await http.put(`/venue-display-announcements/${editingId.value}`, payload); else await http.post('/venue-display-announcements', payload); ElMessage.success(t(editingId.value ? 'venueManager.messages.updated' : 'venueManager.messages.published')); dialogVisible.value = false; await load() } finally { saving.value = false } }
async function remove(item: any) { await ElMessageBox.confirm(t('venueManager.messages.deleteConfirm', { title: item.title }), t('venueManager.messages.deleteTitle'), { type: 'warning' }); await http.delete(`/venue-display-announcements/${item.id}`); ElMessage.success(t('venueManager.messages.deleted')); await load() }
onMounted(load)
</script>
<template>
  <main class="venue-manager">
    <header class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.spaceDisplay') }}</span>
        <h2>{{ t('venueManager.title') }}</h2>
        <p>{{ t('venueManager.description') }}</p>
      </div>
    </header>
    <section>
      <h3>{{ t('venueManager.links') }}</h3>
      <div class="link-grid">
        <div><label>{{ t('venueManager.classroomSchedule') }}</label><el-select v-model="classroomId" filterable :placeholder="t('venueManager.selectClassroom')"><el-option v-for="x in classrooms" :key="x.id" :value="x.id" :label="`${x.buildingName} · ${x.name}`" /></el-select><el-input v-if="classroomUrl" :model-value="classroomUrl" readonly><template #append><el-button @click="copy(classroomUrl)">{{ t('venueManager.copy') }}</el-button></template></el-input></div>
        <div><label>{{ t('venueManager.buildingAvailability') }}</label><el-select v-model="buildingId" filterable :placeholder="t('venueManager.selectBuilding')"><el-option v-for="x in buildings" :key="x.id" :value="x.id" :label="x.name" /></el-select><el-input v-if="buildingUrl" :model-value="buildingUrl" readonly><template #append><el-button @click="copy(buildingUrl)">{{ t('venueManager.copy') }}</el-button></template></el-input></div>
      </div>
      <div class="export-row"><el-select v-model="selectedClassrooms" multiple filterable collapse-tags :placeholder="t('venueManager.selectClassrooms')"><el-option v-for="x in classrooms" :key="x.id" :value="x.id" :label="`${x.buildingName} · ${x.name}`" /></el-select><el-select v-model="selectedBuildings" multiple filterable collapse-tags :placeholder="t('venueManager.selectBuildings')"><el-option v-for="x in buildings" :key="x.id" :value="x.id" :label="x.name" /></el-select><el-button type="primary" @click="exportLinks">{{ t('venueManager.exportLinks', { count: selectedClassrooms.length + selectedBuildings.length }) }}</el-button></div>
    </section>
    <section class="announcement-section">
      <div class="section-heading"><div><p class="eyebrow">{{ t('displayLabels.publicMessage') }}</p><h3>{{ t('venueManager.announcements') }}</h3></div><el-button type="primary" @click="edit()">{{ t('venueManager.publish') }}</el-button></div>
      <el-table :data="announcements" :empty-text="t('venueManager.empty')"><el-table-column prop="title" :label="t('venueManager.notice')" min-width="180"><template #default="{ row }"><b>{{ row.title }}</b><p class="content-preview">{{ row.content }}</p></template></el-table-column><el-table-column :label="t('venueManager.scope')" width="170"><template #default="{ row }">{{ scopeLabel(row.scope) }} · {{ targetLabel(row) }}</template></el-table-column><el-table-column :label="t('venueManager.status')" width="130"><template #default="{ row }"><el-tag :type="row.isPublished ? 'success' : 'info'">{{ row.isPublished ? t('venueManager.published') : t('venueManager.draft') }}</el-tag><el-tag v-if="row.isUrgent" type="danger">{{ t('venueManager.urgent') }}</el-tag></template></el-table-column><el-table-column :label="t('venueManager.validity')" width="180"><template #default="{ row }">{{ row.startsAt ? new Date(row.startsAt).toLocaleString(locale, { hour12: false }) : t('venueManager.immediately') }}<br>{{ t('venueManager.to') }} {{ row.endsAt ? new Date(row.endsAt).toLocaleString(locale, { hour12: false }) : t('venueManager.longTerm') }}</template></el-table-column><el-table-column :label="t('venueManager.actions')" width="130" fixed="right"><template #default="{ row }"><el-button link type="primary" @click="edit(row)">{{ t('venueManager.edit') }}</el-button><el-button link type="danger" @click="remove(row)">{{ t('venueManager.delete') }}</el-button></template></el-table-column></el-table>
    </section>
    <el-dialog v-model="dialogVisible" :title="editingId ? t('venueManager.dialog.edit') : t('venueManager.dialog.publish')" width="680px">
      <el-form label-position="top"><el-form-item :label="t('venueManager.form.title')"><el-input v-model="form.title" maxlength="120" show-word-limit /></el-form-item><el-form-item :label="t('venueManager.form.content')"><el-input v-model="form.content" type="textarea" :rows="4" maxlength="1000" show-word-limit /></el-form-item><div class="form-grid"><el-form-item :label="t('venueManager.scope')"><el-select v-model="form.scope" @change="form.targetId = ''"><el-option :value="1" :label="t('venueManager.scopeOptions.school')" /><el-option :value="2" :label="t('venueManager.scopeOptions.campus')" /><el-option :value="3" :label="t('venueManager.scopeOptions.building')" /><el-option :value="4" :label="t('venueManager.scopeOptions.classroom')" /></el-select></el-form-item><el-form-item v-if="form.scope !== 1" :label="t('venueManager.form.target')"><el-select v-model="form.targetId" filterable><el-option v-for="x in targetOptions" :key="x.id" :value="x.id" :label="x.buildingName ? `${x.buildingName} · ${x.name}` : x.name" /></el-select></el-form-item><el-form-item :label="t('venueManager.form.priority')"><el-input-number v-model="form.priority" :min="0" :max="100" /></el-form-item><el-form-item :label="t('venueManager.form.starts')"><el-date-picker v-model="form.startsAt" type="datetime" value-format="YYYY-MM-DDTHH:mm" :placeholder="t('venueManager.immediately')" /></el-form-item><el-form-item :label="t('venueManager.form.ends')"><el-date-picker v-model="form.endsAt" type="datetime" value-format="YYYY-MM-DDTHH:mm" :placeholder="t('venueManager.longTerm')" /></el-form-item></div><el-checkbox v-model="form.isPublished">{{ t('venueManager.form.publishNow') }}</el-checkbox><el-checkbox v-model="form.isPinned">{{ t('venueManager.form.pinned') }}</el-checkbox><el-checkbox v-model="form.isUrgent">{{ t('venueManager.form.urgent') }}</el-checkbox></el-form>
      <template #footer><el-button @click="dialogVisible = false">{{ t('venueManager.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="save">{{ t('venueManager.save') }}</el-button></template>
    </el-dialog>
  </main>
</template>
<style scoped>.venue-manager{max-width:1180px}.eyebrow{margin:0 0 6px;color:#138a78;font:700 11px ui-monospace,monospace;letter-spacing:.14em}.venue-manager h3{margin:0;color:var(--ink)}.venue-manager section{margin-top:22px;padding:24px;border:1px solid var(--line);background:var(--surface);box-shadow:0 8px 24px rgb(30 66 78 / .04)}.venue-manager section>h3{margin-bottom:18px}.link-grid,.export-row,.form-grid{display:grid;gap:16px}.link-grid{grid-template-columns:1fr 1fr}.link-grid>div{display:grid;gap:8px}.link-grid label{font-weight:700;color:#385268}.export-row{grid-template-columns:1fr 1fr auto;margin-top:18px}.section-heading{display:flex;align-items:center;justify-content:space-between;margin-bottom:18px}.content-preview{margin:5px 0 0;color:#718290;font-size:12px;line-height:1.45}.form-grid{grid-template-columns:repeat(3,1fr)}@media(max-width:760px){.link-grid,.export-row,.form-grid{grid-template-columns:1fr}.venue-manager section{padding:18px}.section-heading{align-items:flex-start;gap:14px}}</style>
