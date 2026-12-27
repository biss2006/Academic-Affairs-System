<script setup lang="ts">
import { computed, reactive } from "vue";
import { useI18n } from "vue-i18n";
import type { ClassOptions } from "../types/taskOptions";

const { t } = useI18n();
const props = defineProps<ClassOptions>();
const classIds = defineModel<string[]>({ required: true });
const filters = reactive({
  keyword: "",
  collegeId: undefined as string | undefined,
  majorId: undefined as string | undefined,
  grade: undefined as number | undefined,
});
const classColleges = computed(() => {
  const result = new Map<string, string>();
  props.majors.forEach((item) => result.set(item.collegeId, item.collegeName));
  return [...result]
    .map(([id, name]) => ({ id, name }))
    .sort((a, b) => a.name.localeCompare(b.name, "zh-CN"));
});
const majorById = computed(
  () => new Map(props.majors.map((item) => [item.id, item])),
);
const classGrades = computed(() =>
  [...new Set(props.availableClasses.map((item) => item.grade))].sort(
    (a, b) => b - a,
  ),
);
const classMajors = computed(() => {
  const majorIds = new Set(props.availableClasses.map((item) => item.majorId));
  return props.majors
    .filter((item) =>
      item.isEnabled && majorIds.has(item.id) &&
      (!filters.collegeId || item.collegeId === filters.collegeId),
    )
    .sort((a, b) => a.code.localeCompare(b.code));
});
const filteredClasses = computed(() => props.availableClasses.filter(classMatches));

function classMatches(item: ClassOptions["availableClasses"][number]) {
  const keyword = filters.keyword.trim().toLocaleLowerCase();
  const major = majorById.value.get(item.majorId);
  return (
    (!keyword ||
      item.code.toLocaleLowerCase().includes(keyword) ||
      item.name.toLocaleLowerCase().includes(keyword) ||
      item.majorName.toLocaleLowerCase().includes(keyword)) &&
    (!filters.collegeId || major?.collegeId === filters.collegeId) &&
    (!filters.majorId || item.majorId === filters.majorId) &&
    (!filters.grade || item.grade === filters.grade)
  );
}

function onClassCollegeChanged() {
  if (
    filters.majorId &&
    majorById.value.get(filters.majorId)?.collegeId !== filters.collegeId
  ) {
    filters.majorId = undefined;
  }
}

function selectFilteredClasses() {
  const selected = new Set(classIds.value);
  filteredClasses.value.forEach((item) => selected.add(item.id));
  classIds.value = [...selected];
}

function clearFilteredClasses() {
  const filteredIds = new Set(filteredClasses.value.map((item) => item.id));
  classIds.value = classIds.value.filter((id) => !filteredIds.has(id));
}
</script>

<template>
  <div class="class-picker">
    <div class="option-filter-grid classes">
      <el-input
        v-model="filters.keyword"
        clearable
        :placeholder="t('teachingTaskTemplate.classCodeNameOrMajor')"
      />
      <el-select
        v-model="filters.collegeId"
        clearable
        :placeholder="t('businessLabels.allColleges')"
        @change="onClassCollegeChanged"
      >
        <el-option
          v-for="item in classColleges"
          :key="item.id"
          :label="item.name"
          :value="item.id"
        />
      </el-select>
      <el-select
        v-model="filters.majorId"
        clearable
        :placeholder="t('businessLabels.allMajors')"
      >
        <el-option
          v-for="item in classMajors"
          :key="item.id"
          :label="item.name"
          :value="item.id"
        />
      </el-select>
      <el-select
        v-model="filters.grade"
        clearable
        :placeholder="t('businessLabels.allGrades')"
      >
        <el-option
          v-for="grade in classGrades"
          :key="grade"
          :label="t('timetableTemplate.enrolledYear', { year: grade })"
          :value="grade"
        />
      </el-select>
    </div>
    <div class="class-picker-actions">
      <span>{{
        t("teachingTaskTemplate.filteredClassesMatchSelectedSelected", {
          filtered: filteredClasses.length,
          selected: classIds?.length ?? 0,
        })
      }}</span>
      <div>
        <el-button
          link
          type="primary"
          @click="selectFilteredClasses"
          >{{ t("workflowBatch.selectFilteredResults") }}</el-button
        >
        <el-button
          link
          @click="clearFilteredClasses"
          >{{
            t("teachingTaskTemplate.clearFilteredSelection")
          }}</el-button
        >
      </div>
    </div>
  </div>
  <el-select
    v-model="classIds"
    multiple
    filterable
    collapse-tags
    collapse-tags-tooltip
  >
    <el-option
      v-for="item in filteredClasses"
      :key="item.id"
      :label="`${item.code} · ${item.name}`"
      :value="item.id"
    />
  </el-select>
</template>
