<script setup lang="ts">
import { useI18n } from "vue-i18n";
defineProps<{ courses: any[] }>();
const { t } = useI18n();
</script>

<template>
  <section
    class="flexible-courses"
  >
    <div class="flexible-heading">
      <div>
        <span>{{ t("attendanceBatch.flexibleCourses") }}</span>
        <strong>{{
          t("attendanceBatch.doesNotOccupyRegularClassTimeOrRooms")
        }}</strong>
      </div>
      <small>{{
        t("timetableTemplate.countCourses", {
          count: courses.length,
        })
      }}</small>
    </div>
    <div class="flexible-course-list">
      <article
        v-for="course in courses"
        :key="course.id"
      >
        <span>{{ course.courseCode }} · {{ course.taskNumber }}</span>
        <strong>{{ course.courseName }}</strong>
        <p>
          {{
            course.teacherNames.join(t("academicPlanning.separator")) ||
            t("timetableTemplate.instructorToBeAssigned")
          }}
        </p>
        <small>
          {{
            t(
              "timetableTemplate.weeksStartEndWeeklyHoursPerWeekTotalHoursTotal",
              {
                start: course.startWeek,
                end: course.endWeek,
                weekly: course.weeklyHours,
                total: course.totalHours,
              },
            )
          }}
        </small>
      </article>
    </div>
  </section>
</template>

<style scoped>
.flexible-courses {
  margin-bottom: 20px;
  border: 1px solid #cfe1dc;
  background: #f5faf8;
}
.flexible-heading {
  padding: 12px 15px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  border-bottom: 1px solid #dce9e5;
}
.flexible-heading > div {
  display: flex;
  align-items: baseline;
  gap: 10px;
}
.flexible-heading span {
  color: #176b5d;
  font-size: 12px;
  font-weight: 750;
}
.flexible-heading strong {
  color: #506c65;
  font-size: 12px;
}
.flexible-heading small {
  color: #718b84;
}
.flexible-course-list {
  padding: 12px;
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(230px, 1fr));
  gap: 10px;
}
.flexible-course-list article {
  padding: 12px 13px;
  display: grid;
  gap: 4px;
  border-left: 3px solid #2d8975;
  background: var(--surface);
}
.flexible-course-list article > span {
  color: #277766;
  font:
    700 10px/1.3 Consolas,
    monospace;
}
.flexible-course-list article strong {
  color: #173f38;
  font-size: 14px;
}
.flexible-course-list article p {
  margin: 0;
  color: #5e746f;
  font-size: 12px;
}
.flexible-course-list article small {
  color: #778b86;
  font-size: 11px;
}
</style>
