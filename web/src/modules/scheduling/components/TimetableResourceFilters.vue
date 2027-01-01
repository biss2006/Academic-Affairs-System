<script setup lang="ts">
import TimetableBatchExport from "../components/TimetableBatchExport.vue"
import type { useTimetablePage } from '../composables/useTimetablePage'

const { state } = defineProps<{ state: ReturnType<typeof useTimetablePage>['timetableResourceFilters'] }>()
const {
  t, isMine, isTeacherView, isManager, terms, colleges, campuses, termId, planId, resourceType,
  grade, collegeId, majorId, classId, teacherId, campusId, buildingId, classroomId, grades,
  filteredMajors, filteredClasses, filteredTeachers, filteredBuildings, filteredClassrooms,
  batchResources, onGradeChanged, onCollegeChanged, onMajorChanged, onCampusChanged,
  onBuildingChanged, onResourceTypeChanged, resourcesReady,
} = state
</script>

<template>
  <section v-if="!isMine && !isTeacherView" class="resource-filter-panel">
    <div v-if="isManager" class="resource-type-tabs">
      <el-radio-group v-model="resourceType" @change="onResourceTypeChanged">
        <el-radio-button value="Class">{{
          t("attendanceBatch.classTimetable")
        }}</el-radio-button>
        <el-radio-button value="Teacher">{{
          t("attendanceBatch.teacherTimetable")
        }}</el-radio-button>
        <el-radio-button value="Classroom">{{
          t("attendanceBatch.venueTimetable")
        }}</el-radio-button>
      </el-radio-group>
    </div>
    <div v-if="resourceType === 'Class'" class="hierarchy-filters">
      <el-select
        v-model="grade"
        clearable
        :placeholder="t('businessLabels.allGrades')"
        @change="onGradeChanged"
      >
        <el-option
          v-for="item in grades"
          :key="item"
          :label="t('timetableTemplate.enrolledYear', { year: item })"
          :value="item"
        />
      </el-select>
      <el-select
        v-model="collegeId"
        clearable
        :placeholder="t('businessLabels.allColleges')"
        @change="onCollegeChanged"
      >
        <el-option
          v-for="item in colleges"
          :key="item.id"
          :label="item.name"
          :value="item.id"
        />
      </el-select>
      <el-select
        v-model="majorId"
        clearable
        :placeholder="t('businessLabels.allMajors')"
        @change="onMajorChanged"
      >
        <el-option
          v-for="item in filteredMajors"
          :key="item.id"
          :label="item.name"
          :value="item.id"
        />
      </el-select>
      <el-select
        v-model="classId"
        filterable
        :placeholder="t('auth.activation.selectClass')"
      >
        <el-option
          v-for="item in filteredClasses"
          :key="item.id"
          :label="`${item.code} · ${item.name}`"
          :value="item.id"
        />
      </el-select>
    </div>
    <div
      v-else-if="resourceType === 'Teacher'"
      class="hierarchy-filters compact"
    >
      <el-select
        v-model="collegeId"
        clearable
        :placeholder="t('businessLabels.allColleges')"
        @change="onCollegeChanged"
      >
        <el-option
          v-for="item in colleges"
          :key="item.id"
          :label="item.name"
          :value="item.id"
        />
      </el-select>
      <el-select
        v-model="teacherId"
        filterable
        :placeholder="t('attendanceBatch.selectTeacher')"
      >
        <el-option
          v-for="item in filteredTeachers"
          :key="item.id"
          :label="`${item.teacherNumber} · ${item.name}${item.title ? ` · ${item.title}` : ''}`"
          :value="item.id"
        />
      </el-select>
    </div>
    <div v-else class="hierarchy-filters compact">
      <el-select
        v-model="campusId"
        clearable
        :placeholder="t('freeClassrooms.allCampuses')"
        @change="onCampusChanged"
      >
        <el-option
          v-for="item in campuses"
          :key="item.id"
          :label="item.name"
          :value="item.id"
        />
      </el-select>
      <el-select
        v-model="buildingId"
        clearable
        :placeholder="t('attendanceBatch.allTeachingBuildings')"
        @change="onBuildingChanged"
      >
        <el-option
          v-for="item in filteredBuildings"
          :key="item.id"
          :label="item.name"
          :value="item.id"
        />
      </el-select>
      <el-select
        v-model="classroomId"
        filterable
        :placeholder="t('repairManagement.selectClassroom')"
      >
        <el-option
          v-for="item in filteredClassrooms"
          :key="item.id"
          :label="
            t('timetableTemplate.buildingNameCapacityPeople', {
              building: item.buildingName,
              name: item.name,
              capacity: item.capacity,
            })
          "
          :value="item.id"
        />
      </el-select>
    </div>
    <small>
      {{
        t("timetableTemplate.availableCount", {
          count:
            resourceType === "Class"
              ? filteredClasses.length
              : resourceType === "Teacher"
                ? filteredTeachers.length
                : filteredClassrooms.length,
        })
      }}
    </small>
    <TimetableBatchExport
      v-if="isManager && resourcesReady"
      :key="termId + ':' + resourceType"
      :resource-type="resourceType"
      :batch-resources="batchResources"
      :term-id="termId"
      :term-name="terms.find((term) => term.id === termId)?.name ?? ''"
      :plan-id="planId"
    />
  </section>
</template>
<style scoped>
.resource-filter-panel {
  padding: 16px 18px;
  display: grid;
  grid-template-columns: auto minmax(0, 1fr) auto;
  align-items: center;
  gap: 14px;
  border: 1px solid var(--line);
  border-left: 4px solid var(--teal);
  border-radius: var(--radius-card);
  background: var(--surface);
}
.resource-type-tabs {
  flex-shrink: 0;
}
.hierarchy-filters {
  min-width: 0;
  display: grid;
  grid-template-columns: repeat(4, minmax(140px, 1fr));
  gap: 10px;
}
.hierarchy-filters.compact {
  grid-template-columns: repeat(3, minmax(170px, 260px));
}
.resource-filter-panel > small {
  color:var(--muted);
  white-space: nowrap;
}
@media (max-width: 1100px) {
  .resource-filter-panel {
    grid-template-columns: 1fr;
  }
  .hierarchy-filters {
    grid-template-columns: repeat(2, minmax(150px, 1fr));
  }
  .resource-filter-panel > small {
    white-space: normal;
  }
}
@media (max-width: 760px) {
  .hierarchy-filters,
  .hierarchy-filters.compact {
    grid-template-columns: 1fr;
  }
}
</style>
