import type { RouteRecordRaw } from 'vue-router'

export const assessmentRoutes: RouteRecordRaw[] = [
  {
    path: 'experiments',
    name: 'experiments',
    component: () => import('../modules/experiments/views/ExperimentsView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student'],
      pluginId: 'mingxu.experiments',
    },
  },
  {
    path: 'experiment-grades',
    name: 'experiment-grades',
    component: () => import('../modules/experiments/views/ExperimentGradesView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student'],
      pluginId: 'mingxu.experiments',
    },
  },
  {
    path: 'course-selections',
    name: 'course-selections',
    component: () => import('../modules/course-selection/views/CourseSelectionView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student'],
    },
  },
  {
    path: 'course-equivalency-rules',
    name: 'course-equivalency-rules',
    component: () => import('../modules/teaching/views/CourseEquivalencyRulesView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'] },
  },
  {
    path: 'course-enrollments',
    name: 'course-enrollments',
    component: () => import('../modules/course-selection/views/CourseEnrollmentManagementView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'] },
  },
  {
    path: 'grades',
    name: 'grades',
    component: () => import('../modules/grades/views/GradesView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student', 'Counselor'],
    },
  },
  {
    path: 'academic-overview',
    name: 'academic-overview',
    component: () => import('../modules/grades/views/AcademicOverviewView.vue'),
    meta: { roles: ['Student'] },
  },
  {
    path: 'grades/:sheetId/statistics',
    name: 'course-grade-statistics',
    component: () => import('../modules/grades/views/CourseGradeStatisticsView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader', 'Counselor', 'Student'],
    },
  },
  {
    path: 'grade-analytics',
    name: 'grade-analytics',
    component: () => import('../modules/grades/views/GradeAnalyticsView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader', 'Teacher'],
      pluginId: 'mingxu.statistics',
    },
  },
  {
    path: 'event-analytics',
    name: 'event-analytics',
    component: () => import('../modules/statistics/views/EventAnalyticsView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader'],
      pluginId: 'mingxu.statistics',
    },
  },
  {
    path: 'other-exams',
    name: 'other-exams',
    component: () => import('../modules/examinations/views/OtherExamsView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'Student'], pluginId: 'mingxu.examinations' },
  },
  {
    path: 'physical-fitness',
    name: 'physical-fitness',
    component: () => import('../modules/physical-fitness/views/PhysicalFitnessView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'PhysicalEducationAdmin', 'CollegeAdmin', 'Counselor', 'Student'], pluginId: 'mingxu.physical-fitness' },
  },
  {
    path: 'comprehensive-assessments',
    name: 'comprehensive-assessments',
    component: () => import('../modules/comprehensive-assessments/views/ComprehensiveAssessmentsView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'CollegeAdmin', 'Counselor', 'Leader', 'Student'], pluginId: 'mingxu.comprehensive-assessment' },
  },
  {
    path: 'exams',
    name: 'exams',
    component: () => import('../modules/examinations/views/ExamsView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'Teacher', 'Student'], pluginId: 'mingxu.examinations' },
  },
  {
    path: 'makeup-exams',
    name: 'makeup-exams',
    component: () => import('../modules/examinations/views/MakeupExamsView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'Teacher', 'Student'], pluginId: 'mingxu.examinations' },
  },
  {
    path: 'course-adjustments',
    name: 'course-adjustments',
    component: () => import('../modules/scheduling/views/CourseAdjustmentsView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher'],
    },
  },
]
