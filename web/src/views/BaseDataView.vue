<script setup lang="ts">
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
import ArchiveDialog from '../components/ArchiveDialog.vue'
import CustomExportDialog from '../components/CustomExportDialog.vue'
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { Document, Download, Plus, Refresh, Search, Upload } from '@element-plus/icons-vue'
import { useRoute } from 'vue-router'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile, importExcel } from '../api/excel'
import { useAuthStore } from '../stores/auth'
import { academicTermRowClass } from '../utils/academicTerms'

type Kind = 'campuses' | 'colleges' | 'majors' | 'classes' | 'terms' | 'buildings' | 'classrooms' | 'course-categories'
interface Row {
  id: string
  code: string
  name: string
  isEnabled: boolean
  academicYear?: string
  isCurrent?: boolean
  isArchived?: boolean
  [key: string]: unknown
}

const allTabs = computed<{ key: Kind; label: string; hint: string }[]>(() => [
  { key: 'campuses', label: t('baseData.campus'), hint: t('baseData.campusHint') },
  { key: 'colleges', label: t('baseData.college'), hint: t('baseData.collegeHint') },
  { key: 'majors', label: t('baseData.major'), hint: t('baseData.majorHint') },
  { key: 'classes', label: t('baseData.class'), hint: t('baseData.classHint') },
  { key: 'terms', label: t('baseData.term'), hint: t('baseData.termHint') },
  { key: 'buildings', label: t('baseData.building'), hint: t('baseData.buildingHint') },
  { key: 'classrooms', label: t('baseData.classroom'), hint: t('baseData.classroomHint') },
  { key: 'course-categories', label: t('baseData.category'), hint: t('baseData.categoryHint') },
])

const auth = useAuthStore()
const route = useRoute()
const groups = computed(() => ({
  organization: {
    title: t('baseData.organization'),
    kicker: 'ORGANIZATION DIRECTORY',
    description: t('baseData.organizationDescription'),
    kinds: ['campuses', 'colleges', 'majors', 'classes'] as Kind[],
  },
  terms: {
    title: t('baseData.academicTerms'),
    kicker: 'ACADEMIC CALENDAR',
    description: t('baseData.termDescription'),
    kinds: ['terms'] as Kind[],
  },
  facilities: {
    title: t('baseData.facilities'),
    kicker: 'TEACHING FACILITIES',
    description: t('baseData.facilitiesDescription'),
    kinds: ['buildings', 'classrooms'] as Kind[],
  },
  'course-categories': {
    title: t('baseData.category'),
    kicker: 'COURSE TAXONOMY',
    description: t('baseData.categoryDescription'),
    kinds: ['course-categories'] as Kind[],
  },
}))
const group = computed(() => {
  const key = String(route.meta.baseGroup ?? 'organization') as keyof typeof groups.value
  return groups.value[key] ?? groups.value.organization
})
const tabs = computed(() =>
  allTabs.value.filter((tab) => group.value.kinds.includes(tab.key)),
)
const active = ref<Kind>(group.value.kinds[0])
const rows = ref<Row[]>([])
const loading = ref(false)
const importing = ref(false)
const fileInput = ref<HTMLInputElement>()
const dialogVisible = ref(false)
const editingId = ref('')
const keyword = ref('')
const archiveDialog = ref<InstanceType<typeof ArchiveDialog>>()
const archiveSelection = ref<string[]>([])
const archiveFilter = ref<boolean | undefined>()
const references = reactive<Record<string, any[]>>({
  campuses: [], colleges: [], majors: [], buildings: [], counselors: [],
})
const form = reactive<Record<string, any>>({})
const listFilters = reactive({
  collegeId: undefined as string | undefined,
  majorId: undefined as string | undefined,
  grade: undefined as number | undefined,
  campusId: undefined as string | undefined,
  buildingId: undefined as string | undefined,
  minimumCapacity: undefined as number | undefined,
  teachingVenueNature: undefined as number | undefined,
  isEnabled: undefined as boolean | undefined,
})

const title = computed(() => tabs.value.find((x) => x.key === active.value)?.label ?? '')
const canManage = computed(() =>
  auth.user?.roles.some((role) => ['SuperAdmin', 'AcademicAdmin'].includes(role)) ?? false,
)
const filteredRows = computed(() => {
  const q = keyword.value.trim().toLowerCase()
  const source = active.value === 'terms' && archiveFilter.value !== undefined
    ? rows.value.filter(row => row.isArchived === archiveFilter.value) : rows.value
  if (!q) return source
  return source.filter((row) =>
    [row.code, row.name, row.collegeName, row.campusName, row.majorName, row.buildingName]
      .filter(Boolean).some((value) => String(value).toLowerCase().includes(q)),
  )
})
const filteredMajors = computed(() => references.majors.filter((item: any) =>
  !listFilters.collegeId || item.collegeId === listFilters.collegeId))
const filteredBuildings = computed(() => references.buildings.filter((item: any) =>
  !listFilters.campusId || item.campusId === listFilters.campusId))
const currentPage = ref(1)
watch(archiveFilter, () => { currentPage.value = 1; archiveSelection.value = [] })
const pageSize = ref(20)
const total = ref(0)
const serverPaged = computed(() =>
  active.value === 'classes' || active.value === 'classrooms')
let keywordTimer: ReturnType<typeof setTimeout> | undefined
const pagedRows = computed(() => serverPaged.value
  ? filteredRows.value
  : filteredRows.value.slice(
      (currentPage.value - 1) * pageSize.value,
      currentPage.value * pageSize.value,
    ))
const venueNatureOptions = computed(() => [
  { value: 1, label: t('baseData.generalRoom') },
  { value: 2, label: t('baseData.laboratory') },
  { value: 4, label: t('baseData.training') },
  { value: 8, label: t('baseData.computerLab') },
  { value: 16, label: t('baseData.languageLab') },
  { value: 32, label: t('baseData.sports') },
  { value: 64, label: t('baseData.arts') },
])
const venueNatureValue = (value: unknown) => {
  if (typeof value === 'number') return value
  if (typeof value !== 'string') return 0
  const names: Record<string, number> = {
    GeneralClassroom: 1, Laboratory: 2, TrainingRoom: 4, ComputerLab: 8,
    LanguageLab: 16, SportsVenue: 32, ArtsVenue: 64,
  }
  return value.split(',').reduce((sum, name) => sum | (names[name.trim()] ?? 0), 0)
}
const venueNatureLabel = (value: unknown) => venueNatureOptions.value
  .filter((item) => (venueNatureValue(value) & item.value) !== 0)
  .map((item) => item.label)
  .join(t('baseData.listSeparator')) || t('baseData.unset')

function resetForm(row?: Row) {
  Object.keys(form).forEach((key) => delete form[key])
  Object.assign(form, {
    code: '', name: '', sortOrder: 0, isEnabled: true,
    campusId: undefined, collegeId: undefined, majorId: undefined, buildingId: undefined,
    shortName: '', degreeType: t('businessDefaults.baseData.bachelorDegree'), schoolingYears: 4,
    grade: new Date().getFullYear(), counselorUserId: undefined,
    academicYear: `${new Date().getFullYear()}-${new Date().getFullYear() + 1}`,
    season: 'Autumn', startDate: '', endDate: '', isCurrent: false,
    capacity: 60, floor: 1, roomType: t('businessDefaults.baseData.standardClassroom'), teachingVenueNatures: [1], equipment: '',
  }, row ?? {})
  if (active.value === 'classrooms') {
    const value = venueNatureValue((row as any)?.teachingVenueNature ?? 1)
    form.teachingVenueNatures = venueNatureOptions.value
      .filter((item) => (value & item.value) !== 0)
      .map((item) => item.value)
  }
}

async function load(resetPage = true) {
  archiveSelection.value = []
  loading.value = true
  if (resetPage) currentPage.value = 1
  try {
    const response = await http.get(`/base-data/${active.value}`, {
      params: serverPaged.value
        ? {
            page: currentPage.value,
            pageSize: pageSize.value,
            keyword: keyword.value.trim() || undefined,
            ...(active.value === 'classes' ? {
              collegeId: listFilters.collegeId,
              majorId: listFilters.majorId,
              grade: listFilters.grade,
              isEnabled: listFilters.isEnabled,
            } : {
              campusId: listFilters.campusId,
              buildingId: listFilters.buildingId,
              minimumCapacity: listFilters.minimumCapacity,
              teachingVenueNature: listFilters.teachingVenueNature,
              isEnabled: listFilters.isEnabled,
            }),
          }
        : undefined,
    })
    if (serverPaged.value) {
      rows.value = response.data.items
      total.value = response.data.total
      if (rows.value.length === 0 && currentPage.value > 1) {
        currentPage.value--
        await load(false)
      }
    } else {
      rows.value = response.data
      total.value = rows.value.length
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function loadReferences() {
  const kinds = ['campuses', 'colleges', 'majors', 'buildings'] as const
  await Promise.all(kinds.map(async (kind) => {
    references[kind] = (await http.get(`/base-data/${kind}`)).data
  }))
  if (canManage.value) {
    references.counselors = (await http.get('/base-data/counselors')).data
  }
}

async function changeTab() {
  keyword.value = ''
  Object.assign(listFilters, {
    collegeId: undefined, majorId: undefined, grade: undefined,
    campusId: undefined, buildingId: undefined, minimumCapacity: undefined,
    teachingVenueNature: undefined, isEnabled: undefined,
  })
  await load()
}

async function downloadTemplate() {
  try {
    await downloadApiFile(
      `/base-data/${active.value}/template`,
      t('baseData.templateFile', { title: title.value }),
    )
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

const exportDialog = ref<InstanceType<typeof CustomExportDialog>>()

async function openExportDialog() {
  try {
    const { data } = await http.get<string[]>(`/base-data/${active.value}/export-columns`)
    exportDialog.value?.open(data, title.value)
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function exportRows(columns: number[], filename: string, format: string) {
  try {
    const params = active.value === 'classes'
      ? {
          keyword: keyword.value.trim() || undefined,
          collegeId: listFilters.collegeId, majorId: listFilters.majorId,
          grade: listFilters.grade, isEnabled: listFilters.isEnabled,
        }
      : active.value === 'classrooms'
        ? {
            keyword: keyword.value.trim() || undefined,
            campusId: listFilters.campusId, buildingId: listFilters.buildingId,
            minimumCapacity: listFilters.minimumCapacity,
            teachingVenueNature: listFilters.teachingVenueNature,
            isEnabled: listFilters.isEnabled,
          }
        : {
            keyword: keyword.value.trim() || undefined,
            isArchived: active.value === 'terms' ? archiveFilter.value : undefined,
          }
    await downloadApiFile(
      `/base-data/${active.value}/export`,
      `${title.value}.xlsx`,
      { params: { ...params, columns: columns.join(','), format } },
      filename,
    )
    ElMessage.success(t('baseData.exported', { title: title.value }))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

function chooseImportFile() {
  fileInput.value?.click()
}

async function handleImport(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (!file) return
  importing.value = true
  try {
    const path = `/base-data/${active.value}/import`
    const preview = (await importExcel(path, file, true)).data
    const confirmed = await ElMessageBox.confirm(
      t('baseData.importConfirm', { created: preview.created, updated: preview.updated, total: preview.total }),
      t('baseData.confirmImport'),
      { type: 'warning', confirmButtonText: t('baseData.import'), cancelButtonText: t('baseData.cancel') },
    ).then(() => true).catch(() => false)
    if (!confirmed) return
    const { data } = await importExcel(path, file)
    ElMessage.success(t('baseData.imported', { created: data.created, updated: data.updated }))
    await Promise.all([load(), loadReferences()])
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    importing.value = false
  }
}

function openCreate() {
  editingId.value = ''
  resetForm()
  dialogVisible.value = true
}

function openEdit(row: any) {
  editingId.value = row.id
  resetForm(row)
  dialogVisible.value = true
}

async function save() {
  if (!form.code?.trim() || !form.name?.trim()) {
    ElMessage.warning(t('baseData.requiredFields'))
    return
  }
  try {
    const payload = active.value === 'classrooms'
      ? {
          ...form,
          teachingVenueNature: form.teachingVenueNatures.reduce((value: number, item: number) => value | item, 0),
        }
      : form
    if (editingId.value) {
      await http.put(`/base-data/${active.value}/${editingId.value}`, payload)
    } else {
      await http.post(`/base-data/${active.value}`, payload)
    }
    ElMessage.success(editingId.value ? t('baseData.saved') : t('baseData.created', { title: title.value }))
    dialogVisible.value = false
    await Promise.all([load(), loadReferences()])
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

async function remove(row: any) {
  try {
    await ElMessageBox.confirm(
      t('baseData.deleteConfirm', { name: row.name }),
      t('baseData.deleteTitle'),
      { type: 'warning', confirmButtonText: t('baseData.delete'), cancelButtonText: t('baseData.cancel') },
    )
    await http.delete(`/base-data/${active.value}/${row.id}`)
    ElMessage.success(t('baseData.deleted'))
    await load()
  } catch (error: any) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  }
}

function termTableRowClass({ row }: { row: any }) {
  return active.value === 'terms' ? academicTermRowClass(row) : ''
}

async function setCurrentTerm(row: any) {
  try {
    await ElMessageBox.confirm(
      t('baseData.switchConfirm', { name: row.name }),
      t('baseData.switchTerm'),
      { type: 'warning', confirmButtonText: t('baseData.switchCurrent'), cancelButtonText: t('baseData.cancel') },
    )
    await http.post(`/base-data/terms/${row.id}/set-current`)
    ElMessage.success(t('baseData.switched', { name: row.name }))
    await load()
  } catch (error: any) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  }
}

function toggleTermArchive(row: any) {
  archiveDialog.value?.open('terms', [row], !row.isArchived)
}

onMounted(async () => {
  await Promise.all([load(), loadReferences()])
})

watch(
  () => keyword.value,
  () => {
    currentPage.value = 1
    if (keywordTimer) clearTimeout(keywordTimer)
    if (serverPaged.value) {
      keywordTimer = setTimeout(() => { void load(false) }, 250)
    }
  },
)

watch(
  () => route.meta.baseGroup,
  async () => {
    active.value = group.value.kinds[0]
    keyword.value = ''
    await load()
  },
)
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ group.kicker }}</span>
        <h2>{{ group.title }}</h2>
        <p>{{ group.description }}</p>
      </div>
      <div class="page-actions">
        <el-button v-if="canManage" type="primary" :icon="Plus" @click="openCreate">
          {{ t('baseData.addTitle', { title }) }}
        </el-button>
      </div>
    </section>

    <section class="data-card">
      <nav
        v-if="tabs.length > 1"
        class="data-tabs"
        :style="{ '--tab-count': tabs.length }"
        aria-:label="t('baseData.tabsAria')"
      >
        <button
          v-for="tab in tabs"
          :key="tab.key"
          type="button"
          :class="{ active: active === tab.key }"
          @click="active = tab.key; changeTab()"
        >
          <b>{{ tab.label }}</b>
          <span>{{ tab.hint }}</span>
        </button>
      </nav>

      <div class="table-toolbar base-data-toolbar">
        <el-select v-if="active === 'terms'" v-model="archiveFilter" clearable :placeholder="t('baseData.allArchive')"><el-option :label="t('baseData.unarchived')" :value="false" /><el-option :label="t('baseData.archived')" :value="true" /></el-select>
        <el-input v-model="keyword" :prefix-icon="Search" clearable :placeholder="t('baseData.search')" />
        <template v-if="active === 'classes'">
          <el-select v-model="listFilters.collegeId" clearable :placeholder="t('businessLabels.allColleges')" @change="() => { listFilters.majorId = undefined; load() }">
            <el-option v-for="item in references.colleges" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
          <el-select v-model="listFilters.majorId" clearable filterable :placeholder="t('businessLabels.allMajors')" @change="load()">
            <el-option v-for="item in filteredMajors" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
          <el-input-number v-model="listFilters.grade" :min="1900" :max="2200" controls-position="right" :placeholder="t('baseData.enrollmentYear')" @change="load()" />
        </template>
        <template v-else-if="active === 'classrooms'">
          <el-select v-model="listFilters.campusId" clearable :placeholder="t('baseData.allCampuses')" @change="() => { listFilters.buildingId = undefined; load() }">
            <el-option v-for="item in references.campuses" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
          <el-select v-model="listFilters.buildingId" clearable filterable :placeholder="t('baseData.allBuildings')" @change="load()">
            <el-option v-for="item in filteredBuildings" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
          <el-select v-model="listFilters.teachingVenueNature" clearable :placeholder="t('baseData.venueNature')" @change="load()">
            <el-option v-for="item in venueNatureOptions" :key="item.value" :label="item.label" :value="item.value" />
          </el-select>
          <el-input-number v-model="listFilters.minimumCapacity" :min="1" controls-position="right" :placeholder="t('baseData.minimumCapacity')" @change="load()" />
        </template>
        <el-select v-if="serverPaged" v-model="listFilters.isEnabled" clearable :placeholder="t('businessLabels.allStatus')" @change="load()">
          <el-option :label="t('businessLabels.enabled')" :value="true" />
          <el-option :label="t('baseData.disabled')" :value="false" />
        </el-select>
        <el-button :icon="Search" @click="load()">{{ t('businessLabels.search') }}</el-button>
        <el-button :icon="Refresh" @click="() => load(false)">{{ t('businessLabels.refresh') }}</el-button>
        <template v-if="canManage">
          <el-button :icon="Document" @click="downloadTemplate">{{ t('businessLabels.downloadTemplate') }}</el-button>
          <el-button :icon="Upload" :loading="importing" @click="chooseImportFile">{{ t('baseData.excelImport') }}</el-button>
          <el-button :icon="Download" @click="openExportDialog">{{ t('baseData.export') }}</el-button>
          <input
            ref="fileInput"
            class="visually-hidden"
            type="file"
            accept=".xlsx"
            @change="handleImport"
          />
        </template>
        <span>{{ t('baseData.total', { count: serverPaged ? total : filteredRows.length }) }}</span>
      </div>

      <el-alert
        v-if="active === 'terms'"
        class="term-policy-note"
        type="info"
        :closable="false"
        show-icon
        :title="t('baseData.switchHint')"
      />

      <div v-if="active === 'terms' && canManage" style="display:flex; gap:8px; flex-wrap:wrap; margin:12px 0">
        <el-select v-model="archiveSelection" multiple collapse-tags :placeholder="t('baseData.selectTerms')" style="width:260px">
          <el-option v-for="term in pagedRows" :key="term.id" :value="term.id" :label="term.name" />
        </el-select>
        <el-button :disabled="!archiveSelection.length" @click="archiveDialog?.open('terms', archiveSelection.map(id => ({ id })), true)">{{ t('baseData.archiveMany') }}</el-button>
        <el-button :disabled="!archiveSelection.length" @click="archiveDialog?.open('terms', archiveSelection.map(id => ({ id })), false)">{{ t('baseData.restoreMany') }}</el-button>
      </div>
      <div v-if="active === 'terms'" class="term-mobile-list">
        <article
          v-for="row in pagedRows"
          :key="row.id"
          :class="academicTermRowClass(row)"
        >
          <header>
            <div>
              <span>{{ row.code }}</span>
              <h3>{{ row.name }}</h3>
              <p>{{ row.academicYear }}</p>
            </div>
            <el-tag v-if="row.isCurrent" type="success">{{ t('baseData.current') }}</el-tag>
            <el-tag v-else-if="row.isArchived" type="info">{{ t('baseData.archived') }}</el-tag>
            <span v-else class="term-history-label">{{ t('baseData.historical') }}</span>
          </header>
          <footer v-if="canManage">
            <el-button
              v-if="!row.isCurrent && !row.isArchived"
              size="small"
              type="success"
              plain
              @click="setCurrentTerm(row)"
            >{{ t('baseData.setCurrent') }}</el-button>
            <el-button
              v-if="!row.isCurrent"
              size="small"
              :type="row.isArchived ? 'primary' : 'warning'"
              plain
              @click="toggleTermArchive(row)"
            >{{ row.isArchived ? t('baseData.unarchive') : t('baseData.archive') }}</el-button>
            <el-button size="small" @click="archiveDialog?.showHistory('terms', row.id)">{{ t('baseData.archiveHistory') }}</el-button>
            <el-button size="small" :disabled="row.isArchived" @click="openEdit(row)">{{ t('businessLabels.edit') }}</el-button>
            <el-button
              v-if="!row.isCurrent"
              size="small"
              type="danger"
              plain
              :disabled="active === 'terms' && row.isArchived" @click="remove(row)"
            >{{ t('businessLabels.delete') }}</el-button>
          </footer>
        </article>
      </div>

      <el-table
        v-loading="loading"
        :data="pagedRows"
        :row-class-name="termTableRowClass"
        class="data-table"
        :class="{ 'term-desktop-table': active === 'terms' }"
      >
        <el-table-column v-if="active === 'terms' && canManage" :label="t('baseData.archiveHistory')" width="110"><template #default="{ row }"><el-button link @click="archiveDialog?.showHistory('terms', row.id)">{{ t('baseData.viewHistory') }}</el-button></template></el-table-column>
        <el-table-column prop="code" :label="t('baseData.code')" min-width="130" />
        <el-table-column prop="name" :label="t('baseData.name')" min-width="180" />
        <el-table-column v-if="active === 'colleges'" prop="campusName" :label="t('baseData.parentCampus')" min-width="140" />
        <el-table-column v-if="active === 'majors'" prop="collegeName" :label="t('baseData.parentCollege')" min-width="150" />
        <el-table-column v-if="active === 'majors'" prop="degreeType" :label="t('baseData.degreeType')" min-width="120" />
        <el-table-column v-if="active === 'classes'" prop="majorName" :label="t('baseData.parentMajor')" min-width="170" />
        <el-table-column v-if="active === 'classes'" prop="grade" :label="t('businessLabels.grade')" width="90" />
        <el-table-column v-if="active === 'classes'" prop="counselorName" :label="t('baseData.counselor')" min-width="120">
          <template #default="{ row }">{{ row.counselorName || t('baseData.unassigned') }}</template>
        </el-table-column>
        <el-table-column v-if="active === 'terms'" prop="academicYear" :label="t('baseData.academicYear')" width="120" />
        <el-table-column v-if="active === 'terms'" :label="t('baseData.operationalStatus')" width="120">
          <template #default="{ row }">
            <el-tag v-if="row.isCurrent" type="success">{{ t('baseData.current') }}</el-tag>
            <el-tag v-else-if="row.isArchived" type="info">{{ t('baseData.archived') }}</el-tag>
            <span v-else>{{ t('baseData.historical') }}</span>
          </template>
        </el-table-column>
        <el-table-column v-if="active === 'buildings'" prop="campusName" :label="t('baseData.parentCampus')" min-width="140" />
        <el-table-column v-if="active === 'classrooms'" prop="buildingName" :label="t('businessLabels.building')" min-width="130" />
        <el-table-column v-if="active === 'classrooms'" prop="floor" :label="t('baseData.floor')" width="80"><template #default="{ row }">{{ t('baseData.floorNumber', { floor: row.floor }) }}</template></el-table-column>
        <el-table-column v-if="active === 'classrooms'" prop="capacity" :label="t('businessLabels.capacity')" width="90" />
        <el-table-column v-if="active === 'classrooms'" :label="t('baseData.venueNature')" min-width="180">
          <template #default="{ row }">{{ venueNatureLabel(row.teachingVenueNature) }}</template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="90">
          <template #default="{ row }">
            <span class="table-status" :class="{ off: !row.isEnabled }">{{ row.isEnabled ? t('baseData.enabled') : t('baseData.disabled') }}</span>
          </template>
        </el-table-column>
        <el-table-column
          v-if="canManage"
          :label="t('businessLabels.actions')"
          :width="active === 'terms' ? 280 : 150"
          fixed="right"
        >
          <template #default="{ row }">
            <template v-if="active === 'terms'">
              <el-button
                v-if="!row.isCurrent && !row.isArchived"
                link
                type="success"
                @click="setCurrentTerm(row)"
              >{{ t('baseData.setCurrent') }}</el-button>
              <el-button
                v-if="!row.isCurrent"
                link
                :type="row.isArchived ? 'primary' : 'warning'"
                @click="toggleTermArchive(row)"
              >{{ row.isArchived ? t('baseData.unarchive') : t('baseData.archive') }}</el-button>
            </template>
            <el-button link type="primary" :disabled="active === 'terms' && row.isArchived" @click="openEdit(row)">{{ t('businessLabels.edit') }}</el-button>
            <el-button
              v-if="active !== 'terms' || !row.isCurrent"
              link
              type="danger"
              :disabled="active === 'terms' && row.isArchived" @click="remove(row)"
            >{{ t('businessLabels.delete') }}</el-button>
          </template>
        </el-table-column>
        <template #empty><el-empty :description="t('baseData.empty')" /></template>
      </el-table>
      <el-pagination
        v-if="(serverPaged ? total : filteredRows.length) > pageSize"
        v-model:current-page="currentPage"
        v-model:page-size="pageSize"
        class="table-pagination"
        layout="total, sizes, prev, pager, next"
        :page-sizes="[20, 50, 100]"
        :total="serverPaged ? total : filteredRows.length"
        @current-change="() => { if (serverPaged) void load(false) }"
        @size-change="() => { if (serverPaged) void load(true) }"
      />
    </section>

    <el-dialog v-model="dialogVisible" :title="t(editingId ? 'baseData.editTitle' : 'baseData.addTitle', { title })" width="560px">
      <el-form label-position="top" class="entity-form">
        <div class="form-grid">
          <el-form-item :label="t('baseData.code')" required><el-input v-model="form.code" :placeholder="t('baseData.unique')" /></el-form-item>
          <el-form-item :label="t('baseData.name')" required><el-input v-model="form.name" /></el-form-item>
        </div>
        <el-form-item v-if="active === 'campuses'" :label="t('baseData.address')">
          <el-input v-model="form.description" />
        </el-form-item>
        <el-form-item v-if="active === 'colleges' || active === 'buildings'" :label="t('baseData.parentCampus')">
          <el-select v-model="form.campusId" clearable>
            <el-option v-for="item in references.campuses" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <el-form-item v-if="active === 'colleges'" :label="t('baseData.shortName')"><el-input v-model="form.shortName" /></el-form-item>
        <el-form-item v-if="active === 'majors'" :label="t('baseData.parentCollege')" required>
          <el-select v-model="form.collegeId">
            <el-option v-for="item in references.colleges" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <div v-if="active === 'majors'" class="form-grid">
          <el-form-item :label="t('baseData.degreeType')"><el-input v-model="form.degreeType" /></el-form-item>
          <el-form-item :label="t('baseData.schoolingYears')"><el-input-number v-model="form.schoolingYears" :min="1" :max="8" /></el-form-item>
        </div>
        <el-form-item v-if="active === 'classes'" :label="t('baseData.parentMajor')" required>
          <el-select v-model="form.majorId" filterable>
            <el-option v-for="item in references.majors" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <div v-if="active === 'classes'" class="form-grid">
          <el-form-item :label="t('businessLabels.grade')"><el-input-number v-model="form.grade" :min="2000" :max="2200" /></el-form-item>
          <el-form-item :label="t('baseData.counselorAccount')">
            <el-select v-model="form.counselorUserId" clearable filterable>
              <el-option
                v-for="item in references.counselors"
                :key="item.id"
                :label="`${item.displayName}${item.staffNumber ? ` · ${item.staffNumber}` : ''}`"
                :value="item.id"
              />
            </el-select>
          </el-form-item>
        </div>
        <template v-if="active === 'terms'">
          <div class="form-grid">
            <el-form-item :label="t('baseData.academicYear')"><el-input v-model="form.academicYear" /></el-form-item>
            <el-form-item :label="t('baseData.season')">
              <el-select v-model="form.season">
                <el-option :label="t('baseData.autumn')" value="Autumn" />
                <el-option :label="t('baseData.spring')" value="Spring" />
                <el-option :label="t('baseData.summer')" value="Summer" />
              </el-select>
            </el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('businessLabels.startDate')"><el-date-picker v-model="form.startDate" value-format="YYYY-MM-DD" /></el-form-item>
            <el-form-item :label="t('businessLabels.endDate')"><el-date-picker v-model="form.endDate" value-format="YYYY-MM-DD" /></el-form-item>
          </div>
          <el-form-item>
            <el-checkbox v-model="form.isCurrent" :disabled="form.isArchived">
              {{ t('baseData.setCurrentTerm') }}
            </el-checkbox>
            <span v-if="form.isArchived" class="field-help">{{ t('baseData.unarchiveFirst') }}</span>
          </el-form-item>
        </template>
        <el-form-item v-if="active === 'classrooms'" :label="t('baseData.parentBuilding')" required>
          <el-select v-model="form.buildingId">
            <el-option v-for="item in references.buildings" :key="item.id" :label="`${item.campusName} · ${item.name}`" :value="item.id" />
          </el-select>
        </el-form-item>
        <div v-if="active === 'classrooms'" class="form-grid">
          <el-form-item :label="t('businessLabels.capacity')"><el-input-number v-model="form.capacity" :min="1" :max="1000" /></el-form-item>
          <el-form-item :label="t('baseData.locatedFloor')"><el-input-number v-model="form.floor" :min="1" :max="99" /></el-form-item>
          <el-form-item :label="t('baseData.roomType')"><el-input v-model="form.roomType" /></el-form-item>
        </div>
        <el-form-item v-if="active === 'classrooms'" :label="t('baseData.teachingVenueNature')" required>
          <el-checkbox-group v-model="form.teachingVenueNatures">
            <el-checkbox v-for="item in venueNatureOptions" :key="item.value" :value="item.value">{{ item.label }}</el-checkbox>
          </el-checkbox-group>
        </el-form-item>
        <el-form-item v-if="active === 'classrooms'" :label="t('baseData.equipment')"><el-input v-model="form.equipment" /></el-form-item>
        <div class="form-grid compact">
          <el-form-item :label="t('baseData.sort')"><el-input-number v-model="form.sortOrder" :min="0" /></el-form-item>
          <el-form-item :label="t('businessLabels.status')"><el-switch v-model="form.isEnabled" :active-text="t('businessLabels.enabled')" :inactive-text="t('baseData.disabled')" /></el-form-item>
        </div>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">{{ t('businessLabels.cancel') }}</el-button>
        <el-button type="primary" @click="save">{{ t('businessLabels.save') }}</el-button>
      </template>
    </el-dialog>
  </div>
<CustomExportDialog ref="exportDialog" @export="exportRows" />
<ArchiveDialog ref="archiveDialog" @changed="archiveSelection = []; load()" />
</template>
