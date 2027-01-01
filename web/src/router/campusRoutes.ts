import type { RouteRecordRaw } from 'vue-router'

export const campusRoutes: RouteRecordRaw[] = [
  {
    path: 'free-classrooms',
    name: 'free-classrooms',
    component: () => import('../modules/classrooms/views/FreeClassroomsView.vue'),
    meta: { roles: ['Student'] },
  },
  {
    path: 'venue-displays',
    name: 'venue-displays',
    component: () => import('../modules/classrooms/views/VenueDisplaysView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin'] },
  },
  {
    path: 'classroom-reservations',
    name: 'classroom-reservations',
    component: () => import('../modules/classrooms/views/ClassroomReservationsView.vue'),
    meta: { pluginId: 'mingxu.campus-services' },
  },
  {
    path: 'campus-registrations',
    name: 'campus-registrations',
    component: () => import('../modules/campus-services/views/CampusRegistrationsView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student'], pluginId: 'mingxu.campus-services' },
  },
  {
    path: 'campus-wallets',
    name: 'campus-wallets',
    component: () => import('../modules/campus-services/views/CampusWalletManagementView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'], pluginId: 'mingxu.campus-services' },
  },
  { path: 'tuition', name: 'tuition', component: () => import('../modules/campus-services/views/TuitionView.vue'), meta: { roles: ['SuperAdmin','AcademicAdmin','Student'], pluginId: 'mingxu.campus-services' } },
  {
    path: 'classroom-repairs',
    name: 'classroom-repairs',
    component: () => import('../modules/classrooms/views/ClassroomRepairsView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'MaintenanceAdmin', 'MaintenanceStaff'], pluginId: 'mingxu.campus-services' },
  },
  {
    path: 'dormitory-services',
    name: 'dormitory-services',
    component: () => import('../modules/dormitory/views/DormitoryHygieneView.vue'),
    meta: { roles: ['Student'], pluginId: 'mingxu.campus-services' },
  },
  {
    path: 'dormitory-overview',
    name: 'dormitory-overview',
    component: () => import('../modules/dormitory/views/DormitoryHygieneView.vue'),
    props: { section: 'overview' },
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor'], pluginId: 'mingxu.campus-services' },
  },
  {
    path: 'dormitory-buildings',
    name: 'dormitory-buildings',
    component: () => import('../modules/dormitory/views/DormitoryHygieneView.vue'),
    props: { section: 'buildings' },
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor'], pluginId: 'mingxu.campus-services' },
  },
  {
    path: 'dormitory-allocation',
    name: 'dormitory-allocation',
    component: () => import('../modules/dormitory/views/DormitoryHygieneView.vue'),
    props: { section: 'allocation' },
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin'], pluginId: 'mingxu.campus-services' },
  },
  {
    path: 'dormitory-applications',
    name: 'dormitory-applications',
    component: () => import('../modules/dormitory/views/DormitoryHygieneView.vue'),
    props: { section: 'applications' },
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor'], pluginId: 'mingxu.campus-services' },
  },
  {
    path: 'dormitory-hygiene-scores',
    name: 'dormitory-hygiene-scores',
    component: () => import('../modules/dormitory/views/DormitoryHygieneView.vue'),
    props: { section: 'scores' },
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor'], pluginId: 'mingxu.campus-services' },
  },
  {
    path: 'dormitory-hygiene',
    name: 'dormitory-hygiene',
    component: () => import('../modules/dormitory/views/DormitoryHygieneView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor', 'Student'], pluginId: 'mingxu.campus-services' },
  },
]
