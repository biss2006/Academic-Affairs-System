<script setup lang="ts">
import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { Download, Refresh } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../../../api/http'
import { downloadApiFile } from '../../../api/excel'
import { academicTermLabel, academicTermOptionClass, defaultAcademicTermId } from '../../../utils/academicTerms'
import { useAuthStore } from '../../../stores/auth'

const loading = ref(false)
const detailLoading = ref(false)
const terms = ref<any[]>([])
const tasks = ref<any[]>([])
const search = ref('')
const isSuperAdmin = computed(() => useAuthStore().user?.roles?.includes('SuperAdmin') ?? false)
const filteredTasks = computed(() => {
  const query = search.value.trim().toLowerCase()
  return query ? tasks.value.filter(task => [task.courseCode, task.courseName, task.taskNumber, task.taskName].some(value => String(value ?? '').toLowerCase().includes(query))) : tasks.value
})
const selectedTask = ref<any>(null)
const roster = ref<any>(null)
const termId = ref<string>()
const { locale, t } = useI18n()
const moodleStudentSync = ref(false)
const moodleAvailable = ref(false)
const moodleTeacherSync = ref(false)
const syncingMoodle = ref(false)
const moodleExportDialog = ref(false)
const moodleCourseShortName = ref('')
const moodleGroupName = ref('')
const moodleIncludeTeachers = ref(false)
const moodleTeacherRole = ref('teacher')
const exportingMoodle = ref(false)

async function createMoodleCourse() {
  if (!selectedTask.value) return
  const taskId = selectedTask.value.id
  try {
    await ElMessageBox.confirm(t('moodle.createConfirm'), t('moodle.create'), { type: 'warning' })
    syncingMoodle.value = true
    await http.post(`/moodle-courses/teaching-tasks/${taskId}`)
    ElMessage.success(t('moodle.created'))
    await loadTasks()
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  } finally { syncingMoodle.value = false }
}

async function syncMoodleTeachers() {
  if (!selectedTask.value) return
  const taskId = selectedTask.value.id
  try {
    await ElMessageBox.confirm(t('moodle.syncConfirm'), t('moodle.syncTeachers'), { type: 'warning' })
    syncingMoodle.value = true
    await http.post(`/moodle-courses/teaching-tasks/${taskId}/teachers`)
    ElMessage.success(t('moodle.syncSuccess'))
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  } finally { syncingMoodle.value = false }
}

async function copyMoodleCourse() {
  if (!selectedTask.value) return
  const taskId = selectedTask.value.id
  try {
    const answer = await ElMessageBox.prompt(t('moodle.teacherCopyHint'), t('moodle.copy'), { inputPattern: /^[1-9]\d*$/, inputErrorMessage: t('moodle.invalidTemplate') })
    syncingMoodle.value = true
    await http.post(`/moodle-courses/teaching-tasks/${taskId}/copy`, { templateId: Number(answer.value) })
    ElMessage.success(t('moodle.copied'))
    await loadTasks()
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  } finally { syncingMoodle.value = false }
}

async function syncMoodleStudents() {
  if (!selectedTask.value) return
  const taskId = selectedTask.value.id
  try {
    await ElMessageBox.confirm(t('moodle.studentsConfirm'), t('moodle.students'), { type: 'warning' })
    syncingMoodle.value = true
    const result = await http.post(`/moodle-courses/teaching-tasks/${taskId}/students`)
    ElMessage.success(t('moodle.studentsDone', { count: result.data.count }))
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  } finally { syncingMoodle.value = false }
}
let rosterRequest = 0

let taskRequest = 0
async function loadTasks() {
  const request = ++taskRequest
  loading.value = true
  try {
    const tasksResponse = (await http.get('/course-selections/my-teaching-tasks', {
      params: { academicTermId: termId.value || undefined },
    })).data
    if (request !== taskRequest) return
    tasks.value = tasksResponse
    const preferred = tasks.value.find((item: any) => item.id === selectedTask.value?.id)
      ?? tasks.value[0]
    if (preferred) await selectTask(preferred)
    else {
      rosterRequest++
      selectedTask.value = null
      roster.value = null
      detailLoading.value = false
    }
  } catch (error) {
    if (request === taskRequest) ElMessage.error(apiErrorMessage(error))
  } finally {
    if (request === taskRequest) loading.value = false
  }
}

async function selectTask(task: any) {
  const request = ++rosterRequest
  selectedTask.value = task
  roster.value = null
  detailLoading.value = true
  try {
    const response = await http.get(`/course-selections/teaching-tasks/${task.id}/roster`)
    if (request === rosterRequest) roster.value = response.data
  } catch (error) {
    if (request === rosterRequest) ElMessage.error(apiErrorMessage(error))
  } finally {
    if (request === rosterRequest) detailLoading.value = false
  }
}

const exportDialog = ref<InstanceType<typeof CustomExportDialog>>()
const exportTask = ref<any>()
async function openExportDialog() {
  if (!selectedTask.value) return
  const task = selectedTask.value
  try {
    const { data } = await http.get<string[]>('/course-selections/teaching-tasks/roster/export-columns')
    exportTask.value = task
    exportDialog.value?.open(data, t('teacherRoster.exportFilename', { number: task.taskNumber }))
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function exportRoster(columns: number[], filename: string, format: string) {
  if (!exportTask.value) return
  try { await downloadApiFile(`/course-selections/teaching-tasks/${exportTask.value.id}/roster/export.xlsx`, filename, { params: { columns: columns.join(','), format } }, filename) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

function openMoodleExport() {
  moodleCourseShortName.value = ''
  moodleGroupName.value = selectedTask.value?.taskName ?? ''
  moodleIncludeTeachers.value = false
  moodleTeacherRole.value = 'teacher'
  moodleExportDialog.value = true
}

async function exportMoodleRoster() {
  if (!selectedTask.value || !moodleCourseShortName.value.trim()) {
    ElMessage.warning(t('teacherRoster.moodleCourseRequired'))
    return
  }
  exportingMoodle.value = true
  try {
    await downloadApiFile(`/course-selections/teaching-tasks/${selectedTask.value.id}/roster/moodle.csv`,
      'moodle-roster.csv', { params: { courseShortName: moodleCourseShortName.value.trim(), groupName: moodleGroupName.value.trim(), includeTeachers: moodleIncludeTeachers.value, teacherRole: moodleTeacherRole.value.trim() } })
    moodleExportDialog.value = false
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { exportingMoodle.value = false }
}

onMounted(async () => {
  try {
    const settings = (await http.get('/moodle-courses/availability')).data
    moodleAvailable.value = settings.available
    moodleTeacherSync.value = settings.teacherSync
    moodleStudentSync.value = settings.studentSync
  } catch { moodleStudentSync.value = false }
  terms.value = (await http.get('/base-data/terms')).data
  termId.value = defaultAcademicTermId(terms.value)
  await loadTasks()
})
</script>

<template>
  <div class="page-stack roster-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.enrollmentRoster') }}</span>
        <h2>{{ t('teacherRoster.title') }}</h2>
        <p>{{ t(isSuperAdmin ? 'teacherRoster.adminDescription' : 'teacherRoster.description') }}</p>
      </div>
      <el-button :icon="Refresh" @click="loadTasks">{{ t('teacherRoster.refresh') }}</el-button>
    </section>

    <section class="roster-toolbar">
      <el-select v-model="termId" clearable :placeholder="t('teacherRoster.allTerms')" @change="loadTasks">
        <el-option v-for="term in terms" :key="term.id" :label="academicTermLabel(term)" :value="term.id" :class="academicTermOptionClass(term)" />
      </el-select>
      <el-input v-model="search" clearable :placeholder="t('teacherRoster.searchTasks')" />
      <span>{{ t('teacherRoster.taskCount', { count: filteredTasks.length }) }}</span>
    </section>

    <section class="roster-workspace" v-loading="loading">
      <aside class="roster-task-list">
        <button
          v-for="task in filteredTasks"
          :key="task.id"
          type="button"
          :class="{ active: selectedTask?.id === task.id }"
          @click="selectTask(task)"
        >
          <span>{{ task.courseCode }} · {{ task.taskNumber }}</span>
          <b>{{ task.courseName }}</b>
          <small>{{ task.termName }}</small>
          <i>{{ t('teacherRoster.capacity', { count: task.studentCount, capacity: task.capacity }) }}</i>
        </button>
        <el-empty v-if="!filteredTasks.length" :description="t(search ? 'teacherRoster.noSearchResults' : isSuperAdmin ? 'teacherRoster.noAdminTasks' : 'teacherRoster.noTasks')" />
      </aside>

      <main class="roster-detail" v-loading="detailLoading">
        <el-empty v-if="!selectedTask" :description="t('teacherRoster.selectTask')" />
        <div v-if="selectedTask?.status === 'Published' && moodleAvailable && !selectedTask?.moodleCourseUrl" class="moodle-course-link">
          <el-button type="primary" :loading="syncingMoodle" @click="createMoodleCourse">{{ t('moodle.create') }}</el-button>
          <el-button :loading="syncingMoodle" @click="copyMoodleCourse">{{ t('moodle.copy') }}</el-button>
        </div>
        <div v-if="selectedTask?.moodleCourseUrl" class="moodle-course-link">
          <a :href="selectedTask.moodleCourseUrl" target="_blank" rel="noopener noreferrer">{{ t('moodle.open') }} ↗</a>
          <el-button v-if="moodleTeacherSync && selectedTask.status === 'Published'" link type="primary" :loading="syncingMoodle" @click="syncMoodleTeachers">{{ t('moodle.syncTeachers') }}</el-button>
          <el-button v-if="moodleStudentSync" link type="primary" :loading="syncingMoodle" @click="syncMoodleStudents">{{ t('moodle.students') }}</el-button>
        </div>
        <template v-if="selectedTask && roster">
          <header class="roster-head">
            <div>
              <span>{{ roster.courseCode }} · {{ roster.taskNumber }}</span>
              <h3>{{ t('teacherRoster.rosterTitle', { course: roster.courseName }) }}</h3>
              <p>{{ t('teacherRoster.rosterCount', { count: roster.studentCount, capacity: roster.capacity }) }}</p>
            </div>
            <div><el-button :icon="Download" @click="openExportDialog">{{ t('teacherRoster.exportDetailed') }}</el-button><el-button :icon="Download" @click="openMoodleExport">{{ t('teacherRoster.exportMoodle') }}</el-button></div>
          </header>
          <el-table :data="roster.students" class="data-table">
            <el-table-column :label="t('teacherRoster.studentNumber')" width="135">
              <template #default="{ row }"><span class="registry-number">{{ row.studentNumber }}</span></template>
            </el-table-column>
            <el-table-column prop="name" :label="t('teacherRoster.name')" min-width="100" />
            <el-table-column prop="className" :label="t('teacherRoster.class')" min-width="130" />
            <el-table-column prop="majorName" :label="t('teacherRoster.major')" min-width="150" />
            <el-table-column :label="t('teacherRoster.contact')" min-width="210">
              <template #default="{ row }">
                <div class="contact-cell">
                  <span>{{ row.phone || t('teacherRoster.noPhone') }}</span>
                  <small>{{ row.email || row.weChat ? [row.email, row.weChat && t('teacherRoster.wechat', { value: row.weChat })].filter(Boolean).join(' · ') : t('teacherRoster.noEmail') }}</small>
                </div>
              </template>
            </el-table-column>
            <el-table-column :label="t('teacherRoster.emergencyContact')" min-width="180">
              <template #default="{ row }">
                <div class="contact-cell">
                  <span>{{ row.emergencyContactName || '—' }}<template v-if="row.emergencyContactRelationship">（{{ row.emergencyContactRelationship }}）</template></span>
                  <small>{{ row.emergencyContactPhone || t('teacherRoster.noContactPhone') }}</small>
                </div>
              </template>
            </el-table-column>
            <el-table-column :label="t('teacherRoster.specialTags')" min-width="210">
              <template #default="{ row }">
                <div class="special-cell">
                  <el-tag v-if="row.specialTags" type="warning" effect="light">{{ row.specialTags }}</el-tag>
                  <span v-else>—</span>
                  <small v-if="row.specialNeeds">{{ row.specialNeeds }}</small>
                </div>
              </template>
            </el-table-column>
            <el-table-column :label="t('teacherRoster.source')" width="210">
              <template #default="{ row }">{{ row.enrolledAt ? t('teacherRoster.enrollmentSource', { date: new Date(row.enrolledAt).toLocaleString(locale) }) : t('teacherRoster.classSource') }}</template>
            </el-table-column>
          </el-table>
        </template>
      </main>
    </section>
    <el-dialog v-model="moodleExportDialog" :title="t('teacherRoster.exportMoodle')" width="520px" append-to-body>
      <p>{{ t('teacherRoster.moodleExportHint') }}</p>
      <el-form label-position="top">
        <el-form-item :label="t('teacherRoster.moodleCourseShortName')" required><el-input v-model="moodleCourseShortName" maxlength="255" /></el-form-item>
        <el-form-item :label="t('teacherRoster.moodleGroupName')"><el-input v-model="moodleGroupName" maxlength="255" /></el-form-item>
        <el-checkbox v-model="moodleIncludeTeachers">{{ t('teacherRoster.moodleIncludeTeachers') }}</el-checkbox>
        <el-form-item v-if="moodleIncludeTeachers" :label="t('teacherRoster.moodleTeacherRole')" required><el-input v-model="moodleTeacherRole" maxlength="100" /></el-form-item>
      </el-form>
      <template #footer><el-button @click="moodleExportDialog = false">{{ t('teacherRoster.cancel') }}</el-button><el-button type="primary" :loading="exportingMoodle" @click="exportMoodleRoster">{{ t('teacherRoster.exportMoodle') }}</el-button></template>
    </el-dialog>
  </div>
  <CustomExportDialog ref="exportDialog" @export="exportRoster" />
</template>

<style scoped>
.roster-toolbar {
  min-height: 56px; padding: 10px 16px;
  display: flex; align-items: center; gap: 12px;
  border: 1px solid var(--line); background: var(--surface-muted);
}
.roster-toolbar .el-select { width: 260px; }
.roster-toolbar .el-input { width: 280px; }
.roster-toolbar > span { color: var(--muted); font-size: 12px; }
.roster-workspace { display: grid; grid-template-columns: 280px minmax(0, 1fr); min-height: 420px; border: 1px solid var(--line); background: white; }
.roster-task-list { border-right: 1px solid var(--line); overflow-y: auto; max-height: 600px; }
.roster-task-list button {
  display: grid; gap: 3px; width: 100%; padding: 14px 16px; border: none; border-bottom: 1px solid var(--line);
  background: none; cursor: pointer; text-align: left; transition: background .15s;
}
.roster-task-list button:hover { background: var(--surface-muted); }
.roster-task-list button.active { color: var(--indigo); background: var(--selection-surface); border-left: 3px solid var(--selection-border); }
.roster-task-list button > span { color: #00665e; font: 700 10px/1.2 Consolas, monospace; }
.roster-task-list button > b { font-size: 14px; }
.roster-task-list button > small { color: var(--muted); font-size: 11px; }
.roster-task-list button > i { color: var(--indigo); font-size: 10px; font-weight: 700; }
.roster-detail { min-height: 420px; }
.moodle-course-link { padding: 12px 22px; border-bottom: 1px solid var(--line); }
.moodle-course-link a { color: var(--indigo); font-weight: 600; }
.roster-head {
  padding: 18px 22px; display: flex; align-items: center; justify-content: space-between; gap: 16px;
  border-bottom: 1px solid var(--line); background: var(--surface-muted);
}
.roster-head h3 { margin: 5px 0 4px; font-size: 18px; }
.roster-head p { color: var(--muted); font-size: 12px; margin: 0; }
.roster-head span { color: var(--teal); font-size: 10px; font-weight: 700; }
.contact-cell, .special-cell { display: grid; gap: 4px; line-height: 1.35; }
.contact-cell small, .special-cell small { color: var(--muted); white-space: normal; }
.special-cell .el-tag { width: fit-content; max-width: 100%; white-space: normal; height: auto; padding-block: 3px; }
@media (max-width: 760px) {
  .roster-workspace { grid-template-columns: 1fr; }
  .roster-task-list { max-height: 220px; border-right: none; border-bottom: 1px solid var(--line); }
}
</style>
