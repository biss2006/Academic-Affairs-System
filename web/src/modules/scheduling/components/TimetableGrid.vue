<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed } from "vue";
import { type TimetableEntry, entryKey, timetableLanes, withLaneStyle } from "../timetableLayout";

interface GridEntry extends TimetableEntry {
  kind?: string;
  courseName: string;
  experimentProjectName?: string;
  examPlanName?: string;
  teacherNames: string[];
}

const props = defineProps<{
  entries: GridEntry[];
  maxPeriods: number;
  slotMap: Map<number, { startsAt: string; endsAt: string }>;
  weekdays: string[];
  weekdayDate: (day: number) => string;
  selectedDay?: number;
  selectedDayDate?: string;
  selectedWeekLabel?: string;
  experimentMode: (entry: GridEntry) => string;
  location: (entry: GridEntry) => string;
  entryTiming: (entry: GridEntry) => string;
}>();
const { t } = useI18n();
const daily = computed(() => props.selectedDay !== undefined);
const offset = computed(() => daily.value ? 0 : 1);
const lanes = computed(() => timetableLanes(props.entries));

function entryStyle(entry: GridEntry) {
  return withLaneStyle(entry, lanes.value, {
    gridColumn: String(daily.value ? 2 : entry.dayOfWeek + 1),
    gridRow: `${entry.startPeriod + offset.value} / span ${entry.periodCount}`,
  });
}
function formatTime(value: string) {
  return value?.slice(0, 5) ?? "";
}
</script>

<template>
  <div :class="daily ? 'day-view' : 'timetable-scroll'">
    <header v-if="selectedDay !== undefined">
      <div>
        <strong
          >{{ weekdays[selectedDay] }} · {{ selectedDayDate }}</strong
        >
        <small>{{ selectedWeekLabel }}</small>
      </div>
      <span>{{
        t(
          "timetableTemplate.countActivitiesConsecutiveClassesOccupyTheirActualNumberOfPeriods",
          { count: entries.length },
        )
      }}</span>
    </header>
    <div
      :class="daily ? 'day-grid' : 'week-grid'"
      :style="{ gridTemplateRows: daily ? `repeat(${maxPeriods}, 92px)` : `48px repeat(${maxPeriods}, 110px)` }"
    >
      <template v-if="!daily">
        <div class="grid-corner">{{ t("attendanceBatch.period") }}</div>
        <div v-for="day in 7" :key="`head-${day}`" class="day-head">
          <strong>{{ weekdays[day] }}</strong>
          <small v-if="weekdayDate(day)">{{ weekdayDate(day) }}</small>
        </div>
      </template>
      <template v-for="period in maxPeriods" :key="`period-${period}`">
        <div :class="daily ? 'day-period-label' : 'period-head'" :style="{ gridRow: String(period + offset) }">
          <strong>{{ t("timetableTemplate.periodPeriod", { period }) }}</strong>
          <span v-if="slotMap.has(period)">
            {{ formatTime(slotMap.get(period)!.startsAt) }}—{{ formatTime(slotMap.get(period)!.endsAt) }}
          </span>
        </div>
        <div
          v-for="day in daily ? 1 : 7"
          :key="`cell-${period}-${day}`"
          :class="daily ? 'day-grid-cell' : 'grid-cell'"
          :style="{ gridColumn: String(day + 1), gridRow: String(period + offset) }"
        />
      </template>
      <article
        v-for="entry in entries"
        :key="entryKey(entry)"
        :class="{
          'course-block': !daily,
          'day-course-block': daily,
          'exam-block': entry.isExam,
          'experiment-block': entry.isExperiment,
          'scheduled-experiment-block':
            !entry.isExperiment && entry.kind === 'Experiment',
        }"
        :style="entryStyle(entry)"
      >
        <strong>
          <span v-if="entry.isExam" class="entry-kind">{{
            t("businessLabels.exam")
          }}</span>
          <span
            v-if="entry.isExperiment"
            class="entry-kind experiment-kind"
            >{{ t("attendanceBatch.lab") }}</span
          >
          <span
            v-if="!entry.isExperiment && entry.kind === 'Experiment'"
            class="entry-kind scheduled-experiment-kind"
            >{{ t("attendanceBatch.labClass") }}</span
          >
          {{
            entry.isExperiment
              ? entry.experimentProjectName
              : entry.courseName
          }}
        </strong>
        <span v-if="entry.isExam && entry.examPlanName">{{
          entry.examPlanName
        }}</span>
        <span v-if="entry.isExperiment">
          {{ entry.courseName }} · {{ experimentMode(entry) }}
        </span>
        <span>{{
          entry.teacherNames.join(t("academicPlanning.separator")) ||
          t("timetableTemplate.instructorToBeAssigned")
        }}</span>
        <span>{{ location(entry) }}</span>
        <small>{{ entryTiming(entry) }}</small>
      </article>
      <span v-if="daily && !entries.length" class="day-no-courses">
        {{ t("attendanceBatch.noTeachingActivitiesOnThisDay") }}
      </span>
    </div>
  </div>
</template>

<style scoped>
.timetable-scroll {
  overflow: auto;
}
.week-grid {
  min-width: 1120px;
  display: grid;
  grid-template-columns: 92px repeat(7, minmax(140px, 1fr));
  position: relative;
}
.grid-corner,
.day-head,
.period-head {
  z-index: 2;
  background: #f3f6f8;
  border: 1px solid var(--line);
  color: #3f5366;
}
.grid-corner,
.day-head {
  display: grid;
  place-items: center;
  font-weight: 700;
}
.day-head {
  align-content: center;
  gap: 2px;
}
.day-head small {
  color: #7a8996;
  font-size: 10px;
  font-weight: 500;
}
.grid-corner {
  grid-column: 1;
  grid-row: 1;
}
.day-head {
  grid-row: 1;
}
.day-head:nth-of-type(2) {
  grid-column: 2;
}
.day-head:nth-of-type(3) {
  grid-column: 3;
}
.day-head:nth-of-type(4) {
  grid-column: 4;
}
.day-head:nth-of-type(5) {
  grid-column: 5;
}
.day-head:nth-of-type(6) {
  grid-column: 6;
}
.day-head:nth-of-type(7) {
  grid-column: 7;
}
.day-head:nth-of-type(8) {
  grid-column: 8;
}
.period-head {
  grid-column: 1;
  display: grid;
  place-content: center;
  gap: 4px;
  text-align: center;
}
.period-head span {
  color: #7c8b98;
  font-size: 11px;
}
.grid-cell {
  border: 1px solid #e4e9ee;
  background: var(--surface);
}
.course-block {
  z-index: 3;
  margin: 4px;
  padding: 9px 10px;
  overflow: hidden;
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  gap: 4px;
  border-left: 4px solid #176b87;
  background: #e9f3f5;
  color: #24475a;
  box-shadow: 0 2px 5px rgba(23, 50, 77, 0.08);
}
.course-block strong {
  color: #123a4b;
  font-size: 14px;
}
.course-block span {
  font-size: 12px;
}
.course-block small {
  margin-top: auto;
  color: #5f7885;
  font-size: 11px;
}
.course-block.exam-block,
.day-course-block.exam-block {
  border-left-color: #b65b32;
  background: #fff1e8;
  color: #70442f;
}
.course-block.exam-block strong,
.day-course-block.exam-block strong {
  color: #78391e;
}
.course-block.exam-block small,
.day-course-block.exam-block small {
  color: #8b5b43;
}
.course-block.experiment-block,
.day-course-block.experiment-block {
  border-left-color: #168276;
  background: #e7f5f1;
  color: #315f59;
}
.course-block.experiment-block strong,
.day-course-block.experiment-block strong {
  color: #155b53;
}
.course-block.experiment-block small,
.day-course-block.experiment-block small {
  color: #527a74;
}
.entry-kind {
  display: inline-block;
  margin-right: 5px;
  padding: 1px 5px;
  border-radius: var(--radius-xs);
  background: #b65b32;
  color: #fff;
  font-size: 10px !important;
  line-height: 1.5;
  vertical-align: 1px;
}
.entry-kind.experiment-kind {
  background: #168276;
}
.course-block.scheduled-experiment-block,
.day-course-block.scheduled-experiment-block {
  border-left-color: #b77819;
  background: #fff6df;
  color: #73521f;
}
.course-block.scheduled-experiment-block strong,
.day-course-block.scheduled-experiment-block strong {
  color: #66430e;
}
.entry-kind.scheduled-experiment-kind {
  background: #b77819;
}
.day-view {
  border: 1px solid var(--line);
}
.day-view > header {
  padding: 14px 16px;
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  background: #173e72;
  color: #fff;
}
.day-view > header > div {
  display: grid;
  gap: 3px;
}
.day-view > header strong {
  font-size: 18px;
}
.day-view > header small {
  color: #bed1e4;
  font-size: 11px;
}
.day-view > header span {
  color: #dce8f3;
  font-size: 12px;
}
.day-grid {
  display: grid;
  grid-template-columns: 120px minmax(0, 1fr);
  position: relative;
}
.day-period-label {
  z-index: 2;
  grid-column: 1;
  padding: 12px;
  display: grid;
  place-content: center;
  gap: 4px;
  border-top: 1px solid #e1e7eb;
  text-align: center;
  background: #f2f5f7;
  color: #43586a;
}
.day-period-label span {
  color: #7b8b98;
  font-size: 11px;
}
.day-grid-cell {
  border-top: 1px solid #e1e7eb;
  background: var(--surface);
}
.day-course-block {
  z-index: 3;
  margin: 4px;
  padding: 10px 12px;
  overflow: hidden;
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  gap: 4px;
  border-left: 4px solid #176b87;
  background: #e9f3f5;
  color: #395d6c;
  box-shadow: 0 2px 5px rgba(23, 50, 77, 0.08);
}
.day-course-block strong {
  color: #123a4b;
}
.day-course-block span,
.day-course-block small {
  font-size: 11px;
}
.day-course-block small {
  margin-top: auto;
  color: #5f7885;
}
.day-no-courses {
  z-index: 3;
  grid-column: 2;
  grid-row: 1;
  align-self: center;
  justify-self: center;
  color: #9aa7b1;
  font-size: 12px;
}
@media (max-width: 760px) {
  .day-view > header {
    align-items: flex-start;
    flex-direction: column;
    gap: 5px;
  }
  .day-grid {
    grid-template-columns: 90px minmax(0, 1fr);
  }
}
</style>
