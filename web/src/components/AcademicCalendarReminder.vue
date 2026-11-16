<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'
import http from '../api/http'

interface CalendarEvent { id: string; title: string; startsOn: string; reminderDays: number }
const router = useRouter()
const { t } = useI18n()
const events = ref<CalendarEvent[]>([])
const today = new Date().toISOString().slice(0, 10)
function daysUntil(item: CalendarEvent) { return Math.ceil((new Date(`${item.startsOn}T00:00:00`).getTime() - new Date(`${today}T00:00:00`).getTime()) / 86400000) }
const reminders = computed(() => events.value.filter(item => { const days = daysUntil(item); return days >= 0 && days <= item.reminderDays }).slice(0, 3))
function label(item: CalendarEvent) {
  const days = daysUntil(item)
  return days === 0 ? t('dashboard.calendar.today') : t('dashboard.calendar.inDays', { days })
}
onMounted(async () => { try { events.value = (await http.get('/academic-calendar')).data } catch { /* Calendar reminders must not affect the dashboard. */ } })
</script>

<template>
  <section v-if="reminders.length" class="calendar-reminder">
    <div><span>{{ t('dashboard.calendar.label') }}</span><strong>{{ t('dashboard.calendar.title') }}</strong></div>
    <button v-for="item in reminders" :key="item.id" type="button" @click="router.push('/academic-calendar')"><b>{{ label(item) }}</b><span>{{ item.title }}</span></button>
    <button class="all" type="button" @click="router.push('/academic-calendar')">{{ t('dashboard.calendar.viewAll') }} →</button>
  </section>
</template>

<style scoped>
.calendar-reminder{display:flex;align-items:center;gap:12px;padding:12px 16px;border:1px solid #f2d69c;background:#fffaf0;color:#59441d}.calendar-reminder>div{display:grid;min-width:110px}.calendar-reminder>div span{font-size:11px;color:var(--amber-ink)}.calendar-reminder>div strong{font-size:14px}.calendar-reminder button{border:0;background:transparent;cursor:pointer;text-align:left;color:#5f4c2a}.calendar-reminder button:not(.all){display:grid;gap:2px;padding:0 13px;border-left:1px solid #eeddb8}.calendar-reminder button b{font-size:11px;color:var(--amber-ink)}.calendar-reminder button span{font-size:13px}.calendar-reminder .all{margin-left:auto;white-space:nowrap;color:#8d621d;font-size:12px}@media(max-width:760px){.calendar-reminder{align-items:flex-start;flex-wrap:wrap}.calendar-reminder>div{width:100%}.calendar-reminder button:not(.all){border-left:0;padding:0}.calendar-reminder .all{margin-left:0;width:100%}}
</style>
