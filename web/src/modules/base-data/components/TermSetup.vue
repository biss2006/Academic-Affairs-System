<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../../../api/http'

type Term = { id: string; name: string; isEnabled: boolean; isArchived?: boolean }
type Slot = { periodNumber: number; name: string; startsAt: string; endsAt: string; isEnabled: boolean }
type Setup = {
  startDate: string; endDate: string; calendarWeeks: number; holidays: number
  slots: number; enabledSlots: number; classrooms: number; cohorts: number; missingPlans: number
  courses: number; drafts: number; published: number; missingTeachers: number; unscheduled: number
  rounds: number; emptyRounds: number; openRounds: number
}
const props = defineProps<{ terms: Term[] }>()
const emit = defineEmits<{ create: [] }>()
const { t, locale } = useI18n()
const router = useRouter()
const route = useRoute()
const targets = computed(() => props.terms.filter(term => term.isEnabled && !term.isArchived))
const visible = computed(() => typeof route.query.setupTerm === 'string')
const target = computed(() => targets.value.find(term => term.id === route.query.setupTerm))
const source = ref('')
const report = ref<Setup>()
const preview = ref<Slot[]>()
const loading = ref(false)
const saving = ref(false)
const error = ref('')
const revision = ref(0)

function select(id?: string) {
  return router.replace({ query: { ...route.query, setupTerm: id } })
}

watch([target, revision], async ([term], _, cleanup) => {
  const controller = new AbortController()
  const { signal } = controller
  cleanup(() => controller.abort())
  source.value = ''
  report.value = undefined
  error.value = ''
  loading.value = !!term
  if (!term) return
  try {
    const response = await http.get<Setup>('/schedules/term-setup/' + term.id, { signal })
    if (!signal.aborted) report.value = response.data
  } catch (reason) {
    if (!signal.aborted) error.value = apiErrorMessage(reason)
  } finally {
    if (!signal.aborted) loading.value = false
  }
}, { immediate: true })

watch(source, async (academicTermId, _, cleanup) => {
  preview.value = undefined
  if (!academicTermId) return
  const controller = new AbortController()
  const { signal } = controller
  cleanup(() => controller.abort())
  try {
    const response = await http.get<Slot[]>('/schedules/time-slots', { params: { academicTermId }, signal })
    if (!signal.aborted) preview.value = response.data
  } catch (reason) {
    if (!signal.aborted) {
      source.value = ''
      ElMessage.error(apiErrorMessage(reason))
    }
  }
})

async function copy() {
  const from = props.terms.find(term => term.id === source.value)
  const to = target.value
  const slots = preview.value
  if (saving.value || !from || !to || !slots?.some(slot => slot.isEnabled)) return
  saving.value = true
  try {
    await ElMessageBox.confirm(t('baseData.setup.confirm', {
      from: from.name, to: to.name, count: slots.length,
    }), t('baseData.setup.copy'))
    if (target.value !== to || preview.value !== slots) return
    await http.post('/schedules/term-setup/' + to.id + '/copy-slots/' + from.id, slots)
    ElMessage.success(t('baseData.setup.done'))
    revision.value++
  } catch (reason) {
    if (reason !== 'cancel' && reason !== 'close') ElMessage.error(apiErrorMessage(reason))
  } finally {
    saving.value = false
  }
}

function go(path: string, setup?: string) {
  if (target.value) void router.push({ path, query: { academicTermId: target.value.id, setup } })
}

const checks = computed(() => {
  const r = report.value
  if (!r) return []
  const date = (value: string) => new Date(value + 'T00:00:00').toLocaleDateString(locale.value)
  return [
    { text: t('baseData.setup.calendar', { start: date(r.startDate), end: date(r.endDate), weeks: r.calendarWeeks, holidays: r.holidays }),
      review: !r.holidays, action: t('baseData.setup.calendarAction'), path: '/academic-calendar' },
    { text: t('baseData.setup.slots', r), review: !r.enabledSlots || !r.classrooms,
      action: t('baseData.setup.time'), path: '/schedules', setup: 'time' },
    { text: t('baseData.setup.plans', r), review: !r.cohorts || !!r.missingPlans,
      action: t('baseData.setup.plan'), path: '/curriculum' },
    { text: t('baseData.setup.tasks', r), review: !r.published || !!r.missingTeachers || !!r.drafts,
      action: t('baseData.setup.task'), path: '/teaching-tasks' },
    { text: t('baseData.setup.schedule', r), review: !r.published || !!r.unscheduled,
      action: t('baseData.setup.arrange'), path: '/schedules' },
    { text: t('baseData.setup.rounds', r), review: !r.openRounds || !!r.emptyRounds,
      action: t('baseData.setup.round'), path: '/course-selections' },
  ]
})
</script>

<template>
  <el-button @click="select('')">{{ t('baseData.setup.title') }}</el-button>
  <el-dialog :model-value="visible" :title="t('baseData.setup.title')" width="min(740px, 94vw)"
    append-to-body :before-close="() => !saving && select()">
    <div class="setup-toolbar">
      <el-select :model-value="target?.id" :placeholder="t('baseData.setup.target')" :disabled="saving" @change="select">
        <el-option v-for="term in targets" :key="term.id" :label="term.name" :value="term.id" />
      </el-select>
      <el-button :disabled="saving" @click="select().then(() => emit('create'))">{{ t('baseData.addTitle', { title: t('baseData.term') }) }}</el-button>
      <el-button :disabled="!target || saving" :loading="loading" @click="revision++">{{ t('common.refresh') }}</el-button>
    </div>
    <p>{{ t('baseData.setup.guide') }}</p>
    <el-alert v-if="error" type="error" :title="error" :closable="false" />
    <template v-if="report">
      <section v-for="check in checks" :key="check.action" class="setup-row">
        <el-tag :type="check.review ? 'warning' : 'info'">{{ check.review ? t('baseData.setup.review') : t('baseData.setup.recorded') }}</el-tag>
        <span>{{ check.text }}</span>
        <div>
          <el-button link type="primary" @click="go(check.path, check.setup)">{{ check.action }}</el-button>
          <el-button v-if="check.path === '/teaching-tasks'" link type="primary" @click="go(check.path, 'generate')">{{ t('baseData.setup.generate') }}</el-button>
          <el-button v-if="check.path === '/course-selections'" link type="primary" @click="go(check.path, 'round')">{{ t('baseData.setup.newRound') }}</el-button>
        </div>
        <div v-if="check.setup === 'time' && !report.slots" class="setup-copy">
          <div class="setup-toolbar">
            <el-select v-model="source" :disabled="saving" :placeholder="t('baseData.setup.source')" clearable>
              <el-option v-for="term in terms.filter(item => item.id !== target?.id)" :key="term.id" :label="term.name" :value="term.id" />
            </el-select>
            <el-button :loading="saving" :disabled="!preview?.some(slot => slot.isEnabled)" @click="copy">{{ t('baseData.setup.copy') }}</el-button>
          </div>
          <p v-if="preview && !preview.some(slot => slot.isEnabled)">{{ t('baseData.setup.empty') }}</p>
          <div v-for="slot in preview" :key="slot.periodNumber">
            {{ slot.name }} · {{ slot.startsAt }} – {{ slot.endsAt }} <span v-if="!slot.isEnabled">{{ t('baseData.setup.disabled') }}</span>
          </div>
        </div>
      </section>
      <el-button type="primary" @click="go('/teaching-monitoring')">{{ t('baseData.setup.monitor') }}</el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.setup-toolbar, .setup-row { display: flex; align-items: center; flex-wrap: wrap; gap: 10px; }
.setup-toolbar .el-select { flex: 1 1 260px; min-width: 0; }
.setup-toolbar .el-button, .setup-row .el-button { margin: 0; }
.setup-row { padding: 14px 0; border-top: 1px solid var(--el-border-color-lighter); line-height: 1.6; }
.setup-row > span:nth-child(2) { flex: 1 1 300px; overflow-wrap: anywhere; }
.setup-row > div { display: grid; justify-items: start; gap: 6px; }
.setup-row > .setup-copy { flex-basis: 100%; justify-items: stretch; min-width: 0; overflow-wrap: anywhere; }
</style>
