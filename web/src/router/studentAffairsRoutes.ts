import type { RouteRecordRaw } from 'vue-router'

export const studentAffairsRoutes: RouteRecordRaw[] = [
  {
    path: 'notifications',
    name: 'notifications',
    component: () => import('../modules/notifications/views/NotificationCenterView.vue'),
  },
  {
    path: 'academic-calendar',
    name: 'academic-calendar',
    component: () => import('../modules/calendar/views/AcademicCalendarView.vue'),
  },
  {
    path: 'approvals',
    name: 'approvals',
    component: () => import('../modules/approvals/views/ApprovalCenterView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor', 'Teacher', 'Student', 'DormitoryAdmin', 'StudentAffairsAdmin', 'Leader'],
    },
  },
  {
    path: 'warnings',
    name: 'warnings',
    component: () => import('../modules/students/views/WarningsView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'Counselor', 'Student'], pluginId: 'mingxu.student-services' },
  },
  {
    path: 'student-disciplines',
    name: 'student-disciplines',
    component: () => import('../modules/students/views/StudentDisciplinesView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'CollegeAdmin', 'Counselor'] },
  },
  {
    path: 'student-status-changes',
    name: 'student-status-changes',
    component: () => import('../modules/students/views/StudentStatusChangesView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor', 'Student'],
      pluginId: 'mingxu.student-services',
    },
  },
  {
    path: 'official-documents',
    name: 'official-documents',
    component: () => import('../modules/official-documents/views/OfficialDocumentsView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student'],
      pluginId: 'mingxu.student-services',
    },
  },
  {
    path: 'graduation-theses',
    name: 'graduation-theses',
    component: () => import('../modules/theses/views/GraduationThesesView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student'],
      pluginId: 'mingxu.graduation',
    },
  },
  {
    path: 'graduation-audits',
    name: 'graduation-audits',
    component: () => import('../modules/graduation/views/GraduationAuditsView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student'],
      pluginId: 'mingxu.graduation',
    },
  },
  {
    path: 'degree-awards',
    name: 'degree-awards',
    component: () => import('../modules/graduation/views/DegreeAwardsView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student'],
      pluginId: 'mingxu.graduation',
    },
  },
  {
    path: 'graduation-clearance',
    name: 'graduation-clearance',
    component: () => import('../modules/graduation/views/GraduationClearanceView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor', 'Student'],
      pluginId: 'mingxu.graduation',
    },
  },
]
