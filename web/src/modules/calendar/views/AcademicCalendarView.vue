<script setup lang="ts">
import { useRoute } from "vue-router";
import { computed, onMounted, ref, watch } from "vue";
import HolidaySyncDialog from "../components/HolidaySyncDialog.vue";
import CalendarEventDialog from "../components/CalendarEventDialog.vue";
import type { CalendarEvent } from "../types/event";
import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import { ArrowLeft, ArrowRight, Plus } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";
import { useAuthStore } from "../../../stores/auth";
import {
  academicTermLabel,
  defaultAcademicTermId,
} from "../../../utils/academicTerms";
const setupTerm = useRoute().query.academicTermId;
const editor = ref<InstanceType<typeof CalendarEventDialog>>();
const holidays = ref<InstanceType<typeof HolidaySyncDialog>>();
const auth = useAuthStore(),
  terms = ref<any[]>([]),
  events = ref<CalendarEvent[]>([]),
  selectedTermId = ref(""),
  loading = ref(false),
  cursor = ref(new Date(new Date().getFullYear(), new Date().getMonth(), 1));
const { locale, t } = useI18n();
const canManage = computed(
  () =>
    auth.user?.roles.some((role) =>
      ["SuperAdmin", "AcademicAdmin"].includes(role),
    ) ?? false,
);
const isStudent = computed(() => auth.user?.roles.includes("Student") ?? false);
const roleKeys = ["SuperAdmin", "AcademicAdmin", "CollegeAdmin", "Leader", "Counselor", "Teacher", "Student", "MaintenanceAdmin", "MaintenanceStaff", "PhysicalEducationAdmin", "DormitoryAdmin", "StudentAffairsAdmin"];
const roles = computed(() => roleKeys.map((role) => [role, t(`calendar.roles.${role}`)]));
const kindValues = [1, 2, 3, 4, 5, 6, 99];
const kinds = computed(() => kindValues.map((kind) => [kind, label(kind)]));
const weekdays = computed(() => Array.from({ length: 7 }, (_, index) => new Intl.DateTimeFormat(locale.value, { weekday: "short" }).format(new Date(2026, 10, 2 + index))));
function key(date: Date) {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
}
function parse(value: string) {
  const [y, m, d] = value.slice(0, 10).split("-").map(Number);
  return new Date(y, m - 1, d);
}
function kindKey(kind: number | string) {
  return (
    (
      {
        "1": "course",
        courseselection: "course",
        "2": "grade",
        grade: "grade",
        "3": "evaluation",
        evaluation: "evaluation",
        "4": "exam",
        exam: "exam",
        "5": "graduation",
        graduationaudit: "graduation",
        "6": "holiday",
        publicholiday: "holiday",
        "99": "other",
        other: "other",
      } as Record<string, string>
    )[String(kind).toLowerCase()] ?? "other"
  );
}
function label(kind: number | string) {
  return t(`calendar.kinds.${kindKey(kind)}`);
}
function spans(item: CalendarEvent, day: string) {
  return item.startsOn <= day && (item.endsOn ?? item.startsOn) >= day;
}
interface WeekEventSegment {
  item: CalendarEvent;
  id: string;
  startColumn: number;
  length: number;
  lane: number;
}
const today = key(new Date()),
  monthTitle = computed(() => new Intl.DateTimeFormat(locale.value, { year: "numeric", month: "long" }).format(cursor.value));
const days = computed(() => {
  const first = new Date(
      cursor.value.getFullYear(),
      cursor.value.getMonth(),
      1,
    ),
    start = new Date(first);
  start.setDate(first.getDate() - ((first.getDay() + 6) % 7));
  return Array.from({ length: 42 }, (_, i) => {
    const date = new Date(start);
    date.setDate(start.getDate() + i);
    const day = key(date);
    return {
      date,
      day,
      inMonth: date.getMonth() === cursor.value.getMonth(),
      events: events.value.filter((item) => spans(item, day)),
    };
  });
});
const weeks = computed(() =>
  Array.from({ length: 6 }, (_, weekIndex) => {
    const weekDays = days.value.slice(weekIndex * 7, weekIndex * 7 + 7);
    const firstDay = weekDays[0].day;
    const lastDay = weekDays[6].day;
    const laneEnds: string[] = [];
    const eventSegments: WeekEventSegment[] = events.value
      .filter((item) => spans(item, firstDay) || spans(item, lastDay) || (item.startsOn < firstDay && (item.endsOn ?? item.startsOn) > lastDay))
      .map((item) => {
        const startsOn = item.startsOn > firstDay ? item.startsOn : firstDay;
        const endsOn = (item.endsOn ?? item.startsOn) < lastDay ? (item.endsOn ?? item.startsOn) : lastDay;
        return {
          item,
          startsOn,
          endsOn,
          startColumn: weekDays.findIndex((day) => day.day === startsOn) + 1,
          length: Math.round((parse(endsOn).getTime() - parse(startsOn).getTime()) / 86400000) + 1,
        };
      })
      .sort((left, right) => left.startsOn.localeCompare(right.startsOn) || right.length - left.length || left.item.title.localeCompare(right.item.title))
      .map((segment) => {
        const lane = laneEnds.findIndex((endsOn) => endsOn < segment.startsOn);
        const assignedLane = lane === -1 ? laneEnds.length : lane;
        laneEnds[assignedLane] = segment.endsOn;
        return { ...segment, id: `${segment.item.id}-${weekIndex}`, lane: assignedLane };
      });
    return { days: weekDays, eventSegments };
  }),
);
const monthEvents = computed(() =>
  events.value.filter((item) => {
    const monthStart = key(new Date(cursor.value.getFullYear(), cursor.value.getMonth(), 1));
    const monthEnd = key(new Date(cursor.value.getFullYear(), cursor.value.getMonth() + 1, 0));
    return item.startsOn <= monthEnd && (item.endsOn ?? item.startsOn) >= monthStart;
  }),
);
function shift(amount: number) {
  cursor.value = new Date(
    cursor.value.getFullYear(),
    cursor.value.getMonth() + amount,
    1,
  );
}
function goToday() {
  cursor.value = new Date(new Date().getFullYear(), new Date().getMonth(), 1);
}
function due(item: CalendarEvent) {
  const gap = Math.ceil(
    (parse(item.startsOn).getTime() - parse(today).getTime()) / 86400000,
  );
  return gap >= 0 && gap <= item.reminderDays;
}
function audience(item: CalendarEvent) {
  return item.audienceRoles.length
    ? item.audienceRoles
        .map((role) => roles.value.find((x) => x[0] === role)?.[1] ?? role)
        .join(t("common.listSeparator"))
    : t("calendar.allRoles");
}
let listRequest = 0;
async function load() {
  const request = ++listRequest;
  loading.value = true;
  try {
    const calendarRequest = http.get(
      canManage.value ? "/academic-calendar/manage" : "/academic-calendar",
      {
        params: selectedTermId.value
          ? { academicTermId: selectedTermId.value }
          : undefined,
      },
    );
    const examRequest = isStudent.value
      ? http.get("/exams/my-schedule")
      : Promise.resolve({ data: [] });
    const [calendar, exams] = await Promise.all([calendarRequest, examRequest]);
    if (request !== listRequest) return;
    const examEvents = (exams.data as any[]).map((exam) => ({
      id: `exam-${exam.id}`,
      academicTermId: selectedTermId.value,
      title: t("calendar.examTitle", { course: exam.courseName }),
      kind: "Exam",
      startsOn: exam.examDate,
      reminderDays: 7,
      audienceRoles: ["Student"],
      description: `${exam.startsAt?.slice(11, 16) ?? ""}—${exam.endsAt?.slice(11, 16) ?? ""} · ${[exam.buildingName, exam.classroomName].filter(Boolean).join(" ")}`,
      isEnabled: true,
      source: "ExamSchedule",
    }));
    events.value = [...calendar.data, ...examEvents];
  } catch (error) {
    if (request === listRequest) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (request === listRequest) loading.value = false;
  }
}
async function remove(item: CalendarEvent) {
  await ElMessageBox.confirm(t("calendar.messages.deleteConfirm", { title: item.title }), t("calendar.messages.deleteTitle"), {
    type: "warning",
  });
  await http.delete(`/academic-calendar/${item.id}`);
  ElMessage.success(t("calendar.messages.deleted"));
  await load();
}
onMounted(async () => {
  terms.value = (await http.get("/base-data/terms")).data;
  const requested = typeof setupTerm === "string" && terms.value.find(term => term.id === setupTerm);
  selectedTermId.value = requested?.id ?? defaultAcademicTermId(terms.value) ?? "";
  if (requested?.startDate) cursor.value = parse(requested.startDate);
  await load();
});
watch(locale, load);
</script>
<template>
  <section class="calendar-page">
    <header class="calendar-masthead page-heading">
      <div>
        <p class="eyebrow">{{ t('displayLabels.academicAlmanac') }}</p>
        <h1>{{ t('calendar.title') }}</h1>
        <p>{{ t('calendar.description') }}</p>
      </div>
      <div v-if="canManage" class="calendar-masthead-actions">
        <el-button @click="holidays?.open()">{{ t('calendar.sync.action') }}</el-button>
        <el-button type="primary" :icon="Plus" @click="editor?.open()"
          >{{ t('calendar.add') }}</el-button
        >
      </div>
    </header>
    <div class="calendar-controls">
      <el-select
        v-model="selectedTermId"
        clearable
        :placeholder="t('calendar.currentTerm')"
        @change="load"
        ><el-option
          v-for="term in terms"
          :key="term.id"
          :label="academicTermLabel(term)"
          :value="term.id"
      /></el-select>
      <div class="month-switcher">
        <el-button :icon="ArrowLeft" :aria-label="t('calendar.previousMonth')" circle text @click="shift(-1)" /><strong>{{
          monthTitle
        }}</strong
        ><el-button text @click="goToday">{{ t('calendar.today') }}</el-button
        ><el-button :icon="ArrowRight" :aria-label="t('calendar.nextMonth')" circle text @click="shift(1)" />
      </div>
      <div class="calendar-legend">
        <span class="holiday">{{ t('calendar.kinds.holiday') }}</span><span>{{ t('calendar.teachingSchedule') }}</span
        ><span class="due">{{ t('calendar.due') }}</span>
      </div>
    </div>
    <el-alert
      v-if="!canManage"
      :title="t('calendar.info')"
      type="info"
      :closable="false"
      show-icon
    />
    <div v-loading="loading" class="calendar-layout">
      <div class="calendar-board">
        <div class="weekdays">
          <span v-for="weekday in weekdays" :key="weekday"
            >{{ weekday }}</span
          >
        </div>
        <div class="calendar-grid">
          <section v-for="(week, weekIndex) in weeks" :key="weekIndex" class="calendar-week">
            <div class="week-days">
          <article
            v-for="day in week.days"
            :key="day.day"
            :class="[
              'calendar-day',
              {
                muted: !day.inMonth,
                today: day.day === today,
                weekend: day.date.getDay() === 0 || day.date.getDay() === 6,
              },
            ]"
          >
            <div class="day-number">{{ day.date.getDate() }}</div>
          </article>
            </div>
            <div v-if="week.eventSegments.length" class="week-events">
              <button
                v-for="segment in week.eventSegments"
                :key="segment.id"
                type="button"
                :style="{ gridColumn: `${segment.startColumn} / span ${segment.length}`, gridRow: segment.lane + 1 }"
                :class="['calendar-event', kindKey(segment.item.kind), { due: due(segment.item) }]"
                :title="segment.item.title"
                @click="canManage && editor?.open(segment.item)"
              ><span>{{ segment.item.title.replace(/\s*[（(].*[）)]$/, "") }}</span></button>
            </div>
          </section>
        </div>
      </div>
      <aside class="month-agenda">
        <header>
          <span>{{ t('calendar.monthAgenda') }}</span><strong>{{ t('calendar.items', { count: monthEvents.length }) }}</strong>
        </header>
        <div v-if="monthEvents.length" class="agenda-items">
          <article
            v-for="item in monthEvents"
            :key="item.id"
            :class="['agenda-item', kindKey(item.kind)]"
          >
            <time
              >{{ item.startsOn.slice(5).replace("-", " / ")
              }}<template v-if="item.endsOn && item.endsOn !== item.startsOn"
                >—{{ item.endsOn.slice(5).replace("-", " / ") }}</template
              ></time
            >
            <div>
              <b>{{ item.title }}</b>
              <p>{{ item.description || label(item.kind) }}</p>
              <small v-if="canManage"
                >{{ t('calendar.audience', { audience: audience(item) })
                }}<template v-if="due(item)"> · {{ t('calendar.dueReminder') }}</template></small
              >
            </div>
            <div v-if="canManage" class="agenda-actions">
              <el-button text @click="editor?.open(item)">{{ t('calendar.edit') }}</el-button
              ><el-button text type="danger" @click="remove(item)"
                >{{ t('calendar.delete') }}</el-button
              >
            </div>
          </article>
        </div>
        <el-empty v-else :image-size="60" :description="t('calendar.empty')" />
      </aside>
    </div>
    <template v-if="canManage">
      <CalendarEventDialog
        ref="editor"
        :terms="terms"
        :term-id="selectedTermId"
        :roles="roles"
        :kinds="kinds"
        :today="today"
        @saved="load"
      />
      <HolidaySyncDialog ref="holidays" :term-id="selectedTermId" @synced="load" />
    </template>
  </section>
</template>
<style scoped src="./AcademicCalendarView.css"></style>
