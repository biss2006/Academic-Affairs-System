<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { formatScore as number } from "../composables/useGradeCharts";
import type { CourseOverviewItem, TeachingClassItem } from "../types/analytics";

type Item = TeachingClassItem | CourseOverviewItem;
defineProps<{
  title: string;
  items: Item[];
  selectedId?: string;
  loading: boolean;
  total: number;
  pageSize: number;
}>();
const page = defineModel<number>("page", { required: true });
const emit = defineEmits<{
  selectClass: [item: TeachingClassItem];
  selectCourse: [item: CourseOverviewItem];
  paginate: [];
}>();
const { t } = useI18n();

function itemId(item: Item) {
  return "gradeSheetId" in item ? item.gradeSheetId : item.courseId;
}

function select(item: Item) {
  if ("gradeSheetId" in item) emit("selectClass", item);
  else emit("selectCourse", item);
}
</script>

<template>
  <aside class="class-rail" v-loading="loading">
    <header>
      <strong>{{ title }}</strong>
      <small>{{ t("gradeAnalysisTemplate.countWithStatistics", { count: total }) }}</small>
    </header>
    <button
      v-for="item in items"
      :key="itemId(item)"
      type="button"
      class="class-option"
      :class="{ active: selectedId === itemId(item) }"
      :aria-pressed="selectedId === itemId(item)"
      @click="select(item)"
    >
      <span class="course-code">
        {{ item.courseCode }} · {{ "taskNumber" in item ? item.taskNumber : item.collegeName }}
      </span>
      <strong>{{ item.courseName }}</strong>
      <small v-if="'teacherNames' in item">{{
        t("gradeAnalysisTemplate.teachersCountStudents", {
          teachers:
            item.teacherNames.join(t("academicPlanning.separator")) ||
            t("gradeAnalysisTemplate.instructorNotSpecified"),
          count: item.studentCount,
        })
      }}</small>
      <small v-else>{{
        t("gradeAnalysisTemplate.classesTeachingClassesStudentsStudents", {
          classes: item.teachingClassCount,
          students: item.studentCount,
        })
      }}</small>
      <span class="option-metrics">{{
        t("gradeAnalysisTemplate.averageAveragePassRateRate", {
          average: number(item.averageScore),
          rate: number(item.passRate),
        })
      }}</span>
    </button>
    <el-empty
      v-if="!loading && !items.length"
      :image-size="72"
      :description="
        t('workflowBatch.noPublishedGradeStatisticsInYourScope')
      "
    />
    <el-pagination
      v-if="total > pageSize"
      small
      layout="prev, pager, next"
      :total="total"
      :page-size="pageSize"
      v-model:current-page="page"
      @current-change="emit('paginate')"
    />
  </aside>
</template>

<style scoped>
.class-rail {
  position: sticky;
  top: 18px;
  max-height: calc(100vh - 36px);
  overflow: auto;
  background: var(--surface-muted);
  border: 1px solid var(--line);
}
.class-rail > header {
  position: sticky;
  top: 0;
  z-index: 2;
  display: flex;
  justify-content: space-between;
  gap: 8px;
  padding: 15px 16px;
  background: #eef2f7;
  border-bottom: 1px solid var(--line);
}
.class-rail > header small {
  color: var(--muted);
}
.class-option {
  width: 100%;
  padding: 15px 16px;
  border: 0;
  border-bottom: 1px solid #e1e6ed;
  background: transparent;
  color: #475467;
  text-align: left;
  cursor: pointer;
  transition:
    background 0.18s ease,
    box-shadow 0.18s ease;
}
.class-option:hover {
  background: var(--surface);
}
.class-option.active {
  background: var(--surface);
  box-shadow: inset 4px 0 var(--blue);
}
.class-option:focus-visible {
  outline: 2px solid var(--blue);
  outline-offset: -3px;
}
.class-option > * {
  display: block;
}
.class-option strong {
  margin: 5px 0;
  color: var(--ink);
  font-size: 14px;
}
.class-option small {
  overflow: hidden;
  color: var(--muted);
  text-overflow: ellipsis;
  white-space: nowrap;
}
.course-code {
  color:var(--muted);
  font:
    11px Consolas,
    monospace;
}
.option-metrics {
  margin-top: 9px;
  color: var(--muted);
  font-size: 11px;
}
.option-metrics b {
  color: var(--blue);
  font:
    700 13px Consolas,
    monospace;
}
.class-rail :deep(.el-pagination) {
  justify-content: center;
  padding: 14px 4px;
}
@media (max-width: 820px) {
  .class-rail {
    position: static;
    max-height: 390px;
  }
}
</style>
