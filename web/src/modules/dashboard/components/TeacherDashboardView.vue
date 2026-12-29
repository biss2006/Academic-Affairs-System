<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { ArrowRight, Calendar, DocumentChecked, Reading } from '@element-plus/icons-vue'
import { useRouter } from 'vue-router'
import http from '../../../api/http'
import AcademicCalendarReminder from '../../../components/AcademicCalendarReminder.vue'

interface Greeting { title: string; subtitle: string; narrative: string; label: string; insights: Array<{ label: string; value: string; hint: string; tone: string }> }
interface Sheet { id: string; courseName: string; taskName: string; classNames: string[]; sheet?: { status: string; studentCount: number; completedCount: number } }
const router = useRouter()
const { locale, t } = useI18n()
const greeting = ref<Greeting | null>(null)
const sheets = ref<Sheet[]>([])
const loading = ref(true)
const failed = ref(false)
const statusLabel = (status?: string) => t(`dashboard.teacher.status.${status ?? 'Draft'}`)
const progress = (sheet?: Sheet['sheet']) => sheet?.studentCount ? Math.round(sheet.completedCount / sheet.studentCount * 100) : 0
const pendingSheets = computed(() => sheets.value.filter(x => x.sheet?.status === 'Draft' || x.sheet?.status === 'Returned'))
async function load() {
  loading.value = true; failed.value = false
  try {
    const dashboard = await http.get<{ currentTerm?: { id: string }; greeting: Greeting }>('/dashboard')
    greeting.value = dashboard.data.greeting
    const result = await http.get<{ items: Sheet[] }>('/grades/sheets', { params: { academicTermId: dashboard.data.currentTerm?.id, pageSize: 50 } })
    sheets.value = result.data.items
  } catch { failed.value = true } finally { loading.value = false }
}
onMounted(load)
watch(locale, load)
</script>

<template>
  <div v-loading="loading" class="teacher-cockpit">
    <AcademicCalendarReminder />
    <el-result v-if="failed" icon="warning" :title="t('dashboard.teacher.loadFailed')" :sub-title="t('dashboard.teacher.loadFailedHint')"><template #extra><el-button type="primary" @click="load">{{ t('common.reload') }}</el-button></template></el-result>
    <template v-else-if="greeting">
      <section class="cockpit-hero academic-banner">
        <span>{{ t('dashboard.teacher.workspace') }}</span><h2>{{ greeting.title }}</h2><p>{{ greeting.subtitle }}</p><small>{{ greeting.narrative }}</small>
      </section>
      <section class="cockpit-metrics"><article v-for="item in greeting.insights" :key="item.label" :class="item.tone"><span>{{ item.label }}</span><strong>{{ item.value }}</strong><small>{{ item.hint }}</small></article></section>
      <section class="cockpit-grid">
        <article class="cockpit-panel surface-card">
          <header><div><span><el-icon><DocumentChecked /></el-icon> {{ t('displayLabels.gradeProgress') }}</span><h3>{{ t('dashboard.teacher.gradeProgress') }}</h3></div><button @click="router.push('/grades')">{{ t('dashboard.teacher.gradeManagement') }} <el-icon><ArrowRight /></el-icon></button></header>
          <div v-if="pendingSheets.length" class="sheet-list"><button v-for="item in pendingSheets.slice(0, 5)" :key="item.id" @click="router.push('/grades')"><div><b>{{ item.courseName }}</b><small>{{ item.classNames.join(t('common.listSeparator')) || item.taskName }} · {{ statusLabel(item.sheet?.status) }}</small></div><strong>{{ progress(item.sheet) }}%</strong></button></div>
          <div v-else class="cockpit-empty"><el-icon><DocumentChecked /></el-icon><b>{{ t('dashboard.teacher.noPendingGrades') }}</b><span>{{ t('dashboard.teacher.noPendingGradesHint') }}</span></div>
        </article>
        <article class="cockpit-panel surface-card">
          <header><div><span><el-icon><Reading /></el-icon> {{ t('displayLabels.teachingClasses') }}</span><h3>{{ t('dashboard.teacher.termClasses') }}</h3></div><button @click="router.push('/teaching-tasks')">{{ t('dashboard.teacher.teachingTasks') }} <el-icon><ArrowRight /></el-icon></button></header>
          <div v-if="sheets.length" class="class-list"><button v-for="item in sheets.slice(0, 5)" :key="item.id" @click="router.push('/grades')"><b>{{ item.courseName }}</b><span>{{ item.classNames.join(t('common.listSeparator')) || item.taskName }}</span><small>{{ item.sheet ? t('dashboard.teacher.classProgress', { students: item.sheet.studentCount, completed: item.sheet.completedCount }) : t('dashboard.teacher.noGradeSheet') }}</small></button></div>
          <div v-else class="cockpit-empty"><el-icon><Calendar /></el-icon><b>{{ t('dashboard.teacher.noClasses') }}</b><span>{{ t('dashboard.teacher.noClassesHint') }}</span></div>
        </article>
      </section>
    </template>
  </div>
</template>

<style scoped>
.teacher-cockpit { display: grid; gap: 18px; }
.cockpit-hero { padding: 31px 35px; }
.cockpit-hero > span { color: #9fe7dc; }
.cockpit-panel header > div > span { color: var(--teal); }
.cockpit-hero > span, .cockpit-panel header > div > span { font: 700 10px/1 Consolas,monospace; letter-spacing: .12em; }
.cockpit-hero h2 { margin: 13px 0 8px; font: 700 clamp(27px,3vw,38px)/1.2 "STZhongsong","Songti SC",serif; }
.cockpit-hero p { margin: 0; color: #d1daf0; }
.cockpit-hero small { display: block; margin-top: 15px; color: #aebee0; font-size: 12px; }
.cockpit-metrics { display: grid; grid-template-columns: repeat(3,1fr); gap: 12px; }
.cockpit-metrics article { border-radius: var(--radius-control); padding: 17px; border-left: 3px solid var(--line-strong); background: var(--surface-muted); display: grid; gap: 4px; }
.cockpit-metrics .positive { border-color: var(--teal); }
.cockpit-metrics .attention { border-color: var(--amber); }
.cockpit-metrics span, .cockpit-metrics small { color: var(--muted); font-size: 11px; }
.cockpit-metrics strong { color: var(--ink); font-size: 23px; }
.cockpit-grid { display: grid; grid-template-columns: repeat(2,minmax(0,1fr)); gap: 18px; }
.cockpit-panel { padding: 23px 26px; }
.cockpit-panel header { display: flex; justify-content: space-between; gap: 12px; border-bottom: 1px solid var(--line); }
.cockpit-panel h3 { margin: 8px 0 16px; color: var(--ink); font-size: 18px; }
.cockpit-panel header button { border: 0; background: transparent; color: var(--muted); font-size: 12px; white-space: nowrap; }
.cockpit-panel button { cursor: pointer; }
.sheet-list button, .class-list button { width: 100%; padding: 14px 0; display: flex; justify-content: space-between; gap: 12px; text-align: left; border: 0; border-bottom: 1px solid var(--line); background: transparent; }
.sheet-list b, .class-list b { display: block; color: var(--text-secondary); font-size: 14px; }
.sheet-list small, .class-list span, .class-list small { display: block; margin-top: 5px; color: var(--muted); font-size: 11px; }
.sheet-list strong { align-self: center; color: var(--teal); font: 700 18px Consolas,monospace; }
.cockpit-empty { min-height: 170px; display: grid; place-content: center; justify-items: center; color: var(--muted); gap: 8px; text-align: center; font-size: 12px; }
.cockpit-empty .el-icon { font-size: 26px; }
.cockpit-empty b { color: var(--text-secondary); }
@media (max-width: 760px) {
  .cockpit-hero { padding: 25px 21px; }
  .cockpit-metrics, .cockpit-grid { grid-template-columns: 1fr; }
  .cockpit-panel { padding: 20px 18px; }
}
</style>
