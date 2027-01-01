<script setup lang="ts">
import { Download, Search } from '@element-plus/icons-vue'
import { academicTermLabel, academicTermOptionClass } from '../../../utils/academicTerms'
import { useStatisticsPage } from '../composables/useStatisticsPage'

const {
  t, terms, colleges, courseCategories, activeTab, globalTermId, studentFilter, studentMajors,
  studentClasses, studentStats, studentLoading, loadStudentStats, onStudentCollegeChange,
  onStudentMajorChange, courseFilter, courseStats, courseLoading, loadCourseStats, gradeFilter,
  gradeMajors, gradeClasses, gradeStats, gradeLoading, loadGradeStats, onGradeCollegeChange,
  onGradeMajorChange, passRateFilter, passRateStats, passRateLoading, loadPassRateStats,
  workloadFilter, workloadStats, workloadLoading, loadWorkloadStats, classroomFilter,
  classroomBuildings, classroomCampuses, classroomStats, classroomLoading, loadClassroomStats,
  exportStats,
} = useStatisticsPage()
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.reports') }}</span>
        <h2>{{ t('dashboard.admin.actions.statistics.label') }}</h2>
        <p>{{ t('statisticsPage.intro') }}</p>
      </div>
      <div class="page-actions">
        <el-select v-model="globalTermId" :placeholder="t('businessLabels.selectTerm')" style="width:220px" clearable @change="() => { loadStudentStats(); loadGradeStats(); loadPassRateStats(); loadWorkloadStats(); loadClassroomStats() }">
          <el-option v-for="t in terms" :key="t.id" :label="academicTermLabel(t)" :value="t.id" :class="academicTermOptionClass(t)" />
        </el-select>
      </div>
    </section>

    <el-tabs v-model="activeTab" class="stat-tabs">
      <!-- ═══ 学生统计 ═══ -->
      <el-tab-pane :label="t('statisticsPage.students')" name="students">
        <section class="data-card" v-loading="studentLoading">
          <div class="filter-bar">
            <el-select v-model="studentFilter.collegeId" clearable :placeholder="t('businessLabels.college')" @change="onStudentCollegeChange">
              <el-option v-for="c in colleges" :key="c.id" :label="c.name" :value="c.id" />
            </el-select>
            <el-select v-model="studentFilter.majorId" clearable :placeholder="t('businessLabels.major')" @change="onStudentMajorChange">
              <el-option v-for="m in studentMajors" :key="m.id" :label="m.name" :value="m.id" />
            </el-select>
            <el-select v-model="studentFilter.classId" clearable :placeholder="t('businessLabels.class')">
              <el-option v-for="cl in studentClasses" :key="cl.id" :label="cl.name" :value="cl.id" />
            </el-select>
            <el-input-number v-model="studentFilter.grade" :min="2010" :max="2030" :placeholder="t('businessLabels.grade')" controls-position="right" style="width:140px" />
            <el-button type="primary" :icon="Search" @click="loadStudentStats">{{ t('businessLabels.search') }}</el-button>
            <el-button :icon="Download" @click="exportStats('students')">{{ t('statisticsPage.excel') }}</el-button>
          </div>
          <div class="chart-grid">
            <div id="student-college-chart" class="chart-box" />
            <div id="student-gender-chart" class="chart-box" />
            <div id="student-status-chart" class="chart-box" />
            <div id="student-trend-chart" class="chart-box" />
          </div>
          <el-collapse v-if="studentStats">
            <el-collapse-item :title="t('statisticsPage.details')">
              <el-table :data="studentStats.byCollege ?? []" size="small" max-height="300">
                <el-table-column prop="collegeName" :label="t('businessLabels.college')" />
                <el-table-column prop="count" :label="t('eventAnalytics.students')" sortable />
              </el-table>
            </el-collapse-item>
          </el-collapse>
        </section>
      </el-tab-pane>

      <!-- ═══ 课程统计 ═══ -->
      <el-tab-pane :label="t('statisticsPage.courses')" name="courses">
        <section class="data-card" v-loading="courseLoading">
          <div class="filter-bar">
            <el-select v-model="courseFilter.collegeId" clearable :placeholder="t('businessLabels.college')">
              <el-option v-for="c in colleges" :key="c.id" :label="c.name" :value="c.id" />
            </el-select>
            <el-select v-model="courseFilter.categoryId" clearable :placeholder="t('statisticsPage.category')">
              <el-option v-for="cat in courseCategories" :key="cat.id" :label="cat.name" :value="cat.id" />
            </el-select>
            <el-select v-model="courseFilter.nature" clearable :placeholder="t('courses.courseNature')">
              <el-option :label="t('courses.generalRequired')" value="GeneralRequired" />
              <el-option :label="t('courses.majorRequired')" value="MajorRequired" />
              <el-option :label="t('courses.majorElective')" value="MajorElective" />
              <el-option :label="t('courses.generalElective')" value="GeneralElective" />
              <el-option :label="t('statisticsPage.practice')" value="Practice" />
            </el-select>
            <el-button type="primary" :icon="Search" @click="loadCourseStats">{{ t('businessLabels.search') }}</el-button>
            <el-button :icon="Download" @click="exportStats('courses')">{{ t('statisticsPage.excel') }}</el-button>
          </div>
          <div class="chart-grid">
            <div id="course-college-chart" class="chart-box" />
            <div id="course-nature-chart" class="chart-box" />
            <div id="course-credit-chart" class="chart-box" />
            <div id="course-assessment-chart" class="chart-box" />
          </div>
          <el-collapse v-if="courseStats">
            <el-collapse-item :title="t('statisticsPage.details')">
              <el-table :data="courseStats.byCollege ?? []" size="small" max-height="300">
                <el-table-column prop="collegeName" :label="t('businessLabels.college')" />
                <el-table-column prop="count" :label="t('enrollmentManagement.courseCount')" sortable />
              </el-table>
            </el-collapse-item>
          </el-collapse>
        </section>
      </el-tab-pane>

      <!-- ═══ 成绩统计 ═══ -->
      <el-tab-pane :label="t('statisticsPage.grades')" name="grades">
        <section class="data-card" v-loading="gradeLoading">
          <div class="filter-bar">
            <el-select v-model="gradeFilter.collegeId" clearable :placeholder="t('businessLabels.college')" @change="onGradeCollegeChange">
              <el-option v-for="c in colleges" :key="c.id" :label="c.name" :value="c.id" />
            </el-select>
            <el-select v-model="gradeFilter.majorId" clearable :placeholder="t('businessLabels.major')" @change="onGradeMajorChange">
              <el-option v-for="m in gradeMajors" :key="m.id" :label="m.name" :value="m.id" />
            </el-select>
            <el-select v-model="gradeFilter.classId" clearable :placeholder="t('businessLabels.class')">
              <el-option v-for="cl in gradeClasses" :key="cl.id" :label="cl.name" :value="cl.id" />
            </el-select>
            <el-button type="primary" :icon="Search" @click="loadGradeStats">{{ t('businessLabels.search') }}</el-button>
            <el-button :icon="Download" @click="exportStats('grades')">{{ t('statisticsPage.excel') }}</el-button>
          </div>
          <div v-if="gradeStats?.overall" class="metrics-strip">
            <span class="metric-chip">{{ t('statisticsPage.recordsMetric', { count: gradeStats.overall.totalRecords }) }}</span>
            <span class="metric-chip">{{ t('statisticsPage.averageMetric', { value: gradeStats.overall.averageScore }) }}</span>
            <span class="metric-chip">{{ t('statisticsPage.passMetric', { value: (gradeStats.overall.passRate * 100).toFixed(1) }) }}</span>
          </div>
          <div class="chart-grid">
            <div id="grade-score-chart" class="chart-box" />
            <div id="grade-gpa-chart" class="chart-box" />
            <div id="grade-pr-college-chart" class="chart-box" />
            <div id="grade-avg-course-chart" class="chart-box" />
          </div>
          <el-collapse v-if="gradeStats">
            <el-collapse-item :title="t('statisticsPage.collegePassDetails')">
              <el-table :data="gradeStats.passRateByCollege ?? []" size="small" max-height="300">
                <el-table-column prop="collegeName" :label="t('businessLabels.college')" />
                <el-table-column :label="t('eventAnalytics.passRate')" sortable="custom">
                  <template #default="{ row }">{{ (row.passRate * 100).toFixed(1) }}%</template>
                </el-table-column>
                <el-table-column prop="averageScore" :label="t('courseStats.average')" sortable />
                <el-table-column prop="totalRecords" :label="t('statisticsPage.gradeRecords')" sortable />
              </el-table>
            </el-collapse-item>
          </el-collapse>
        </section>
      </el-tab-pane>

      <!-- ═══ 通过率统计 ═══ -->
      <el-tab-pane :label="t('statisticsPage.passRates')" name="pass-rates">
        <section class="data-card" v-loading="passRateLoading">
          <div class="filter-bar">
            <el-select v-model="passRateFilter.collegeId" clearable :placeholder="t('businessLabels.college')">
              <el-option v-for="c in colleges" :key="c.id" :label="c.name" :value="c.id" />
            </el-select>
            <el-button type="primary" :icon="Search" @click="loadPassRateStats">{{ t('businessLabels.search') }}</el-button>
            <el-button :icon="Download" @click="exportStats('pass-rates')">{{ t('statisticsPage.excel') }}</el-button>
          </div>
          <div v-if="passRateStats" class="metrics-strip">
            <span class="metric-chip">{{ t('statisticsPage.overallPassMetric', { value: (passRateStats.overallPassRate * 100).toFixed(1) }) }}</span>
            <span class="metric-chip">{{ t('statisticsPage.recordsMetric', { count: passRateStats.totalRecords }) }}</span>
          </div>
          <div class="chart-grid">
            <div id="pr-college-chart" class="chart-box" />
            <div id="pr-course-chart" class="chart-box" />
            <div id="pr-trend-chart" class="chart-box" />
            <div id="pr-nature-chart" class="chart-box" />
          </div>
          <el-collapse v-if="passRateStats">
            <el-collapse-item :title="t('statisticsPage.lowPassCourses')">
              <el-table :data="passRateStats.byCourseTopFail ?? []" size="small" max-height="300">
                <el-table-column prop="courseCode" :label="t('businessLabels.courseCode')" />
                <el-table-column prop="courseName" :label="t('businessLabels.courseName')" />
                <el-table-column :label="t('eventAnalytics.passRate')" sortable="custom">
                  <template #default="{ row }">{{ (row.passRate * 100).toFixed(1) }}%</template>
                </el-table-column>
                <el-table-column prop="total" :label="t('eventAnalytics.students')" sortable />
              </el-table>
            </el-collapse-item>
          </el-collapse>
        </section>
      </el-tab-pane>

      <!-- ═══ 教师工作量 ═══ -->
      <el-tab-pane :label="t('statisticsPage.workload')" name="teacher-workload">
        <section class="data-card" v-loading="workloadLoading">
          <div class="filter-bar">
            <el-select v-model="workloadFilter.collegeId" clearable :placeholder="t('businessLabels.college')">
              <el-option v-for="c in colleges" :key="c.id" :label="c.name" :value="c.id" />
            </el-select>
            <el-button type="primary" :icon="Search" @click="loadWorkloadStats">{{ t('businessLabels.search') }}</el-button>
            <el-button :icon="Download" @click="exportStats('teacher-workload')">{{ t('statisticsPage.excel') }}</el-button>
          </div>
          <div v-if="workloadStats?.totals" class="metrics-strip">
            <span class="metric-chip">{{ t('statisticsPage.teachersMetric', { count: workloadStats.totals.totalTeachers }) }}</span>
            <span class="metric-chip">{{ t('statisticsPage.hoursMetric', { count: workloadStats.totals.totalHours }) }}</span>
            <span class="metric-chip">{{ t('statisticsPage.averageHoursMetric', { count: workloadStats.totals.avgHoursPerTeacher }) }}</span>
          </div>
          <div class="chart-grid">
            <div id="wl-teacher-chart" class="chart-box" />
            <div id="wl-college-chart" class="chart-box" />
            <div id="wl-title-chart" class="chart-box" />
            <div id="wl-dist-chart" class="chart-box" />
          </div>
          <el-collapse v-if="workloadStats">
            <el-collapse-item :title="t('statisticsPage.workloadDetails')">
              <el-table :data="(workloadStats.byTeacher ?? []).slice(0, 50)" size="small" max-height="400">
                <el-table-column prop="teacherName" :label="t('businessLabels.name')" />
                <el-table-column prop="teacherNumber" :label="t('businessLabels.employeeNumber')" />
                <el-table-column prop="collegeName" :label="t('businessLabels.college')" />
                <el-table-column prop="title" :label="t('businessLabels.title')" />
                <el-table-column prop="totalHours" :label="t('courses.totalHours')" sortable />
                <el-table-column prop="courseCount" :label="t('enrollmentManagement.courseCount')" sortable />
                <el-table-column prop="taskCount" :label="t('statisticsPage.classCount')" sortable />
              </el-table>
            </el-collapse-item>
          </el-collapse>
        </section>
      </el-tab-pane>

      <!-- ═══ 教室利用率 ═══ -->
      <el-tab-pane :label="t('statisticsPage.classrooms')" name="classroom-utilization">
        <section class="data-card" v-loading="classroomLoading">
          <div class="filter-bar">
            <el-select v-model="classroomFilter.campusId" clearable :placeholder="t('freeClassrooms.campus')">
              <el-option v-for="c in classroomCampuses" :key="c.id" :label="c.name" :value="c.id" />
            </el-select>
            <el-select v-model="classroomFilter.buildingId" clearable :placeholder="t('businessLabels.building')">
              <el-option v-for="b in classroomBuildings" :key="b.id" :label="b.name" :value="b.id" />
            </el-select>
            <el-button type="primary" :icon="Search" @click="loadClassroomStats">{{ t('businessLabels.search') }}</el-button>
            <el-button :icon="Download" @click="exportStats('classroom-utilization')">{{ t('statisticsPage.excel') }}</el-button>
          </div>
          <div v-if="classroomStats?.totals" class="metrics-strip">
            <span class="metric-chip">{{ t('statisticsPage.classroomsMetric', { count: classroomStats.totals.totalClassrooms }) }}</span>
            <span class="metric-chip">{{ t('statisticsPage.overallUtilizationMetric', { value: (classroomStats.totals.overallUtilizationRate * 100).toFixed(1) }) }}</span>
          </div>
          <div class="chart-grid">
            <div id="cr-building-chart" class="chart-box" />
            <div id="cr-dow-chart" class="chart-box" />
            <div id="cr-slot-chart" class="chart-box" />
            <div id="cr-type-chart" class="chart-box" />
          </div>
          <el-collapse v-if="classroomStats">
            <el-collapse-item :title="t('statisticsPage.buildingDetails')">
              <el-table :data="classroomStats.byBuilding ?? []" size="small" max-height="300">
                <el-table-column prop="buildingName" :label="t('businessLabels.building')" />
                <el-table-column prop="totalClassrooms" :label="t('statisticsPage.classroomCount')" sortable />
                <el-table-column :label="t('statisticsPage.utilization')" sortable="custom">
                  <template #default="{ row }">{{ (row.utilizationRate * 100).toFixed(1) }}%</template>
                </el-table-column>
                <el-table-column prop="totalUsedPeriods" :label="t('statisticsPage.usedPeriods')" sortable />
                <el-table-column prop="totalAvailablePeriods" :label="t('statisticsPage.availablePeriods')" sortable />
              </el-table>
            </el-collapse-item>
          </el-collapse>
        </section>
      </el-tab-pane>
    </el-tabs>
  </div>
</template>
<style scoped>
.page-stack { max-width: 1400px; margin: 0 auto }
.stat-tabs { margin-top: 16px }
.stat-tabs :deep(.el-tabs__header) { margin-bottom: 12px }

.filter-bar {
  display: flex; gap: 10px; align-items: center; flex-wrap: wrap;
  margin-bottom: 16px;
}

.chart-grid {
  display: grid; grid-template-columns: repeat(2, 1fr); gap: 16px;
  margin-bottom: 12px;
}
.chart-box { width: 100%; height: 340px; background: var(--el-fill-color-lighter, #fafafa); border-radius: var(--radius-control) }

.metrics-strip {
  display: flex; gap: 16px; margin-bottom: 16px; flex-wrap: wrap;
}
.metric-chip {
  background: var(--el-color-primary-light-9, #ecf5ff); color: var(--el-color-primary, #409EFF);
  padding: 6px 16px; border-radius: var(--radius-feature); font-size: 14px;
}
.metric-chip b { margin-right: 4px }

@media (max-width: 860px) {
  .chart-grid { grid-template-columns: 1fr }
}
</style>
