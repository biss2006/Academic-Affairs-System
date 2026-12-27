<script setup lang="ts">
import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import CourseEditor from '../components/CourseEditor.vue'
import { useCursorPaging } from '../../../composables/useCursorPaging'
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
import ArchiveDialog from '../../../components/ArchiveDialog.vue'
import { computed, onMounted, reactive, ref } from 'vue'
import { Document, Download, Plus, Refresh, Search, Upload } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../../../api/http'
import { downloadApiFile, importExcel } from '../../../api/excel'
import { useAuthStore } from '../../../stores/auth'

const auth = useAuthStore()
const loading = ref(false)
type CourseRow = NonNullable<Parameters<InstanceType<typeof CourseEditor>['open']>[0]> & {
  isArchived: boolean
  prerequisites?: { code: string }[]
}
const rows = ref<CourseRow[]>([])
const total = ref(0)
function editCourse(id: string) {
  const course = rows.value.find(item => item.id === id)
  if (course) editor.value?.open(course)
}

const colleges = ref<any[]>([])
const categories = ref<any[]>([])
const courseOptions = ref<any[]>([])
const editor = ref<InstanceType<typeof CourseEditor>>()
const importing = ref(false)
const importInput = ref<HTMLInputElement>()
const archiveDialog = ref<InstanceType<typeof ArchiveDialog>>()
const archiveSelection = ref<any[]>([])
const query = reactive({
  isArchived: false as boolean | undefined,
  page: 1,
  pageSize: 20,
  keyword: '',
  collegeId: undefined as string | undefined,
  categoryId: undefined as string | undefined,
  nature: undefined as string | undefined,
  isEnabled: undefined as boolean | undefined,
})
const { cursors, nextCursor, hasMore, nextPage, previousPage, resetCursor } = useCursorPaging(query, loading, load)

const canManage = computed(() =>
  auth.user?.roles.some((role) =>
    ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'].includes(role),
  ) ?? false,
)
const isCollegeAdmin = computed(() => auth.user?.roles.includes('CollegeAdmin') ?? false)
const scopedCollegeId = computed(() =>
  isCollegeAdmin.value ? auth.user?.collegeId : undefined,
)
const availableColleges = computed(() =>
  scopedCollegeId.value
    ? colleges.value.filter((item) => item.id === scopedCollegeId.value)
    : colleges.value,
)
const formColleges = computed(() =>
  availableColleges.value,
)
const natureLabels = computed<Record<string, string>>(() => ({
  GeneralRequired: t('courses.generalRequired'),
  MajorRequired: t('courses.majorRequired'),
  MajorElective: t('courses.majorElective'),
  GeneralElective: t('courses.generalElective'),
  Practice: t('courses.practice'),
}))
const assessmentLabels = computed<Record<string, string>>(() => ({
  Examination: t('courses.examination'),
  Assessment: t('courses.assessment'),
}))
const gradeEvaluationLabels = computed<Record<string, string>>(() => ({
  Percentage: t('courses.percentage'),
  PassFail: t('courses.passFail'),
  LetterGrade: t('courses.letterGrade'),
}))
const collegeNatureLabels = computed(() => {
  if (!isCollegeAdmin.value) return natureLabels.value
  return Object.fromEntries(
    Object.entries(natureLabels.value).filter(([value]) =>
      ['MajorRequired', 'MajorElective', 'Practice'].includes(value),
    ),
  )
})
const maintenanceScope = computed(() =>
  isCollegeAdmin.value
    ? t('courses.collegeScope', { college: formColleges.value[0]?.name ?? t('courses.collegeFallback') })
    : t('courses.allScope'),
)
function canManageRow(row: any) {
  return row.canManage === true
}

async function load() {
  archiveSelection.value = []
  loading.value = true
  try {
    const response = await http.get('/courses', {
      params: {
        cursor: cursors.value.at(-1),
        pageSize: query.pageSize,
        ...courseFilters(),
      },
    })
    const { data } = response
    rows.value = data.items
    total.value = Number(data.total ?? 0)
    hasMore.value = data.hasMore
    nextCursor.value = data.nextCursor
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function resetFilters() {
  Object.assign(query, {
    isArchived: false,
    page: 1,
    keyword: '',
    collegeId: scopedCollegeId.value,
    categoryId: undefined,
    nature: undefined,
    isEnabled: undefined,
  })
  resetCursor()
  await load()
}

function courseFilters() {
  return {
    isArchived: query.isArchived,
    keyword: query.keyword || undefined,
    collegeId: query.collegeId,
    categoryId: query.categoryId,
    nature: query.nature,
    isEnabled: query.isEnabled,
  }
}

async function downloadTemplate() {
  try {
    await downloadApiFile('/courses/template', t('courses.templateFile'))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

const exportDialog = ref<InstanceType<typeof CustomExportDialog>>()
async function openExportDialog() {
  try {
    const { data } = await http.get<string[]>('/courses/export-columns')
    exportDialog.value?.open(data, t('courses.title'))
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function exportRows(columns: number[], filename: string, format: string) {
  try {
    await downloadApiFile(
      '/courses/export',
      t('courses.exportFile'),
      { params: { ...courseFilters(), columns: columns.join(','), format } },
      filename,
    )
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

function chooseImportFile() {
  importInput.value?.click()
}

async function handleImport(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (!file) return
  importing.value = true
  try {
    const preview = (await importExcel('/courses/import', file, true)).data
    const confirmed = await ElMessageBox.confirm(
      t('courses.importConfirm', { created: preview.created, updated: preview.updated, total: preview.total }),
      t('courses.confirmImport'),
      { type: 'warning', confirmButtonText: t('courses.import'), cancelButtonText: t('courses.cancel') },
    ).then(() => true).catch(() => false)
    if (!confirmed) return
    const { data } = await importExcel('/courses/import', file)
    ElMessage.success(
      t('courses.imported', { created: data.created, updated: data.updated, total: data.total }),
    )
    resetCursor()
    await load()
    courseOptions.value = (await http.get('/courses/options')).data
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    importing.value = false
  }
}

async function refreshCourses() {
  await load()
  try {
    courseOptions.value = (await http.get('/courses/options')).data
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

async function remove(row: any) {
  try {
    await ElMessageBox.confirm(
      t('courses.deleteConfirm', { name: row.name }),
      t('courses.deleteTitle'),
      { type: 'warning', confirmButtonText: t('courses.delete'), cancelButtonText: t('courses.cancel') },
    )
    await http.delete(`/courses/${row.id}`)
    ElMessage.success(t('courses.deleted'))
    await load()
  } catch (error: any) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  }
}

onMounted(async () => {
  const [collegeRes, categoryRes, courseRes] = await Promise.all([
    http.get('/base-data/colleges'),
    http.get('/base-data/course-categories'),
    http.get('/courses/options'),
  ])
  colleges.value = collegeRes.data
  categories.value = categoryRes.data
  courseOptions.value = courseRes.data
  if (scopedCollegeId.value) query.collegeId = scopedCollegeId.value
  await load()
})
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.courseCatalogue') }}</span>
        <h2>{{ t('courses.title') }}</h2>
        <p>{{ t('courses.description') }}</p>
      </div>
      <div class="page-actions">
        <el-button :icon="Download" @click="openExportDialog">{{ t('courses.export') }}</el-button>
        <el-button v-if="canManage" type="primary" :icon="Plus" @click="editor?.open()">{{ t('courses.newCourse') }}</el-button>
      </div>
    </section>

    <section class="course-ledger">
      <div class="ledger-label">
        <span>{{ t('courses.visible') }}</span>
        <b>{{ total }}</b>
        <small>{{ t('courses.coursesUnit') }}</small>
      </div>
      <div class="ledger-rule">
        <span>{{ t('courses.scope') }}</span>
        <b>{{ maintenanceScope }}</b>
        <small>{{ isCollegeAdmin ? t('courses.collegeScopeHint') : t('courses.schoolScopeHint') }}</small>
      </div>
    </section>

    <section class="data-card">
      <div class="filter-bar">
        <el-input
          v-model="query.keyword"
          :prefix-icon="Search"
          clearable
          :placeholder="t('courses.searchPlaceholder')"
          @keyup.enter="resetCursor(); load()"
        />
        <el-select
          v-model="query.collegeId"
          :clearable="!scopedCollegeId"
          :disabled="Boolean(scopedCollegeId)"
          :placeholder="scopedCollegeId ? t('courses.ownCollege') : t('courses.allColleges')"
        >
          <el-option v-for="item in availableColleges" :key="item.id" :label="item.name" :value="item.id" />
        </el-select>
        <el-select v-model="query.categoryId" clearable :placeholder="t('courses.allCategories')">
          <el-option v-for="item in categories" :key="item.id" :label="item.name" :value="item.id" />
        </el-select>
        <el-select v-model="query.nature" clearable :placeholder="t('courses.allNatures')">
          <el-option v-for="(label, value) in natureLabels" :key="value" :label="label" :value="value" />
        </el-select>
        <el-select v-model="query.isArchived" clearable :placeholder="t('courses.allArchives')">
          <el-option :label="t('courses.unarchived')" :value="false" /><el-option :label="t('courses.archived')" :value="true" />
        </el-select>
        <el-select v-model="query.isEnabled" clearable :placeholder="t('businessLabels.allStatus')">
          <el-option :label="t('businessLabels.enabled')" :value="true" />
          <el-option :label="t('courses.disabled')" :value="false" />
        </el-select>
        <el-button type="primary" @click="resetCursor(); load()">{{ t('businessLabels.search') }}</el-button>
        <el-button :icon="Refresh" @click="resetFilters">{{ t('businessLabels.reset') }}</el-button>
      </div>
      <div class="table-toolbar">
        <template v-if="canManage">
          <el-button :icon="Document" @click="downloadTemplate">{{ t('businessLabels.downloadTemplate') }}</el-button>
          <el-button :icon="Upload" :loading="importing" @click="chooseImportFile">{{ t('courses.excelImport') }}</el-button>
          <input
            ref="importInput"
            class="visually-hidden"
            type="file"
            accept=".xlsx"
            @change="handleImport"
          />
        </template>
        <span>{{ t('courses.exportHint', { total }) }}</span>
      </div>

      <div v-if="canManage" style="display:flex; gap:8px; flex-wrap:wrap; margin:12px 0">
        <el-button :disabled="!archiveSelection.length" @click="archiveDialog?.open('courses', archiveSelection, true)">{{ t('courses.archiveMany') }}</el-button>
        <el-button :disabled="!archiveSelection.length" @click="archiveDialog?.open('courses', archiveSelection, false)">{{ t('courses.restoreMany') }}</el-button>
        <span>{{ t('courses.selectedCount', { count: archiveSelection.length }) }}</span>
      </div>
      <el-table v-loading="loading" :data="rows" class="data-table course-table" @selection-change="archiveSelection = $event">
        <el-table-column v-if="canManage" type="selection" width="44" :selectable="canManageRow" />
        <el-table-column :label="t('courses.archiveStatus')" width="110"><template #default="{ row }"><el-tag :type="row.isArchived ? 'info' : 'success'">{{ row.isArchived ? t('courses.archived') : t('courses.unarchived') }}</el-tag></template></el-table-column>
        <el-table-column :label="t('courses.code')" width="130">
          <template #default="{ row }"><span class="course-code">{{ row.code }}</span></template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.courseName')" min-width="210">
          <template #default="{ row }">
            <div class="course-name">
              <b>{{ row.name }}</b>
              <span>{{ row.englishName || '—' }}</span>
            </div>
          </template>
        </el-table-column>
        <el-table-column prop="collegeName" :label="t('courses.college')" min-width="145" />
        <el-table-column :label="t('courses.category')" width="105">
          <template #default="{ row }">
            <span class="course-category">{{ row.categoryName || t('courses.uncategorized') }}</span>
          </template>
        </el-table-column>
        <el-table-column :label="t('courses.nature')" width="105">
          <template #default="{ row }">{{ natureLabels[row.nature] }}</template>
        </el-table-column>
        <el-table-column :label="t('courses.creditHours')" width="120">
          <template #default="{ row }">{{ t('courses.creditsAndHours', { credits: row.credits, hours: row.totalHours }) }}</template>
        </el-table-column>
        <el-table-column :label="t('courses.hoursComposition')" width="135">
          <template #default="{ row }">{{ t('courses.hoursBreakdown', { lecture: row.lectureHours, practice: row.practiceHours }) }}</template>
        </el-table-column>
        <el-table-column :label="t('courses.assessmentLabel')" width="80">
          <template #default="{ row }">{{ assessmentLabels[row.assessmentMethod] }}</template>
        </el-table-column>
        <el-table-column :label="t('courses.evaluation')" width="135">
          <template #default="{ row }">{{ gradeEvaluationLabels[row.gradeEvaluationMethod] }}</template>
        </el-table-column>
        <el-table-column :label="t('courses.prerequisites')" min-width="180">
          <template #default="{ row }">
            <span v-if="row.prerequisites?.length" class="prerequisite-list">
              {{ row.prerequisites.map((item: any) => item.code).join('、') }}
            </span>
            <span v-else>—</span>
          </template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="85">
          <template #default="{ row }">
            <span class="table-status" :class="{ off: !row.isEnabled }">{{ row.isEnabled ? t('courses.enabled') : t('courses.disabled') }}</span>
          </template>
        </el-table-column>
        <el-table-column v-if="canManage" :label="t('businessLabels.actions')" width="270" fixed="right">
          <template #default="{ row }">
            <template v-if="canManageRow(row)">
              <el-button link type="warning" @click="archiveDialog?.open('courses', [{ id: row.id }], !row.isArchived)">{{ row.isArchived ? t('courses.restore') : t('courses.archive') }}</el-button>
            <el-button link @click="archiveDialog?.showHistory('courses', row.id)">{{ t('courses.archiveHistory') }}</el-button>
            <el-button link type="primary" :disabled="row.isArchived" @click="editCourse(row.id)">{{ t('businessLabels.edit') }}</el-button>
              <el-button link type="danger" :disabled="row.isArchived" @click="remove(row)">{{ t('businessLabels.delete') }}</el-button>
            </template>
            <span v-else class="muted-action">{{ t('courses.schoolOnly') }}</span>
          </template>
        </el-table-column>
        <template #empty><el-empty :description="t('courses.empty')" /></template>
      </el-table>
      <div class="pagination-bar">
        <span>{{ t('courses.total', { count: total }) }}</span>
        <div v-if="cursors.length || hasMore" class="cursor-pager">
          <el-button :disabled="!cursors.length || loading" @click="previousPage">{{ t('businessLabels.previous') }}</el-button>
          <span>{{ t('courses.page', { page: query.page }) }}</span>
          <el-button type="primary" :disabled="!hasMore || loading" @click="nextPage">{{ t('businessLabels.next') }}</el-button>
        </div>
      </div>
    </section>

    <CourseEditor
      v-if="canManage"
      ref="editor"
      :categories="categories"
      :course-options="courseOptions"
      :form-colleges="formColleges"
      :scoped-college-id="scopedCollegeId"
      :is-college-admin="isCollegeAdmin"
      :college-nature-labels="collegeNatureLabels"
      :assessment-labels="assessmentLabels"
      :grade-evaluation-labels="gradeEvaluationLabels"
      @saved="refreshCourses"
    />
  </div>
<ArchiveDialog ref="archiveDialog" @changed="load()" />
  <CustomExportDialog ref="exportDialog" @export="exportRows" />
</template>
