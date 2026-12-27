<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed, ref, watch } from "vue";
import { Search, Refresh } from "@element-plus/icons-vue";
import ArchiveDialog from "../../../components/ArchiveDialog.vue";
import { academicTermLabel, academicTermOptionClass, type AcademicTermLike } from "../../../utils/academicTerms";
import type { GradeTask, TaskFilters } from "../types/tasks";

const { t } = useI18n();
const props = defineProps<{
  terms: AcademicTermLike[];
  tasks: GradeTask[];
  selectedTask: GradeTask | null;
  statusLabels: Record<string, string>;
  taskTotal: number;
  canArchive: boolean;
  registerBusy: boolean;
}>();
const filters = defineModel<TaskFilters>({ required: true });
const emit = defineEmits<{ search: []; reset: []; changed: [] }>();
const archiveDialog = ref<InstanceType<typeof ArchiveDialog>>();
const archiveSelection = ref<string[]>([]);
const selectedArchiveRows = computed(() =>
  archiveSelection.value.map((id) => ({ id })),
);
const availableSheets = computed(() => props.tasks.flatMap(task =>
  task.sheet ? [{ id: task.sheet.id, label: `${task.courseName} · ${task.taskNumber}` }] : [],
));
watch(() => props.tasks, () => { archiveSelection.value = []; });
</script>

<template>
  <section class="grade-toolbar" :inert="registerBusy">
    <el-input
      v-model="filters.taskKeyword"
      clearable
      :prefix-icon="Search"
      :placeholder="
        t('workflowBatch.searchCourseCourseNumberOrTeachingClassNumber')
      "
      @keyup.enter="emit('search')"
      @clear="emit('search')"
    />
    <el-select
      v-model="filters.termId"
      clearable
      :placeholder="t('businessLabels.allTerms')"
      @change="emit('search')"
    >
      <el-option
        v-for="term in terms"
        :key="term.id"
        :label="academicTermLabel(term)"
        :value="term.id"
        :class="academicTermOptionClass(term)"
      />
    </el-select>
    <el-select
      v-model="filters.archiveFilter"
      clearable
      :placeholder="t('courses.allArchives')"
      @change="emit('search')"
      ><el-option
        :label="t('archive.notArchived')"
        :value="false" /><el-option
        :label="t('appUpdates.statuses.Archived')"
        :value="true"
    /></el-select>
    <el-select
      v-model="filters.status"
      clearable
      :placeholder="t('businessLabels.allStatus')"
      @change="emit('search')"
    >
      <el-option
        v-for="(label, value) in statusLabels"
        :key="value"
        :label="label"
        :value="value"
      />
    </el-select>
    <el-input
      v-model="filters.teacherKeyword"
      clearable
      :prefix-icon="Search"
      :placeholder="t('batchBusiness.instructorNameOrEmployeeNumber')"
      @keyup.enter="emit('search')"
      @clear="emit('search')"
    />
    <el-input
      v-model="filters.classKeyword"
      clearable
      :prefix-icon="Search"
      :placeholder="t('batchBusiness.administrativeClassMajorOrClassCode')"
      @keyup.enter="emit('search')"
      @clear="emit('search')"
    />
    <el-button :icon="Search" @click="emit('search')">{{
      t("businessLabels.search")
    }}</el-button>
    <el-button :icon="Refresh" @click="emit('reset')">{{
      t("businessLabels.reset")
    }}</el-button>
    <span>{{
      t("gradesTemplate.countTeachingClassesAvailableToManage", {
        count: taskTotal,
      })
    }}</span>
  </section>

  <div
    v-if="canArchive"
    :inert="registerBusy"
    style="display: flex; gap: 8px; flex-wrap: wrap; margin: 12px 0"
  >
    <el-select
      v-model="archiveSelection"
      multiple
      collapse-tags
      collapse-tags-tooltip
      :placeholder="t('workflowBatch.selectGradeSheetsOnThisPage')"
      style="width: 260px"
    >
      <el-option
        v-for="sheet in availableSheets"
        :key="sheet.id"
        :value="sheet.id"
        :label="sheet.label"
      />
    </el-select>
    <el-button
      :disabled="!archiveSelection.length"
      @click="archiveDialog?.open('grades', selectedArchiveRows, true)"
      >{{ t("courses.archiveMany") }}</el-button
    >
    <el-button
      :disabled="!archiveSelection.length"
      @click="archiveDialog?.open('grades', selectedArchiveRows, false)"
      >{{ t("courses.restoreMany") }}</el-button
    >
    <template v-if="selectedTask?.sheet">
      <el-button
        @click="
          archiveDialog?.open(
            'grades',
            [selectedTask.sheet],
            !selectedTask.sheet.isArchived,
          )
        "
        >{{
          selectedTask.sheet.isArchived
            ? t("gradesTemplate.restoreCurrentGradeSheet")
            : t("gradesTemplate.archiveCurrentGradeSheet")
        }}</el-button
      >
      <el-button
        @click="archiveDialog?.showHistory('grades', selectedTask.sheet.id)"
        >{{ t("courses.archiveHistory") }}</el-button
      >
    </template>
  </div>
  <ArchiveDialog ref="archiveDialog" @changed="emit('changed')" />
</template>

<style scoped>
.grade-toolbar {
  flex-wrap: wrap;
}
.grade-toolbar > .el-input {
  width: min(260px, 100%);
}
</style>
