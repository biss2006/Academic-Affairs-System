import type { RouteRecordRaw } from 'vue-router'

export const workspaceRoutes: RouteRecordRaw[] = [
  { path: 'portal-management', name: 'portal-management', component: () => import('../modules/portal/views/PortalManagementView.vue'), meta: { roles: ['SuperAdmin', 'AcademicAdmin'] } },
  {
    path: 'dashboard',
    name: 'dashboard',
    component: () => import('../modules/dashboard/views/DashboardView.vue'),
  },
  {
    path: 'account',
    name: 'account',
    component: () => import('../modules/identity/views/AccountView.vue'),
  },
  {
    path: 'my-profile',
    name: 'my-profile',
    component: () => import('../modules/students/views/StudentProfileView.vue'),
    meta: { roles: ['Student'] },
  },
  {
    path: 'base-data',
    redirect: '/base-data/organization',
  },
  {
    path: 'base-data/organization',
    name: 'organization-data',
    component: () => import('../modules/base-data/views/BaseDataView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin'],
      baseGroup: 'organization',
    },
  },
  {
    path: 'base-data/terms',
    name: 'term-data',
    component: () => import('../modules/base-data/views/BaseDataView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin'],
      baseGroup: 'terms',
    },
  },
  {
    path: 'base-data/facilities',
    name: 'facility-data',
    component: () => import('../modules/base-data/views/BaseDataView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin'],
      baseGroup: 'facilities',
    },
  },
  {
    path: 'base-data/course-categories',
    name: 'course-category-data',
    component: () => import('../modules/base-data/views/BaseDataView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin'],
      baseGroup: 'course-categories',
    },
  },
  {
    path: 'personnel',
    redirect: '/teachers',
  },
  {
    path: 'teachers',
    name: 'teachers',
    component: () => import('../modules/personnel/views/PersonnelView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor'],
      registry: 'teachers',
    },
  },
  {
    path: 'students',
    name: 'students',
    component: () => import('../modules/personnel/views/PersonnelView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor'],
      registry: 'students',
    },
  },
]
