<script setup lang="ts">
import { useI18n } from "vue-i18n";
import type { GradeTask } from "../types/tasks";
import { taskPageSize } from "../api/tasks";

const { t } = useI18n();
defineProps<{
  tasks: GradeTask[];
  selectedTask: GradeTask | null;
  statusLabels: Record<string, string>;
  taskPage: number;
  taskTotal: number;
}>();
const emit = defineEmits<{ select: [task: GradeTask]; page: [page: number] }>();
</script>

<template>
  <aside class="grade-sheet-list">
    <button
      v-for="task in tasks"
      :key="task.id"
      type="button"
      :class="{ active: selectedTask?.id === task.id }"
      @click="emit('select', task)"
    >
      <span>{{ task.courseCode }} · {{ task.taskNumber }}</span>
      <b>{{ task.courseName }}</b>
      <small
        >{{ task.teacherNames.join(t("academicPlanning.separator")) }} ·
        {{ task.classNames.join(t("academicPlanning.separator")) }}</small
      >
      <i :class="task.sheet?.status?.toLowerCase()">
        {{
          task.sheet
            ? statusLabels[task.sheet.status]
            : t("gradesTemplate.noGradeSheet")
        }}{{ task.sheet?.isArchived ? t("gradesTemplate.archived") : "" }}
        <template v-if="task.sheet?.pendingBatchCount">{{
          t("gradesTemplate.countBatchesPendingReview", {
            count: task.sheet.pendingBatchCount,
          })
        }}</template>
        <template v-else-if="task.sheet?.approvedBatchCount">{{
          t("gradesTemplate.countBatchesAwaitingPublication", {
            count: task.sheet.approvedBatchCount,
          })
        }}</template>
        <template
          v-else-if="
            task.sheet?.partialPublishedStudentCount &&
            task.sheet.status !== 'Published'
          "
          >{{
            t("gradesTemplate.countStudentsPublishedEarly", {
              count: task.sheet.partialPublishedStudentCount,
            })
          }}</template
        >
      </i>
    </button>
    <el-empty
      v-if="!tasks.length"
      :description="t('workflowBatch.noTeachingClassesAvailableToManage')"
    />
    <el-pagination
      v-if="taskTotal > taskPageSize"
      class="grade-task-pagination"
      small
      layout="prev, pager, next"
      :current-page="taskPage"
      :page-size="taskPageSize"
      :total="taskTotal"
      @current-change="emit('page', $event)"
    />
  </aside>
</template>

<style scoped>
.grade-task-pagination {
  justify-content: center;
  padding: 14px 8px;
  border-top: 1px solid var(--line);
}
</style>
