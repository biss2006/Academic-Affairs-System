import { createRouter, createWebHistory, createWebHashHistory } from 'vue-router'
import { useAuthStore } from '../stores/auth'
import { usePluginStore } from '../stores/plugins'
import AdminLayout from '../layouts/AdminLayout.vue'
import { workspaceRoutes } from './workspaceRoutes'
import { teachingRoutes } from './teachingRoutes'
import { campusRoutes } from './campusRoutes'
import { assessmentRoutes } from './assessmentRoutes'
import { studentAffairsRoutes } from './studentAffairsRoutes'
import { administrationRoutes } from './administrationRoutes'

const router = createRouter({
  history: import.meta.env.VITE_ROUTER_MODE === 'hash'
    ? createWebHashHistory()
    : createWebHistory(),
  routes: [
    { path: "/", name: "portal", component: () => import("../modules/portal/views/PortalView.vue"), meta: { public: true } },
    { path: "/announcements/:id", name: "portal-announcement", component: () => import("../modules/portal/views/PortalView.vue"), meta: { public: true } },
    {
      path: '/login',
      name: 'login',
      component: () => import('../modules/identity/views/LoginView.vue'),
      meta: { public: true },
    },
    {
      path: '/sso/callback',
      name: 'sso-callback',
      component: () => import('../modules/identity/views/SsoCallbackView.vue'),
      meta: { public: true },
    },
    {
      path: '/sso/bind',
      name: 'sso-bind',
      component: () => import('../modules/identity/views/SsoBindView.vue'),
      meta: { public: true },
    },
    {
      path: '/timetable',
      name: 'public-timetable',
      component: () => import('../modules/scheduling/views/TimetableView.vue'),
      meta: { public: true },
    },
    {
      path: '/venue-display/:type(classroom|building)/:id',
      name: 'venue-display',
      component: () => import('../modules/classrooms/views/VenueDisplayView.vue'),
      meta: { public: true },
    },
    {
      path: '/activate',
      name: 'activate-account',
      component: () => import('../modules/identity/views/AccountActivationView.vue'),
      meta: { public: true },
    },
    {
      path: '/verify/:verificationCode?',
      name: 'official-document-verification',
      component: () => import('../modules/official-documents/views/OfficialDocumentVerifyView.vue'),
      meta: { public: true },
    },
    {
      path: '/classroom-repairs/report/:classroomId',
      name: 'classroom-repair-report',
      component: () => import('../modules/classrooms/views/ClassroomRepairReportView.vue'),
      meta: { public: true },
    },
    {
      path: '/',
      component: AdminLayout,
      children: [
        ...workspaceRoutes,
        ...teachingRoutes,
        ...campusRoutes,
        ...assessmentRoutes,
        ...studentAffairsRoutes,
        ...administrationRoutes,
      ],
    },
    { path: '/:pathMatch(.*)*', redirect: '/dashboard' },
  ],
})

router.beforeEach(async (to) => {
  const auth = useAuthStore()
  if (!to.meta.public && !auth.isLoggedIn) {
    return { name: 'login', query: { redirect: to.fullPath } }
  }
  if (to.name === 'login' && auth.isLoggedIn) return { name: 'dashboard' }
  const roles = to.meta.roles as string[] | undefined
  if (roles && !roles.some((role) => auth.user?.roles.includes(role))) {
    return { name: 'dashboard' }
  }
  const permission = to.meta.permission as string | undefined
  if (permission && !auth.hasPermission(permission)) {
    return { name: 'dashboard' }
  }
  const pluginId = to.meta.pluginId as string | undefined
  if (pluginId) {
    const plugins = usePluginStore()
    try {
      await plugins.load()
    } catch {
      // Preserve the existing route when the runtime manifest is temporarily unavailable.
    }
    if (!plugins.isEnabled(pluginId)) return { name: 'dashboard' }
  }
})

export default router
