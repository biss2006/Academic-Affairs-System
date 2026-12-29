import { createRouter, createWebHistory, createWebHashHistory } from 'vue-router'
import { useAuthStore } from '../stores/auth'
import { usePluginStore } from '../stores/plugins'
import AdminLayout from '../layouts/AdminLayout.vue'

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
