<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { entryKey } from "../timetableLayout";

defineProps<{
  sortedExamEntries: any[];
  sortedExperimentEntries: any[];
  weekdays: string[];
  formatActivityDate: (value?: string, fallback?: string) => string;
  formatExamDate: (value?: string) => string;
  location: (entry: any) => string;
  experimentMode: (entry: any) => string;
}>();
const { t } = useI18n();
</script>

<template>
  <section
    v-if="sortedExamEntries.length"
    class="exam-overview"
  >
    <header>
      <div>
        <span>{{ t("dashboard.student.sections.exams") }}</span>
        <strong>{{ t("attendanceBatch.publishedExamSchedule") }}</strong>
      </div>
      <small>{{
        t("timetableTemplate.countExamsSortedByExamDate", {
          count: sortedExamEntries.length,
        })
      }}</small>
    </header>
    <div class="exam-overview-list">
      <article v-for="entry in sortedExamEntries" :key="entryKey(entry)">
        <div class="exam-date">
          <strong>{{ formatExamDate(entry.examDate) }}</strong>
          <span>{{ weekdays[entry.dayOfWeek] }}</span>
          <small>{{
            t("timetableTemplate.weekWeek", { week: entry.startWeek })
          }}</small>
        </div>
        <div class="exam-summary">
          <span
            >{{ entry.courseCode }} ·
            {{
              entry.examPlanName || t("timetableTemplate.publishedExam")
            }}</span
          >
          <strong>{{ entry.courseName }}</strong>
          <p>{{ location(entry) }}</p>
          <small>
            {{
              t("timetableTemplate.weekWeekPeriodsStartEnd", {
                week: entry.startWeek,
                start: entry.startPeriod,
                end: entry.startPeriod + entry.periodCount - 1,
              })
            }}
          </small>
          <small v-if="entry.examRoomCount > 1">
            {{
              t(
                "timetableTemplate.instructorTeachersStudentsCanSignInToViewTheirRoomAndInvigilators",
                {
                  teachers:
                    entry.teacherNames.join(
                      t("academicPlanning.separator"),
                    ) || t("timetableTemplate.toBeAssigned"),
                },
              )
            }}
          </small>
          <small v-else>{{
            entry.teacherNames.join(t("academicPlanning.separator")) ||
            t("timetableTemplate.invigilatorToBeAssigned")
          }}</small>
        </div>
      </article>
    </div>
  </section>

  <section
    v-if="sortedExperimentEntries.length"
    class="exam-overview experiment-overview"
  >
    <header>
      <div>
        <span>{{ t("attendanceBatch.labSchedule") }}</span>
        <strong>{{ t("attendanceBatch.myLabSchedule") }}</strong>
      </div>
      <small>{{
        t("timetableTemplate.countLabsBookingChangesSyncAutomatically", {
          count: sortedExperimentEntries.length,
        })
      }}</small>
    </header>
    <div class="exam-overview-list">
      <article
        v-for="entry in sortedExperimentEntries"
        :key="entryKey(entry)"
      >
        <div class="exam-date">
          <strong>{{
            formatActivityDate(
              entry.experimentDate,
              t("timetableTemplate.dateToBeDetermined"),
            )
          }}</strong>
          <span>{{ weekdays[entry.dayOfWeek] }}</span>
          <small>{{
            t("timetableTemplate.weekWeek", { week: entry.startWeek })
          }}</small>
        </div>
        <div class="exam-summary">
          <span
            >{{ entry.experimentProjectCode }} ·
            {{ experimentMode(entry) }}</span
          >
          <strong>{{ entry.experimentProjectName }}</strong>
          <p>{{ entry.courseName }} · {{ location(entry) }}</p>
          <small>
            {{
              t("timetableTemplate.weekWeekPeriodsStartEnd", {
                week: entry.startWeek,
                start: entry.startPeriod,
                end: entry.startPeriod + entry.periodCount - 1,
              })
            }}
          </small>
          <small>{{
            entry.teacherNames.join(t("academicPlanning.separator")) ||
            t("timetableTemplate.labInstructorToBeAssigned")
          }}</small>
        </div>
      </article>
    </div>
  </section>
</template>

<style scoped>
.exam-overview {
  margin-top: 20px;
  border: 1px solid #e2d6cf;
  background: #fffaf7;
}
.exam-overview > header {
  padding: 14px 16px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  border-bottom: 1px solid #eaded7;
  background: #fff5ef;
}
.exam-overview > header > div {
  display: flex;
  align-items: baseline;
  gap: 10px;
}
.exam-overview > header span {
  color: #a34f2b;
  font:
    700 10px/1.4 Consolas,
    monospace;
  letter-spacing: 0.08em;
}
.exam-overview > header strong {
  color: #633824;
  font-size: 15px;
}
.exam-overview > header small {
  color: #8e6f60;
}
.exam-overview-list {
  padding: 14px;
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(320px, 1fr));
  gap: 12px;
}
.exam-overview-list article {
  min-width: 0;
  display: grid;
  grid-template-columns: 88px minmax(0, 1fr);
  border: 1px solid #eadbd2;
  border-left: 4px solid #b65b32;
  background: var(--surface);
}
.exam-date {
  padding: 13px 10px;
  display: grid;
  align-content: start;
  gap: 4px;
  border-right: 1px solid #efe3dc;
  background: #fff7f2;
  text-align: center;
}
.exam-date strong {
  color: #8c4022;
  font-size: 14px;
}
.exam-date span {
  color: #76594b;
  font-size: 12px;
}
.exam-date small {
  color: #9a7a6b;
  font-size: 11px;
}
.exam-summary {
  min-width: 0;
  padding: 12px 14px;
  display: grid;
  gap: 5px;
}
.exam-summary > span {
  overflow: hidden;
  color: #a0502d;
  font:
    700 10px/1.4 Consolas,
    monospace;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.exam-summary > strong {
  color: #533225;
  font-size: 15px;
}
.exam-summary p {
  margin: 0;
  color: #6e584e;
  font-size: 12px;
}
.exam-summary small {
  color: #8a7469;
  font-size: 11px;
  line-height: 1.5;
}
.experiment-overview {
  border-color: #cfe4df;
  background: #f8fcfb;
}
.experiment-overview > header {
  border-bottom-color: #d8ebe7;
  background: #eff9f6;
}
.experiment-overview > header span {
  color: #168276;
}
.experiment-overview > header strong {
  color: #174f49;
}
.experiment-overview > header small {
  color: #63827d;
}
.experiment-overview .exam-overview-list article {
  border-color: #d5e8e4;
  border-left-color: #168276;
}
.experiment-overview .exam-date {
  border-right-color: #dbece8;
  background: #f0faf7;
}
.experiment-overview .exam-date strong {
  color: #176b62;
}
.experiment-overview .exam-date span {
  color: #4c706b;
}
.experiment-overview .exam-date small {
  color: #718d88;
}
.experiment-overview .exam-summary > span {
  color: #168276;
}
.experiment-overview .exam-summary > strong {
  color: #174f49;
}
.experiment-overview .exam-summary p {
  color: #506f6a;
}
.experiment-overview .exam-summary small {
  color: #6c8581;
}
@media (max-width: 760px) {
  .exam-overview > header {
    align-items: flex-start;
    flex-direction: column;
  }
  .exam-overview-list {
    grid-template-columns: 1fr;
  }
  .exam-overview-list article {
    grid-template-columns: 78px minmax(0, 1fr);
  }
}
</style>
