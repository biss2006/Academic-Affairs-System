<script setup lang="ts">
import { useI18n } from "vue-i18n";
defineProps<{
  tasks: any[];
  selectedTask: any;
  taskTotal: number;
  taskPage: number;
  taskPageSize: number;
}>();
const emit = defineEmits<{ select: [task: any]; page: [page: number] }>();
const { t } = useI18n();
</script>

<template>
  <aside class="attendance-task-list">
    <button
      v-for="task in tasks"
      :key="task.id"
      type="button"
      :class="{
        active: selectedTask?.id === task.id,
        'is-archived': task.status === 'Closed',
      }"
      @click="emit('select', task)"
    >
      <span>{{ task.courseCode }} · {{ task.taskNumber }}</span>
      <b>{{ task.courseName }}</b>
      <small>{{
        t(
          "teacherAttendanceTemplate.termStudentsStudentsSheetsAttendanceSheetsArchived",
          {
            term: task.termName,
            students: task.studentCount,
            sheets: task.sheetCount,
            archived:
              task.status === "Closed"
                ? t("teacherAttendanceTemplate.archived")
                : "",
          },
        )
      }}</small>
    </button>
    <el-empty
      v-if="!tasks.length"
      :description="
        t('attendanceBatch.noTeachingClassesAreAvailableForAttendance')
      "
    />
    <el-pagination
      v-if="taskTotal > taskPageSize"
      small
      background
      layout="prev, pager, next"
      :current-page="taskPage"
      :page-size="taskPageSize"
      :total="taskTotal"
      @current-change="emit('page', $event)"
    />
  </aside>
</template>

<style scoped>
.attendance-task-list {
  border-right: 1px solid var(--line);
  overflow-y: auto;
  max-height: 720px;
}
.attendance-task-list button {
  display: grid;
  gap: 3px;
  width: 100%;
  padding: 12px 14px;
  border: none;
  border-bottom: 1px solid var(--line);
  background: none;
  cursor: pointer;
  text-align: left;
  transition: background 0.15s;
}
.attendance-task-list button:hover {
  background: var(--surface-muted);
}
.attendance-task-list button.active {
  padding-left: 11px;
  color: var(--indigo);
  background: var(--selection-surface);
  border-left: 3px solid var(--selection-border);
}
.attendance-task-list button.is-archived {
  color: var(--muted);
  background: var(--surface-muted);
}
.attendance-task-list button > span {
  color: #00665e;
  font:
    700 10px/1.2 Consolas,
    monospace;
}
.attendance-task-list button > b {
  font-size: 13px;
}
.attendance-task-list button > small {
  color: var(--muted);
  font-size: 10px;
}
.attendance-task-list :deep(.el-pagination) {
  justify-content: center;
  padding: 10px;
  border-top: 1px solid var(--line);
}
@media (prefers-reduced-motion: reduce) {
  .attendance-task-list button {
    transition: none;
  }
}

@media (max-width: 1100px) {
  .attendance-task-list {
    max-height: 200px;
    border-right: none;
    border-bottom: 1px solid var(--line);
  }
}
</style>
