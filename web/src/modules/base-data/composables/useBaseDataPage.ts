import { useI18n } from 'vue-i18n'
import ArchiveDialog from '../../../components/ArchiveDialog.vue'
import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import { computed, onMounted, onUnmounted, reactive, ref, watch, useTemplateRef } from 'vue'
import { useVenueNatures, venueNatureValue } from '../composables/useVenueNatures'
import { useRoute } from 'vue-router'
import http, { apiErrorMessage } from '../../../api/http'
import { downloadApiFile, importExcel } from '../../../api/excel'
import { useAuthStore } from '../../../stores/auth'
import { academicTermRowClass } from '../../../utils/academicTerms'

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

export function useBaseDataPage() {
  const { t } = useI18n()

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
      kicker: t('baseData.sections.organization'),
      description: t('baseData.organizationDescription'),
      kinds: ['campuses', 'colleges', 'majors', 'classes'] as Kind[],
    },
    terms: {
      title: t('baseData.academicTerms'),
      kicker: t('baseData.sections.calendar'),
      description: t('baseData.termDescription'),
      kinds: ['terms'] as Kind[],
    },
    facilities: {
      title: t('baseData.facilities'),
      kicker: t('baseData.sections.facilities'),
      description: t('baseData.facilitiesDescription'),
      kinds: ['buildings', 'classrooms'] as Kind[],
    },
    'course-categories': {
      title: t('baseData.category'),
      kicker: t('baseData.sections.taxonomy'),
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
  const fileInput = useTemplateRef<HTMLInputElement>("fileInput")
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
  const { venueNatureOptions, venueNatureLabel } = useVenueNatures()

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
      const value = venueNatureValue(row?.teachingVenueNature ?? 1)
      form.teachingVenueNatures = venueNatureOptions.value
        .filter((item) => (value & item.value) !== 0)
        .map((item) => item.value)
    }
  }

  let listRequest = 0
  async function load(resetPage = true) {
    const request = ++listRequest
    archiveSelection.value = []
    loading.value = true
    if (resetPage) currentPage.value = 1
    try {
      const response = await http.get(`/base-data/${active.value}`, {
        params: serverPaged.value
          ? {
              page: currentPage.value,
              pageSize: pageSize.value,
              ...listParams(),
            }
          : undefined,
      })
      if (request !== listRequest) return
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
      if (request === listRequest) ElMessage.error(apiErrorMessage(error))
    } finally {
      if (request === listRequest) loading.value = false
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

  const exportDialog = useTemplateRef<InstanceType<typeof CustomExportDialog>>("exportDialog")

  async function openExportDialog() {
    try {
      const { data } = await http.get<string[]>(`/base-data/${active.value}/export-columns`)
      exportDialog.value?.open(data, title.value)
    } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  }

  function listParams() {
    return active.value === 'classes'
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
  }

  async function exportRows(columns: number[], filename: string, format: string) {
    try {
      await downloadApiFile(
        `/base-data/${active.value}/export`,
        `${title.value}.xlsx`,
        { params: { ...listParams(), columns: columns.join(','), format } },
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

  onUnmounted(() => {
    listRequest++
    clearTimeout(keywordTimer)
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
      await changeTab()
    },
  )

  return {
    t, group, tabs, active, rows, loading, importing, dialogVisible, editingId, keyword,
    archiveDialog, archiveSelection, archiveFilter, references, form, listFilters, title, canManage,
    filteredRows, filteredMajors, filteredBuildings, currentPage, pageSize, total, serverPaged,
    pagedRows, venueNatureOptions, venueNatureLabel, load, changeTab, downloadTemplate,
    openExportDialog, exportRows, chooseImportFile, handleImport, openCreate, openEdit, save, remove,
    termTableRowClass, setCurrentTerm, toggleTermArchive,
  }
}
