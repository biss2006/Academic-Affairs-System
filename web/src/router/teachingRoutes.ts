import type { RouteRecordRaw } from 'vue-router'

export const teachingRoutes: RouteRecordRaw[] = [
  {
    path: 'courses',
    name: 'courses',
    component: () => import('../modules/teaching/views/CoursesView.vue'),
  },
  {
    path: 'curriculum',
    name: 'curriculum',
    component: () => import('../modules/teaching/views/CurriculumView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'] },
  },
  {
    path: 'my-curriculum',
    name: 'my-curriculum',
    component: () => import('../modules/teaching/views/StudentCurriculumView.vue'),
    meta: { roles: ['Student'] },
  },
  {
    path: 'academic-planning',
    name: 'academic-planning',
    component: () => import('../modules/teaching/views/AcademicPlanningView.vue'),
    meta: { roles: ['Student'], pluginId: 'mingxu.graduation' },
  },
  {
    path: 'teaching-tasks',
    name: 'teaching-tasks',
    component: () => import('../modules/teaching/views/TeachingTasksView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'] },
  },
  {
    path: 'teaching-preferences',
    name: 'teaching-preferences',
    component: () => import('../modules/teaching/views/TeachingPreferencesView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher'],
    },
  },
  {
    path: 'schedules',
    name: 'schedules',
    component: () => import('../modules/scheduling/views/SchedulesView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin'] },
  },
  {
    path: 'class-timetable',
    name: 'class-timetable',
    component: () => import('../modules/scheduling/views/TimetableView.vue'),
  },
  {
    path: 'my-timetable',
    name: 'my-timetable',
    component: () => import('../modules/scheduling/views/TimetableView.vue'),
    meta: { roles: ['Student', 'Teacher'], mine: true },
  },
  {
    path: 'teacher-timetable/:teacherId',
    name: 'teacher-timetable',
    component: () => import('../modules/scheduling/views/TimetableView.vue'),
    meta: { teacherView: true },
  },
  {
    path: 'teacher-roster',
    name: 'teacher-roster',
    component: () => import('../modules/course-selection/views/TeacherRosterView.vue'),
    meta: { roles: ['SuperAdmin', 'Teacher'] },
  },
  {
    path: 'teacher-attendance',
    name: 'teacher-attendance',
    component: () => import('../modules/attendance/views/TeacherAttendanceView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Counselor'] },
  },
  {
    path: 'teaching-monitoring',
    name: 'teaching-monitoring',
    component: () => import('../modules/teaching/views/TeachingMonitoringView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader'] },
  },
  {
    path: 'my-attendance',
    name: 'my-attendance',
    component: () => import('../modules/attendance/views/StudentAttendanceView.vue'),
    meta: { roles: ['Student'] },
  },
]
