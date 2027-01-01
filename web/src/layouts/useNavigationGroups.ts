import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useAuthStore } from '../stores/auth'
import { usePluginStore } from '../stores/plugins'
import type { NavigationGroup, NavigationItem } from './navigationItems'

export function useNavigationGroups() {
  const { t, te } = useI18n()
  const auth = useAuthStore()
  const plugins = usePluginStore()
  const roles = computed(() => auth.user?.roles ?? [])
  const primaryRoleLabel = computed(() => {
    const role = roles.value[0]
    if (!role) return t('shell.staffFallback')
    const key = `auth.account.role.${role}`
    return te(key) ? t(key) : role
  })
  const isStudent = computed(() => roles.value.includes('Student'))
  const isTeacher = computed(() => roles.value.includes('Teacher'))
  const isTeachingAdmin = computed(() =>
    roles.value.some((role) => ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'].includes(role)),
  )
  const isTimetableManager = computed(() =>
    roles.value.some((role) =>
      ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader'].includes(role),
    ),
  )

  const isStatisticsViewer = computed(() =>
    roles.value.some((role) =>
      ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader'].includes(role),
    ),
  )

  const canUseExperiments = computed(() =>
    hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student']),
  )

  function hasAnyRole(allowedRoles: string[]) {
    return roles.value.some((role) => allowedRoles.includes(role))
  }

  function whenVisible(visible: boolean, item: NavigationItem) {
    return visible ? [item] : []
  }

  function isNavigationItemEnabled(item: NavigationItem) {
    const owner = plugins.items.find((plugin) =>
      plugin.navigationPaths.includes(item.path),
    )
    return !owner || owner.isEnabled
  }

  const availableNavigationGroups = computed<NavigationGroup[]>(() => [
    {
      key: 'overview',
      label: t('navigation.academicOverview'),
      items: [
        { path: '/dashboard', label: t('navigation.academicOverview') },
        { path: '/academic-calendar', label: t('navigation.academicCalendar') },
      ],
    },
    ...(isStatisticsViewer.value
      ? [{
          key: 'statistics',
          label: t('navigation.reports'),
          direct: true,
          items: [{ path: '/statistics', label: t('navigation.reports') }],
        } as NavigationGroup]
      : []),
    ...(canUseExperiments.value
      ? [{
          key: 'experiments',
          label: isStudent.value ? t('navigation.myExperiments') : t('navigation.experimentManagement'),
          items: [
            {
              path: '/experiments',
              label: isStudent.value ? t('navigation.experimentSchedule') : t('navigation.projectsAndSessions'),
            },
            {
              path: '/experiment-grades',
              label: t('navigation.experimentGrades'),
            },
          ],
        } as NavigationGroup]
      : []),
    {
      key: 'organization',
      label: t('navigation.organizationAndAccess'),
      items: [
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin']),
          { path: '/base-data/organization', label: t('navigation.organization') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin']),
          { path: '/base-data/terms', label: t('navigation.academicTerms') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin']),
          { path: '/base-data/facilities', label: t('navigation.teachingFacilities') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor']),
          { path: '/teachers', label: t('navigation.teacherRecords') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor']),
          { path: '/students', label: t('navigation.studentRecords') },
        ),
        ...whenVisible(auth.hasPermission('identity.users.manage'), { path: '/users', label: t('navigation.usersAndAccess') }),
        ...whenVisible(auth.hasPermission('system.plugins.manage'), { path: '/plugins', label: t('navigation.plugins') }),
        ...whenVisible(auth.hasPermission('system.operations.view'), { path: '/operations', label: t('navigation.operationsAndAudit') }),
        ...whenVisible(roles.value.includes('SuperAdmin'), { path: '/business-settings', label: t('navigation.businessSettings') }),
        ...whenVisible(roles.value.includes('SuperAdmin'), { path: '/licenses', label: t('navigation.systemLicense') }),
        ...whenVisible(isTeachingAdmin.value, { path: '/data-quality', label: t('navigation.importsAndDataQuality') }),
      ],
    },
    {
      key: 'teaching-construction',
      label: t('navigation.curriculumDevelopment'),
      items: [
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin']),
          { path: '/base-data/course-categories', label: t('navigation.courseCategories') },
        ),
        { path: '/courses', label: t('navigation.courseCatalog') },
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher']),
          {
            path: '/teaching-preferences',
            label: isTeacher.value ? t('navigation.teachingQualificationRequests') : t('navigation.teachingQualificationReview'),
          },
        ),
        ...whenVisible(isTeachingAdmin.value, { path: '/curriculum', label: t('navigation.curriculumPlans') }),
        ...whenVisible(isTeachingAdmin.value, { path: '/course-equivalency-rules', label: t('navigation.courseEquivalencyRules') }),
        ...whenVisible(isStudent.value, { path: '/my-curriculum', label: t('navigation.myCurriculumPlan') }),
        ...whenVisible(isTeachingAdmin.value, { path: '/teaching-tasks', label: t('navigation.teachingTasks') }),
      ],
    },
    {
      key: 'teaching-operation',
      label: t('navigation.teachingOperations'),
      items: [
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin']),
          { path: '/schedules', label: t('navigation.schedulingAndTimetables') },
        ),
        ...whenVisible(isStudent.value || isTeacher.value, { path: '/my-timetable', label: isTeacher.value ? t('navigation.myTeachingTimetable') : t('navigation.myTimetable') }),
        ...whenVisible(isStudent.value, { path: '/free-classrooms', label: t('navigation.availableClassrooms') }),
        ...whenVisible(hasAnyRole(['SuperAdmin', 'AcademicAdmin']), { path: '/portal-management', label: t('portal.manage') }),
        ...whenVisible(hasAnyRole(['SuperAdmin', 'AcademicAdmin']), { path: '/venue-displays', label: t('navigation.venueDisplays') }),
        {
          path: '/class-timetable',
          label: isTimetableManager.value ? t('navigation.timetableSearch') : t('navigation.classTimetable'),
        },
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student']),
          {
            path: '/course-selections',
            label: isTeachingAdmin.value ? t('navigation.courseSelectionManagement') : t('navigation.courseSelection'),
          },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin']),
          { path: '/course-enrollments', label: t('navigation.courseEnrollments') },
        ),
      ],
    },
    {
      key: 'campus-services',
      label: t('navigation.campusServices'),
      items: [
        {
          path: '/classroom-reservations',
          label: hasAnyRole(['CollegeAdmin']) ? t('navigation.reservationReview') : t('navigation.classroomReservations'),
        },
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student']),
          { path: '/campus-registrations', label: isStudent.value ? t('navigation.campusRegistrationAndPayment') : t('navigation.campusPaymentsAndRegistration') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin']),
          { path: '/campus-wallets', label: t('navigation.studentBalances') },
        ),
        ...whenVisible(hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'Student']), { path: '/tuition', label: isStudent.value ? t('navigation.myTuition') : t('navigation.tuitionManagement') }),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'MaintenanceAdmin', 'MaintenanceStaff']),
          { path: '/classroom-repairs', label: t('navigation.classroomRepairs') },
        ),
      ],
    },
    {
      key: 'dormitory-management',
      label: isStudent.value ? t('navigation.housingServices') : t('navigation.dormitoryManagement'),
      items: [
        ...whenVisible(isStudent.value, { path: '/dormitory-services', label: t('navigation.myHousingServices') }),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor']),
          { path: '/dormitory-overview', label: t('navigation.dormitoryOverview') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor']),
          { path: '/dormitory-buildings', label: t('navigation.buildingsAndBeds') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin']),
          { path: '/dormitory-allocation', label: t('navigation.roomAllocationAndTransfers') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor']),
          { path: '/dormitory-applications', label: t('navigation.housingApplications') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'DormitoryAdmin', 'CollegeAdmin', 'Counselor']),
          { path: '/dormitory-hygiene-scores', label: t('navigation.dormitoryHygieneScores') },
        ),
      ],
    },
    {
      key: 'teaching-assessment',
      label: t('navigation.teachingAssessment'),
      items: [
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader']),
          { path: '/teaching-monitoring', label: t('navigation.teachingMonitoring') },
        ),
        ...whenVisible(isTeacher.value || isTeachingAdmin.value || hasAnyRole(['Counselor']), { path: '/teacher-attendance', label: t('navigation.attendanceCheckIn') }),
        ...whenVisible(isStudent.value, { path: '/my-attendance', label: t('navigation.myAttendance') }),
        {
          path: '/evaluations',
          label: isStudent.value ? t('navigation.courseEvaluation') : isTeacher.value ? t('navigation.evaluationResults') : t('navigation.teachingEvaluation'),
        },
        ...whenVisible(isTeacher.value || hasAnyRole(['SuperAdmin']), { path: '/teacher-roster', label: t('navigation.classRoster') }),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student', 'Counselor']),
          { path: '/grades', label: isStudent.value ? t('navigation.currentGrades') : isTeacher.value ? t('navigation.gradeEntry') : t('navigation.gradeManagement') },
        ),
        ...whenVisible(
          isStudent.value,
          { path: '/academic-overview', label: t('navigation.academicPerformance') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader', 'Teacher']),
          { path: '/grade-analytics', label: isTeacher.value ? t('navigation.classGradeAnalytics') : t('navigation.gradeAnalytics') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Leader']),
          { path: '/event-analytics', label: t('navigation.operationalAnalytics') },
        ),
      ],
    },
    {
      key: 'examinations',
      label: t('navigation.examinations'),
      items: [
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'Student']),
          { path: '/other-exams', label: t('navigation.otherExamResults') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'Teacher', 'Student']),
          {
            path: '/exams',
            label: isStudent.value ? t('navigation.myExams') : isTeacher.value ? t('navigation.myInvigilation') : t('navigation.examinations'),
          },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'Teacher', 'Student']),
          {
            path: '/makeup-exams',
            label: isStudent.value ? t('navigation.myMakeupExams') : isTeacher.value ? t('navigation.makeupExamInvigilation') : t('navigation.makeupExamSchedule'),
          },
        ),
      ],
    },
    {
      key: 'physical-health',
      label: t('navigation.physicalEducationAndHealth'),
      items: [
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'PhysicalEducationAdmin', 'CollegeAdmin', 'Counselor', 'Student']),
          { path: '/physical-fitness', label: isStudent.value ? t('navigation.myFitnessTests') : t('navigation.fitnessTestManagement') },
        ),
      ],
    },
    {
      key: 'student-development',
      label: t('navigation.studentDevelopment'),
      items: [
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'CollegeAdmin', 'Counselor']),
          { path: '/student-disciplines', label: t('navigation.disciplineManagement') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'CollegeAdmin', 'Counselor', 'Leader', 'Student']),
          { path: '/comprehensive-assessments', label: isStudent.value ? t('navigation.myComprehensiveAssessment') : t('navigation.comprehensiveAssessment') },
        ),
      ],
    },
    {
      key: 'student-status',
      label: t('navigation.studentRecordsAndServices'),
      items: [
        ...whenVisible(
          isStudent.value,
          { path: '/my-profile', label: t('navigation.profile') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor', 'Student']),
          { path: '/student-status-changes', label: isStudent.value ? t('navigation.statusChanges') : t('navigation.statusChangeReview') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student']),
          { path: '/official-documents', label: isStudent.value ? t('navigation.transcriptsAndCertificates') : t('navigation.officialDocumentIssuance') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor', 'Teacher', 'Student', 'DormitoryAdmin', 'StudentAffairsAdmin', 'Leader']),
          { path: '/approvals', label: t('navigation.approvals') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'Counselor', 'Student']),
          { path: '/warnings', label: t('navigation.academicWarnings') },
        ),
      ],
    },
    {
      key: 'graduation',
      label: t('navigation.graduation'),
      items: [
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Teacher', 'Student']),
          { path: '/graduation-theses', label: t('navigation.graduationThesisProject') },
        ),
        ...whenVisible(
          isStudent.value,
          { path: '/academic-planning', label: t('navigation.academicPlanningAndGraduationSimulation') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student']),
          { path: '/graduation-audits', label: isStudent.value ? t('navigation.graduationEligibility') : t('navigation.graduationAudit') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Student']),
          { path: '/degree-awards', label: isStudent.value ? t('navigation.degreeResult') : t('navigation.degreeAwards') },
        ),
        ...whenVisible(
          hasAnyRole(['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin', 'Counselor', 'Student']),
          { path: '/graduation-clearance', label: isStudent.value ? t('navigation.graduationClearance') : t('navigation.clearanceProcessing') },
        ),
      ],
    },
  ]
    .map((group) => ({
      ...group,
      items: group.items.filter(isNavigationItemEnabled),
    }))
    .filter((group) => group.items.length > 0))

  const allNavigationItems = computed(() =>
    availableNavigationGroups.value.flatMap((group) => group.items),
  )

  const defaultFavoriteIds = computed(() => {
    if (isStudent.value) return ['my-timetable', 'grades', 'exams', 'approvals']
    if (isTeacher.value) return ['my-timetable', 'teacher-attendance', 'grades', 'exams']
    if (isTeachingAdmin.value) return ['dashboard', 'teaching-tasks', 'schedules', 'grades']
    return ['dashboard', 'notifications']
  })

  return { availableNavigationGroups, allNavigationItems, defaultFavoriteIds, primaryRoleLabel, roles }
}
