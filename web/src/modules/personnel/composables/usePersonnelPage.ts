import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import TeacherActivationDialog from '../components/TeacherActivationDialog.vue'
import { useI18n } from 'vue-i18n'
import ArchiveDialog from '../../../components/ArchiveDialog.vue'
import { computed, h, onMounted, reactive, ref, watch, useTemplateRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import http, { apiErrorMessage } from '../../../api/http'
import { downloadApiFile, importExcel } from '../../../api/excel'
import { useAuthStore } from '../../../stores/auth'
import { splitSpecialTags, defaultNationality, isChineseNationality } from '../../../data/studentIdentityOptions'
import { registryFilters, type Registry } from '../registryFilters'

interface PageResult {
  items: any[]
  total: number
  page: number
  pageSize: number
}

export function usePersonnelPage() {
  const { t } = useI18n()

  const auth = useAuthStore()
  const route = useRoute()
  const router = useRouter()
  const active = computed<Registry>(() =>
    route.meta.registry === 'students' ? 'students' : 'teachers',
  )
  const loading = ref(false)
  const importing = ref(false)
  const fileInput = useTemplateRef<HTMLInputElement>("fileInput")
  const rows = ref<any[]>([])
  const total = ref(0)
  const dialogVisible = ref(false)
  const activation = ref<InstanceType<typeof TeacherActivationDialog>>()
  const editingId = ref('')
  const colleges = ref<any[]>([])
  const majors = ref<any[]>([])
  const classes = ref<any[]>([])
  const archiveDialog = ref<InstanceType<typeof ArchiveDialog>>()
  const archiveSelection = ref<any[]>([])
  const query = reactive({
    isArchived: false as boolean | undefined,
    page: 1,
    pageSize: 20,
    keyword: '',
    collegeId: undefined as string | undefined,
    majorId: undefined as string | undefined,
    classId: undefined as string | undefined,
    enrollmentYear: undefined as number | undefined,
    status: undefined as string | undefined,
  })
  const form = reactive<Record<string, any>>({})
  const canManage = computed(() =>
    auth.user?.roles.some((role) =>
      ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'].includes(role),
    ) ?? false,
  )
  const canExport = computed(() =>
    auth.user?.roles.some((role) =>
      ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor'].includes(role),
    ) ?? false,
  )
  const scopedCollegeId = computed(() =>
    auth.user?.roles.some((role) => ['CollegeAdmin', 'Counselor'].includes(role))
      ? auth.user.collegeId
      : undefined,
  )
  const availableColleges = computed(() =>
    scopedCollegeId.value
      ? colleges.value.filter((item) => item.id === scopedCollegeId.value)
      : colleges.value,
  )
  const availableMajors = computed(() =>
    scopedCollegeId.value
      ? majors.value.filter((item) => item.collegeId === scopedCollegeId.value)
      : majors.value,
  )
  const availableClasses = computed(() => {
    const majorIds = new Set(availableMajors.value.map((item) => item.id))
    return classes.value.filter((item) => majorIds.has(item.majorId))
  })
  const pageTitle = computed(() => t(active.value === 'teachers' ? 'personnel.teachers' : 'personnel.students'))
  const numberLabel = computed(() => t(active.value === 'teachers' ? 'businessLabels.employeeNumber' : 'businessLabels.studentNumber'))
  const filteredMajors = computed(() =>
    query.collegeId
      ? availableMajors.value.filter((item) => item.collegeId === query.collegeId)
      : availableMajors.value,
  )
  const filteredClasses = computed(() => {
    if (query.majorId) {
      return availableClasses.value.filter((item) => item.majorId === query.majorId)
    }
    if (query.collegeId) {
      const majorIds = new Set(
        availableMajors.value
          .filter((item) => item.collegeId === query.collegeId)
          .map((item) => item.id),
      )
      return availableClasses.value.filter((item) => majorIds.has(item.majorId))
    }
    return availableClasses.value
  })
  const formClasses = computed(() => availableClasses.value)

  const genderLabels = computed<Record<string, string>>(() => ({
    Unknown: t('personnel.unknown'), Male: t('personnel.male'), Female: t('personnel.female'),
  }))
  const teacherStatusLabels = computed<Record<string, string>>(() => ({
    Active: t('personnel.activeTeacher'), OnLeave: t('personnel.onLeave'), Retired: t('personnel.retired'), Departed: t('personnel.departed'),
  }))
  const studentStatusLabels = computed<Record<string, string>>(() => ({
    Active: t('personnel.activeStudent'), Suspended: t('personnel.suspended'), Retained: t('statusChangeImpact.retained'), Graduated: t('personnel.graduated'), Withdrawn: t('personnel.withdrawn'),
  }))

  function resetForm(row?: any) {
    Object.keys(form).forEach((key) => delete form[key])
    if (active.value === 'teachers') {
      Object.assign(form, {
        teacherNumber: '',
        name: '',
        gender: 'Unknown',
        collegeId: scopedCollegeId.value,
        title: '',
        status: 'Active',
        hireDate: '',
        isExternal: false,
        phone: '',
        email: '',
        notes: '',
      }, row ?? {})
    } else {
      const currentYear = new Date().getFullYear()
      Object.assign(form, {
        studentNumber: '',
        name: '',
        gender: 'Unknown',
        administrativeClassId: undefined,
        enrollmentYear: currentYear,
        enrollmentDate: `${currentYear}-09-01`,
        status: 'Active',
        dateOfBirth: '',
        englishName: '',
        idCardNumber: '',
        nationality: defaultNationality,
        ethnicity: '',
        politicalStatus: '',
        nativePlace: '',
        householdAddress: '',
        currentAddress: '',
        postalCode: '',
        phone: '',
        email: '',
        qq: '',
        weChat: '',
        emergencyContactName: '',
        emergencyContactRelationship: '',
        emergencyContactPhone: '',
        specialTags: '',
        specialNeeds: '',
        biography: '',
        notes: '',
      }, row ?? {})
      form.nationality ||= defaultNationality
      form.specialTags = splitSpecialTags(form.specialTags)
      clearChinaOnlyFields()
    }
  }

  const isChinese = () => isChineseNationality(form.nationality)

  function clearChinaOnlyFields() {
    if (active.value !== 'students') return
    if (isChineseNationality(form.nationality)) return
    form.ethnicity = ''
    form.politicalStatus = ''
    form.nativePlace = ''
  }

  watch(() => form.nationality, () => {
    clearChinaOnlyFields()
  })

  let listRequest = 0
  async function load() {
    const request = ++listRequest
    archiveSelection.value = []
    loading.value = true
    try {
      const params = { page: query.page, pageSize: query.pageSize, ...registryFilters(active.value, query) }
      const { data } = await http.get<PageResult>(`/personnel/${active.value}`, { params })
      if (request !== listRequest) return
      rows.value = data.items
      total.value = data.total
    } catch (error) {
      if (request === listRequest) ElMessage.error(apiErrorMessage(error))
    } finally {
      if (request === listRequest) loading.value = false
    }
  }

  async function loadReferences() {
    const [collegeRes, majorRes, classRes] = await Promise.all([
      http.get('/base-data/colleges'),
      http.get('/base-data/majors'),
      http.get('/base-data/classes'),
    ])
    colleges.value = collegeRes.data
    majors.value = majorRes.data
    classes.value = classRes.data
    if (scopedCollegeId.value) query.collegeId = scopedCollegeId.value
  }

  function resetFilters() {
    Object.assign(query, {
      isArchived: false,
      page: 1,
      keyword: '',
      collegeId: scopedCollegeId.value,
      majorId: undefined,
      classId: undefined,
      enrollmentYear: undefined,
      status: undefined,
    })
    load()
  }

  async function downloadTemplate() {
    try {
      await downloadApiFile(
        `/personnel/${active.value}/template`,
        t('personnel.templateFile', { title: pageTitle.value }),
      )
    } catch (error) {
      ElMessage.error(apiErrorMessage(error))
    }
  }

  const exportDialog = useTemplateRef<InstanceType<typeof CustomExportDialog>>("exportDialog")
  async function openExportDialog() {
    try {
      const { data } = await http.get<string[]>(`/personnel/${active.value}/export-columns`)
      exportDialog.value?.open(data, pageTitle.value)
    } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  }

  async function exportRows(columns: number[], filename: string, format: string) {
    try {
      await downloadApiFile(
        `/personnel/${active.value}/export`,
        `${pageTitle.value}.xlsx`,
        { params: { ...registryFilters(active.value, query), columns: columns.join(','), format } },
        filename,
      )
      ElMessage.success(t('personnel.exported', { title: pageTitle.value }))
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
      const path = `/personnel/${active.value}/import`
      const preview = (await importExcel(path, file, true)).data
      const confirmed = await ElMessageBox.confirm(
        t('personnel.previewImport', { created: preview.created, updated: preview.updated, total: preview.total }),
        t('personnel.confirmImport'),
        { type: 'warning', confirmButtonText: t('personnel.importNow'), cancelButtonText: t('businessLabels.cancel') },
      ).then(() => true).catch(() => false)
      if (!confirmed) return
      const { data } = await importExcel(path, file)
      ElMessage.success(t('personnel.imported', { created: data.created, updated: data.updated }))
      await load()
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
    const number = active.value === 'teachers' ? form.teacherNumber : form.studentNumber
    if (!number?.trim() || !form.name?.trim()) {
      ElMessage.warning(t('personnel.requiredName', { number: numberLabel.value }))
      return
    }
    try {
      const path = `/personnel/${active.value}`
      const payload = active.value === 'students'
        ? { ...form, specialTags: (form.specialTags ?? []).join('，') }
        : form
      if (editingId.value) await http.put(`${path}/${editingId.value}`, payload)
      else await http.post(path, payload)
      ElMessage.success(editingId.value ? t('personnel.updated') : t('personnel.created'))
      dialogVisible.value = false
      await load()
    } catch (error) {
      ElMessage.error(apiErrorMessage(error))
    }
  }

  async function remove(row: any) {
    try {
      await ElMessageBox.confirm(
        t('personnel.deleteConfirm', { name: row.name, title: pageTitle.value }),
        t('personnel.deleteTitle'),
        { type: 'warning', confirmButtonText: t('businessLabels.delete'), cancelButtonText: t('businessLabels.cancel') },
      )
      await http.delete(`/personnel/${active.value}/${row.id}`)
      ElMessage.success(t('personnel.deleted'))
      await load()
    } catch (error: any) {
      if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
    }
  }

  async function issueStudentTicket(row: any) {
    try {
      const { data } = await http.post(`/student-activation-tickets/${row.id}`)
      await ElMessageBox.alert(h('div', [
        h('p', t('auth.activation.ticketDelivery')),
        h('textarea', { value: data.ticket, readonly: true, rows: 5, style: 'width:100%;resize:vertical;overflow-wrap:anywhere' }),
      ]), t('auth.activation.ticket'), {
        confirmButtonText: t('auth.activation.ticketAcknowledged'),
      })
    } catch (error) {
      if (error !== 'confirm' && error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
    }
  }

  function viewTimetable(teacher: any) {
    router.push({ name: 'teacher-timetable', params: { teacherId: teacher.id } })
  }

  onMounted(async () => {
    await Promise.all([loadReferences(), load()])
  })

  watch(active, async () => {
    resetFilters()
  })

  return {
    t, active, loading, importing, rows, total, dialogVisible, activation, editingId,
    archiveDialog, archiveSelection, query, form, canManage, canExport, scopedCollegeId,
    availableColleges, pageTitle, numberLabel, filteredMajors, filteredClasses, formClasses,
    genderLabels, teacherStatusLabels, studentStatusLabels, isChinese, load, resetFilters,
    downloadTemplate, openExportDialog, exportRows, chooseImportFile, handleImport,
    openCreate, openEdit, save, remove, issueStudentTicket, viewTimetable,
  }
}
