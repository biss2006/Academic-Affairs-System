import type { RouteRecordRaw } from 'vue-router'

export const administrationRoutes: RouteRecordRaw[] = [
  {
    path: 'users',
    name: 'users',
    component: () => import('../modules/identity/views/UsersView.vue'),
    meta: { permission: 'identity.users.manage' },
  },
  {
    path: 'business-settings',
    name: 'business-settings',
    component: () => import('../modules/administration/views/BusinessSettingsView.vue'),
    meta: { roles: ['SuperAdmin'] },
  },
  {
    path: 'operations',
    name: 'operations',
    component: () => import('../modules/administration/views/OperationsConsoleView.vue'),
    meta: { permission: 'system.operations.view' },
  },
  {
    path: 'licenses',
    name: 'licenses',
    component: () => import('../modules/administration/views/LicensesView.vue'),
    meta: { roles: ['SuperAdmin'] },
  },
  {
    path: 'data-quality',
    name: 'data-quality',
    component: () => import('../modules/administration/views/DataQualityView.vue'),
    meta: { roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'] },
  },
  {
    path: 'plugins',
    name: 'plugins',
    component: () => import('../modules/administration/views/PluginsView.vue'),
    meta: { permission: 'system.plugins.manage' },
  },
  {
    path: 'evaluations',
    name: 'evaluations',
    component: () => import('../modules/evaluations/views/EvaluationView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student', 'Leader'],
      pluginId: 'mingxu.evaluations',
    },
  },
  {
    path: 'statistics',
    name: 'statistics',
    component: () => import('../modules/statistics/views/StatisticsView.vue'),
    meta: {
      roles: ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader'],
      pluginId: 'mingxu.statistics',
    },
  },
]
