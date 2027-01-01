<script setup lang="ts">
import { Refresh, Search } from "@element-plus/icons-vue"
import type { useCurriculumPage } from '../composables/useCurriculumPage'

const { state } = defineProps<{ state: ReturnType<typeof useCurriculumPage>['curriculumFilters'] }>()
const {
  t, colleges, query, resetCursor, statusLabels, isCollegeAdmin, filteredMajors, availableGrades,
  loadPlans, resetFilters, changeCollege,
} = state
</script>

<template>
  <section class="curriculum-filter">
    <el-input
      v-model="query.keyword"
      :prefix-icon="Search"
      clearable
      :placeholder="t('batchBusiness.searchPlanVersionOrMajor')"
      @keyup.enter="
        resetCursor();
        loadPlans(false);
      "
    />
    <el-select
      v-model="query.effectiveGrade"
      clearable
      :placeholder="t('businessLabels.allGrades')"
    >
      <el-option
        v-for="grade in availableGrades"
        :key="grade"
        :label="t('curriculumTemplate.enrolledGrade', { grade })"
        :value="grade"
      />
    </el-select>
    <el-select
      v-model="query.collegeId"
      clearable
      :disabled="isCollegeAdmin"
      :placeholder="t('businessLabels.allColleges')"
      @change="changeCollege"
    >
      <el-option
        v-for="item in colleges"
        :key="item.id"
        :label="item.name"
        :value="item.id"
      />
    </el-select>
    <el-select
      v-model="query.majorId"
      clearable
      filterable
      :placeholder="t('businessLabels.allMajors')"
    >
      <el-option
        v-for="item in filteredMajors"
        :key="item.id"
        :label="item.name"
        :value="item.id"
      />
    </el-select>
    <el-select
      v-model="query.status"
      clearable
      :placeholder="t('businessLabels.allStatus')"
    >
      <el-option
        v-for="(label, value) in statusLabels"
        :key="value"
        :label="label"
        :value="value"
      />
    </el-select>
    <el-button
      type="primary"
      @click="
        resetCursor();
        loadPlans(false);
      "
      >{{ t("businessLabels.search") }}</el-button
    >
    <el-button :icon="Refresh" @click="resetFilters">{{
      t("businessLabels.reset")
    }}</el-button>
  </section>
</template>
