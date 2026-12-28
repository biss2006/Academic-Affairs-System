<script setup lang="ts">
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed } from "vue";
import type { LabTask, ProjectOptions } from "../types/projects";

const props = defineProps<{
  options: ProjectOptions;
  selectedTask?: LabTask;
  arrangementMode: string;
}>();
const taskIds = defineModel<string[]>({ required: true });
const courseKeyword = defineModel<string>("courseKeyword", { required: true });
const offeringCollegeId = defineModel<string>("offeringCollegeId", { required: true });
const emit = defineEmits<{ search: []; change: [] }>();

const taskGroups = computed(() => {
  const groups = new Map<string, { key: string; termName: string; courseCode: string; courseName: string; tasks: LabTask[] }>();
  props.options.tasks.forEach((task) => {
    const key = `${task.academicTermId}-${task.courseId}`;
    const group = groups.get(key) ?? {
      key,
      termName: task.termName,
      courseCode: task.courseCode,
      courseName: task.courseName,
      tasks: [] as LabTask[],
    };
    group.tasks.push(task);
    groups.set(key, group);
  });
  return [...groups.values()];
});
</script>

<template>
  <el-checkbox-group
    v-model="taskIds"
    class="grouped-task-picker"
    @change="emit('change')"
  >
    <div class="task-option-filters">
      <el-select
        v-model="offeringCollegeId"
        clearable
        filterable
        :placeholder="t('courses.college')"
        @change="emit('search')"
      >
        <el-option
          v-for="college in options.colleges"
          :key="college.collegeId"
          :label="college.collegeName"
          :value="college.collegeId"
        />
      </el-select>
      <el-input
        v-model="courseKeyword"
        clearable
        :placeholder="t('experimentsTemplate.courseNameOrCode2')"
        @keyup.enter="emit('search')"
      />
      <el-button @click="emit('search')">{{
        t("businessLabels.search")
      }}</el-button>
    </div>
    <section
      v-for="group in taskGroups"
      :key="group.key"
      class="task-picker-course"
    >
      <header>
        <span>{{ group.termName }}</span>
        <b>{{ group.courseCode }} · {{ group.courseName }}</b>
      </header>
      <div>
        <el-checkbox
          v-for="task in group.tasks"
          :key="task.id"
          :value="task.id"
          :disabled="
            arrangementMode === 'SelfScheduled' &&
            !!selectedTask &&
            (task.academicTermId !== selectedTask.academicTermId ||
              task.courseId !== selectedTask.courseId)
          "
        >
          <b>{{ task.taskNumber }}</b>
          <span>{{ task.classNames.join(t('academicPlanning.separator')) || task.name }}</span>
        </el-checkbox>
      </div>
    </section>
    <el-empty
      v-if="!taskGroups.length"
      :image-size="46"
      :description="
        t(
          'experimentsTemplate.noMatchingPublishedClassesAdjustTheFilters',
        )
      "
    />
  </el-checkbox-group>
</template>

<style scoped>
.grouped-task-picker {
  display: grid;
  gap: 10px;
  max-height: 310px;
  overflow: auto;
  padding: 10px;
  border: 1px solid #d8e3e8;
  background: var(--surface);
}
.task-option-filters {
  display: grid;
  grid-template-columns: minmax(150px, 1fr) minmax(180px, 1.2fr) auto;
  gap: 8px;
}
.task-picker-course {
  overflow: hidden;
  border: 1px solid #e0e8eb;
}
.task-picker-course header {
  display: flex;
  align-items: baseline;
  gap: 8px;
  padding: 8px 10px;
  background: #f3f7f8;
}
.task-picker-course header span {
  color: #738994;
  font:
    700 10px/1 Consolas,
    monospace;
}
.task-picker-course header b {
  color: #314f60;
  font-size: 12px;
}
.task-picker-course > div {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(210px, 1fr));
  gap: 2px 12px;
  padding: 8px 10px;
}
.task-picker-course :deep(.el-checkbox) {
  height: auto;
  margin-right: 0;
  white-space: normal;
}
.task-picker-course :deep(.el-checkbox__label) {
  display: inline-flex;
  gap: 6px;
  min-width: 0;
  color: #536b78;
  font-size: 12px;
}
.task-picker-course :deep(.el-checkbox__label b) {
  flex: 0 0 auto;
  color: #284757;
}
</style>
