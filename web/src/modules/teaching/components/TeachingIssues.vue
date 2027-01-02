<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { useAuthStore } from '../../../stores/auth'
import http, { apiErrorMessage } from '../../../api/http'

const props = defineProps<{ term?: string; college?: string; keyword?: string; termName?: string }>()
const { t, locale } = useI18n()
const auth = useAuthStore()
const router = useRouter()
const paths = {
  StudentStatus: '/course-selections', Teacher: '/teaching-tasks', Schedule: '/schedules', Room: '/schedules',
  Queue: '/course-selections', Capacity: '/course-selections', Grade: '/grades',
  ExamRoom: '/exams', Invigilator: '/exams',
}
type Kind = keyof typeof paths
const labels = computed(() => ({
  StudentStatus: t('teachingIssues.StudentStatus'),
  Teacher: t('teachingIssues.Teacher'),
  Schedule: t('teachingIssues.Schedule'),
  Room: t('teachingIssues.Room'),
  Queue: t('teachingIssues.Queue'),
  Capacity: t('teachingIssues.Capacity'),
  Grade: t('teachingIssues.Grade'),
  ExamRoom: t('teachingIssues.ExamRoom'),
  Invigilator: t('teachingIssues.Invigilator'),
}))
interface Base { taskNumber: string; courseName: string; collegeName: string; kind: Kind }
interface Issue extends Base {
  taskId: string; urgent: boolean; students: number; capacity: number; waiting: number
  roomCapacity?: number | null; lastFollowUp?: string | null
}
interface Note extends Base { id: string; content: string; operator?: string; createdAt: string }
interface Page<T> { total: number; items: T[]; counts?: Partial<Record<Kind, number>> }
const open = ref(false)
const history = ref(false)
const page = ref(1)
const kind = ref<Kind>()
const loading = ref(false)
const saving = ref(false)
const error = ref('')
const issues = ref<Issue[]>([])
const notes = ref<Note[]>([])
const counts = ref<Partial<Record<Kind, number>>>({})
const total = ref(0)
const refresh = ref(0)
const target = ref<Issue>()
const content = ref('')
let requestId = ''
const manager = computed(() => auth.user?.roles.some(role => ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'].includes(role)))
const sum = computed(() => Object.values(counts.value).reduce((n, count) => n + count, 0))
function allowed(row: Issue) {
  const roles = router.resolve(paths[row.kind]).meta.roles
  return manager.value && Array.isArray(roles) && roles.some(role => auth.user?.roles.includes(role))
}
function date(value: string) {
  return new Date(/Z$|[+-]\d\d:\d\d$/.test(value) ? value : value + 'Z')
    .toLocaleString(locale.value, { timeZone: 'Asia/Shanghai' })
}
function show() {
  history.value = false
  page.value = 1
  kind.value = undefined
  open.value = true
}
function select(value?: Kind) {
  kind.value = value
  page.value = 1
}
watch([open, page, kind, history, refresh, () => props.term, () => props.college, () => props.keyword], async (_, __, cleanup) => {
  if (!open.value || !props.term) return
  const controller = new AbortController()
  cleanup(() => controller.abort())
  loading.value = true
  error.value = ''
  issues.value = []
  notes.value = []
  const config = { params: { academicTermId: props.term, collegeId: props.college || undefined,
    keyword: props.keyword?.trim() || undefined, kind: kind.value, history: history.value, page: page.value },
    signal: controller.signal }
  try {
    if (history.value) {
      const { data } = await http.get<Page<Note>>('/teaching-monitoring/issues', config)
      if (controller.signal.aborted) return
      notes.value = data.items
      total.value = data.total
    } else {
      const { data } = await http.get<Page<Issue>>('/teaching-monitoring/issues', config)
      if (controller.signal.aborted) return
      issues.value = data.items
      counts.value = data.counts ?? {}
      total.value = data.total
    }
    if (page.value > 1 && (page.value - 1) * 20 >= total.value) page.value = 1
  } catch (cause) {
    if (!controller.signal.aborted) error.value = apiErrorMessage(cause)
  } finally {
    if (!controller.signal.aborted) loading.value = false
  }
})
function follow(row: Issue) {
  const bytes = crypto.getRandomValues(new Uint8Array(16))
  bytes[6] = ((bytes[6] ?? 0) & 15) | 64
  bytes[8] = ((bytes[8] ?? 0) & 63) | 128
  const hex = Array.from(bytes, byte => byte.toString(16).padStart(2, '0')).join('')
  requestId = [hex.slice(0, 8), hex.slice(8, 12), hex.slice(12, 16), hex.slice(16, 20), hex.slice(20)].join('-')
  content.value = ''
  target.value = row
}
async function save() {
  if (!target.value || saving.value || !content.value.trim()) return
  saving.value = true
  try {
    await http.post(`/teaching-monitoring/issues/${target.value.taskId}/notes`,
      { requestId, kind: target.value.kind, content: content.value.trim() })
    target.value = undefined
    ElMessage.success(t('teachingIssues.saved'))
    refresh.value++
  } catch (cause) {
    ElMessage.error(apiErrorMessage(cause))
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <el-button type="primary" :disabled="!term" @click="show">{{ t('teachingIssues.title') }}</el-button>
  <el-dialog v-model="open" append-to-body width="min(96vw, 920px)" top="5vh" :title="t('teachingIssues.title')">
    <div class="controls">
      <strong>{{ termName }}</strong>
      <el-switch v-model="history" :active-text="t('teachingIssues.history')" @change="select()" />
      <el-button :loading="loading" @click="refresh++">{{ t('teachingIssues.recheck') }}</el-button>
    </div>
    <p>{{ t(history ? 'teachingIssues.historyHint' : 'teachingIssues.hint') }}</p>
    <div v-if="!history" class="controls">
      <el-button :type="!kind ? 'primary' : 'default'" size="small" @click="select()">
        {{ t('teachingIssues.all', { count: sum }) }}
      </el-button>
      <el-button v-for="(count, code) in counts" :key="code" size="small"
        :type="kind === code ? 'primary' : 'default'" @click="select(code)">
        {{ labels[code] }} · {{ count }}
      </el-button>
    </div>
    <div v-loading="loading" class="results">
      <el-alert v-if="error" :title="error" type="error" :closable="false" />
      <el-empty v-else-if="!loading && !total" :description="t(history ? 'businessLabels.noData' : 'teachingIssues.empty')" />
      <article v-for="row in issues" :key="row.taskId + row.kind">
        <div>
          <el-tag :type="row.urgent ? 'danger' : 'warning'">{{ t(row.urgent ? 'teachingIssues.urgent' : 'teachingIssues.review') }}</el-tag>
          <strong>{{ labels[row.kind] }}</strong>
          <div>{{ row.courseName }} · {{ row.taskNumber }} · {{ row.collegeName }}</div>
          <small>{{ t('teachingIssues.size', { count: row.students, capacity: row.capacity }) }}</small>
          <small v-if="row.kind === 'Room'">{{ t('teachingIssues.roomLimit', { count: row.roomCapacity }) }}</small>
          <small v-if="row.kind === 'Queue'">{{ t('selectionTemplate.countWaitlisted', { count: row.waiting }) }}</small>
          <div v-if="row.lastFollowUp">{{ t('teachingIssues.last', { time: date(row.lastFollowUp) }) }}</div>
        </div>
        <div class="controls">
          <el-button v-if="allowed(row)" link type="primary" @click="router.push({ path: paths[row.kind], query: { keyword: row.taskNumber, academicTermId: term } })">
            {{ t('teachingIssues.go') }}
          </el-button>
          <el-button v-if="manager" plain size="small" @click="follow(row)">{{ t('teachingIssues.follow') }}</el-button>
        </div>
      </article>
      <article v-for="note in notes" :key="note.id">
        <div>
          <strong>{{ labels[note.kind] }} · {{ note.courseName }} · {{ note.taskNumber }}</strong>
          <div>{{ note.content }}</div>
          <small>{{ note.collegeName }} · {{ note.operator }} · {{ date(note.createdAt) }}</small>
        </div>
      </article>
    </div>
    <el-pagination v-if="total > 20 && !error" v-model:current-page="page" :page-size="20" :total="total" small
      :pager-count="5" layout="prev, pager, next" />
    <el-dialog :model-value="!!target" append-to-body width="min(94vw, 460px)" :title="t('teachingIssues.follow')"
      :before-close="() => { if (!saving) target = undefined }">
      <p v-if="target">{{ target.taskNumber }} · {{ labels[target.kind] }}</p>
      <el-input v-model="content" type="textarea" :rows="4" maxlength="500" show-word-limit
        :aria-label="t('teachingIssues.follow')" :placeholder="t('teachingIssues.placeholder')" />
      <template #footer>
        <el-button :disabled="saving" @click="target = undefined">{{ t('businessLabels.cancel') }}</el-button>
        <el-button type="primary" :loading="saving" :disabled="!content.trim()" @click="save">{{ t('businessLabels.saveRecords') }}</el-button>
      </template>
    </el-dialog>
  </el-dialog>
</template>

<style scoped>
.controls, article { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
.controls .el-button { margin: 0; }
.controls strong { margin-right: auto; }
.results { min-height: 100px; max-height: 52vh; overflow: auto; margin-block: 12px; }
article { justify-content: space-between; padding: 14px 4px; border-bottom: 1px solid var(--el-border-color-lighter); line-height: 1.8; overflow-wrap: anywhere; }
article .el-tag { margin-right: 8px; }
small { color: var(--el-text-color-secondary); font-size: 13px; margin-right: 10px; }
</style>
