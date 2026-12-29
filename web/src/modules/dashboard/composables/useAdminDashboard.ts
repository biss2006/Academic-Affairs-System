import { computed, type Ref } from 'vue'
import { useI18n } from 'vue-i18n'
import {
  Calendar,
  Checked,
  DataAnalysis,
  DocumentChecked,
  EditPen,
  List,
  Management,
  OfficeBuilding,
  Operation,
  Reading,
  School,
  Tickets,
  UserFilled,
  Warning,
} from '@element-plus/icons-vue'
import type { DashboardData, DashboardLink } from '../types/dashboard'

export function useAdminDashboard(data: Ref<DashboardData | null>, hasRole: (...allowed: string[]) => boolean) {
  const { t, locale } = useI18n()

  function formatNumber(value: number) {
    return new Intl.NumberFormat(locale.value).format(value)
  }

  function ratio(value: number, total: number) {
    if (total <= 0) return 0
    return Math.min(100, Math.round(value / total * 100))
  }

  const pendingTotal = computed(() =>
    Object.values(data.value?.pending ?? {}).reduce((sum, value) => sum + value, 0),
  )

  const todoItems = computed(() => {
    const pending = data.value?.pending
    if (!pending) return []
    const items = [
      {
        key: 'teacher-applications',
        label: t('dashboard.admin.todo.qualifications.label'),
        description: t('dashboard.admin.todo.qualifications.description'),
        route: '/teaching-preferences',
        count: pending.teacherApplications,
      },
      {
        key: 'grade-sheets',
        label: t('dashboard.admin.todo.gradeSheets.label'),
        description: t('dashboard.admin.todo.gradeSheets.description'),
        route: '/grades',
        count: pending.gradeSheets,
      },
      {
        key: 'course-adjustments',
        label: t('dashboard.admin.todo.adjustments.label'),
        description: t('dashboard.admin.todo.adjustments.description'),
        route: '/approvals?tab=pending',
        count: pending.courseAdjustments,
      },
      {
        key: 'student-status',
        label: t('dashboard.admin.todo.statusChanges.label'),
        description: data.value?.audience.level === 'College'
          ? t('dashboard.admin.todo.statusChanges.college')
          : t('dashboard.admin.todo.statusChanges.school'),
        route: '/student-status-changes',
        count: pending.studentStatusChanges,
      },
      {
        key: 'grade-modifications',
        label: t('dashboard.admin.todo.gradeChanges.label'),
        description: data.value?.audience.level === 'College'
          ? t('dashboard.admin.todo.gradeChanges.college')
          : t('dashboard.admin.todo.gradeChanges.school'),
        route: '/approvals',
        count: pending.gradeModifications,
      },
      {
        key: 'classroom-reservations',
        label: t('dashboard.admin.todo.rooms.label'),
        description: t('dashboard.admin.todo.rooms.description'),
        route: '/classroom-reservations',
        count: pending.classroomReservations,
      },
      {
        key: 'general-approvals',
        label: t('dashboard.admin.todo.other.label'),
        description: t('dashboard.admin.todo.other.description'),
        route: '/approvals',
        count: pending.generalApprovals,
      },
    ]
    return items.filter((item) => item.count > 0)
  })

  const adminMetrics = computed(() => {
    const counts = data.value?.counts
    if (!counts) return []
    return [
      {
        key: 'students',
        label: t('dashboard.admin.metrics.students'),
        value: formatNumber(counts.students),
        hint: t('dashboard.admin.metrics.studentsHint', { scope: data.value?.audience.scopeName }),
        route: '/students',
      },
      {
        key: 'tasks',
        label: t('dashboard.admin.metrics.classes'),
        value: formatNumber(counts.teachingTasks),
        hint: t('dashboard.admin.metrics.published', { count: counts.publishedTeachingTasks }),
        route: '/teaching-tasks',
      },
      {
        key: 'schedules',
        label: t('dashboard.admin.metrics.scheduled'),
        value: formatNumber(counts.scheduledTeachingTasks),
        hint: t('dashboard.admin.metrics.coverage', { percent: ratio(counts.scheduledTeachingTasks, counts.publishedTeachingTasks) }),
        route: hasRole('SuperAdmin', 'AcademicAdmin') ? '/schedules' : '/class-timetable',
      },
      {
        key: 'enrollments',
        label: t('dashboard.admin.metrics.enrollments'),
        value: formatNumber(counts.courseEnrollments),
        hint: counts.openCourseSelectionRounds > 0
          ? t('dashboard.admin.metrics.roundsOpen', { count: counts.openCourseSelectionRounds })
          : t('dashboard.admin.metrics.noRounds'),
        route: '/course-selections',
      },
    ]
  })

  const quickActions = computed<DashboardLink[]>(() => {
    if (hasRole('SuperAdmin')) {
      return [
        { key: 'organization', label: t('dashboard.admin.actions.organization.label'), description: t('dashboard.admin.actions.organization.description'), route: '/base-data/organization', icon: School },
        { key: 'personnel', label: t('dashboard.admin.actions.personnel.label'), description: t('dashboard.admin.actions.personnel.description'), route: '/teachers', icon: UserFilled },
        { key: 'tasks', label: t('dashboard.admin.actions.tasks.label'), description: t('dashboard.admin.actions.tasks.system'), route: '/teaching-tasks', icon: List },
        { key: 'schedules', label: t('dashboard.admin.actions.schedules.label'), description: t('dashboard.admin.actions.schedules.description'), route: '/schedules', icon: Calendar },
        { key: 'approvals', label: t('dashboard.admin.actions.approvals.label'), description: t('dashboard.admin.actions.approvals.system'), route: '/approvals', icon: DocumentChecked },
        { key: 'statistics', label: t('dashboard.admin.actions.statistics.label'), description: t('dashboard.admin.actions.statistics.system'), route: '/statistics', icon: DataAnalysis },
        { key: 'operations', label: t('dashboard.admin.actions.operations.label'), description: t('dashboard.admin.actions.operations.description'), route: '/operations', icon: Operation },
      ]
    }
    if (hasRole('AcademicAdmin')) {
      return [
        { key: 'terms', label: t('dashboard.admin.actions.terms.label'), description: t('dashboard.admin.actions.terms.description'), route: '/base-data/terms', icon: Calendar },
        { key: 'tasks', label: t('dashboard.admin.actions.tasks.label'), description: t('dashboard.admin.actions.tasks.school'), route: '/teaching-tasks', icon: List },
        { key: 'schedules', label: t('dashboard.admin.actions.schedules.label'), description: t('dashboard.admin.actions.schedules.description'), route: '/schedules', icon: Management },
        { key: 'selections', label: t('dashboard.admin.actions.selections.label'), description: t('dashboard.admin.actions.selections.school'), route: '/course-selections', icon: Tickets },
        { key: 'grades', label: t('dashboard.admin.actions.grades.label'), description: t('dashboard.admin.actions.grades.school'), route: '/grades', icon: Checked },
        { key: 'exams', label: t('dashboard.admin.actions.exams.label'), description: t('dashboard.admin.actions.exams.description'), route: '/exams', icon: EditPen },
        { key: 'approvals', label: t('dashboard.admin.actions.approvals.label'), description: t('dashboard.admin.actions.approvals.school'), route: '/approvals', icon: DocumentChecked },
        { key: 'statistics', label: t('dashboard.admin.actions.statistics.label'), description: t('dashboard.admin.actions.statistics.school'), route: '/statistics', icon: DataAnalysis },
      ]
    }
    if (hasRole('CollegeAdmin')) {
      return [
        { key: 'personnel', label: t('dashboard.admin.actions.personnel.collegeLabel'), description: t('dashboard.admin.actions.personnel.college'), route: '/teachers', icon: UserFilled },
        { key: 'qualifications', label: t('dashboard.admin.actions.qualifications.label'), description: t('dashboard.admin.actions.qualifications.description'), route: '/teaching-preferences', icon: Checked },
        { key: 'curriculum', label: t('dashboard.admin.actions.curriculum.label'), description: t('dashboard.admin.actions.curriculum.description'), route: '/curriculum', icon: Reading },
        { key: 'tasks', label: t('dashboard.admin.actions.tasks.label'), description: t('dashboard.admin.actions.tasks.college'), route: '/teaching-tasks', icon: List },
        { key: 'selections', label: t('dashboard.admin.actions.selections.label'), description: t('dashboard.admin.actions.selections.college'), route: '/course-selections', icon: Tickets },
        { key: 'grades', label: t('dashboard.admin.actions.grades.label'), description: t('dashboard.admin.actions.grades.college'), route: '/grades', icon: EditPen },
        { key: 'rooms', label: t('dashboard.admin.actions.rooms.label'), description: t('dashboard.admin.actions.rooms.description'), route: '/classroom-reservations', icon: OfficeBuilding },
        { key: 'approvals', label: t('dashboard.admin.actions.approvals.label'), description: t('dashboard.admin.actions.approvals.college'), route: '/approvals', icon: DocumentChecked },
      ]
    }
    if (hasRole('Leader')) {
      return [
        { key: 'statistics', label: t('dashboard.admin.actions.statistics.label'), description: t('dashboard.admin.actions.statistics.leader'), route: '/statistics', icon: DataAnalysis },
        { key: 'timetable', label: t('dashboard.admin.actions.timetable.queryLabel'), description: t('dashboard.admin.actions.timetable.school'), route: '/class-timetable', icon: Calendar },
        { key: 'evaluations', label: t('dashboard.admin.actions.evaluations.label'), description: t('dashboard.admin.actions.evaluations.description'), route: '/evaluations', icon: Checked },
      ]
    }
    if (hasRole('Counselor')) {
      return [
        { key: 'students', label: t('dashboard.admin.actions.students.label'), description: t('dashboard.admin.actions.students.description'), route: '/students', icon: UserFilled },
        { key: 'attendance', label: t('dashboard.admin.actions.attendance.label'), description: t('dashboard.admin.actions.attendance.description'), route: '/teacher-attendance', icon: Checked },
        { key: 'approvals', label: t('dashboard.admin.actions.approvals.label'), description: t('dashboard.admin.actions.approvals.counselor'), route: '/approvals', icon: DocumentChecked },
        { key: 'warnings', label: t('dashboard.admin.actions.warnings.label'), description: t('dashboard.admin.actions.warnings.description'), route: '/warnings', icon: Warning },
      ]
    }
    return [
      { key: 'timetable', label: t('dashboard.admin.actions.timetable.myLabel'), description: t('dashboard.admin.actions.timetable.teacher'), route: '/my-timetable', icon: Calendar },
      { key: 'roster', label: t('dashboard.admin.actions.roster.label'), description: t('dashboard.admin.actions.roster.description'), route: '/teacher-roster', icon: UserFilled },
      { key: 'grades', label: t('dashboard.admin.actions.grades.entryLabel'), description: t('dashboard.admin.actions.grades.teacher'), route: '/grades', icon: EditPen },
      { key: 'approvals', label: t('dashboard.admin.actions.approvals.label'), description: t('dashboard.admin.actions.approvals.teacher'), route: '/approvals', icon: DocumentChecked },
    ]
  })

  const readiness = computed(() => {
    const counts = data.value?.counts
    if (!counts) return []
    return [
      {
        key: 'tasks',
        label: t('dashboard.admin.readiness.tasks'),
        value: counts.publishedTeachingTasks,
        total: counts.teachingTasks,
        percent: ratio(counts.publishedTeachingTasks, counts.teachingTasks),
        route: '/teaching-tasks',
        note: counts.teachingTasks === 0
          ? t('dashboard.admin.readiness.noTasks')
          : t('dashboard.admin.readiness.unpublishedTasks', { count: counts.teachingTasks - counts.publishedTeachingTasks }),
      },
      {
        key: 'schedules',
        label: t('dashboard.admin.readiness.schedules'),
        value: counts.scheduledTeachingTasks,
        total: counts.publishedTeachingTasks,
        percent: ratio(counts.scheduledTeachingTasks, counts.publishedTeachingTasks),
        route: hasRole('SuperAdmin', 'AcademicAdmin') ? '/schedules' : '/class-timetable',
        note: counts.publishedTeachingTasks === 0
          ? t('dashboard.admin.readiness.scheduleAfterPublish')
          : t('dashboard.admin.readiness.unscheduledClasses', { count: Math.max(0, counts.publishedTeachingTasks - counts.scheduledTeachingTasks) }),
      },
      {
        key: 'grades',
        label: t('dashboard.admin.readiness.grades'),
        value: counts.publishedGradeSheets,
        total: counts.gradeSheets,
        percent: ratio(counts.publishedGradeSheets, counts.gradeSheets),
        route: '/grades',
        note: counts.submittedGradeSheets > 0
          ? t('dashboard.admin.readiness.sheetsWaiting', { count: counts.submittedGradeSheets })
          : counts.gradeSheets === 0
            ? t('dashboard.admin.readiness.noSheets')
            : t('dashboard.admin.readiness.noGradeReviews'),
      },
    ]
  })

  const operationAlerts = computed(() => {
    const counts = data.value?.counts
    if (!counts) return []
    const alerts = [] as Array<{ level: 'critical' | 'warning'; title: string; detail: string; route: string }>
    const unpublished = counts.teachingTasks - counts.publishedTeachingTasks
    const unscheduled = counts.publishedTeachingTasks - counts.scheduledTeachingTasks
    if (unpublished > 0) alerts.push({ level: 'warning', title: t('dashboard.admin.alerts.tasksTitle'), detail: t('dashboard.admin.alerts.tasksDetail', { count: unpublished }), route: '/teaching-tasks' })
    if (unscheduled > 0) alerts.push({ level: 'critical', title: t('dashboard.admin.alerts.scheduleTitle'), detail: t('dashboard.admin.alerts.scheduleDetail', { count: unscheduled }), route: hasRole('SuperAdmin', 'AcademicAdmin') ? '/schedules' : '/class-timetable' })
    if (counts.submittedGradeSheets > 0) alerts.push({ level: 'warning', title: t('dashboard.admin.alerts.gradesTitle'), detail: t('dashboard.admin.alerts.gradesDetail', { count: counts.submittedGradeSheets }), route: '/grades' })
    if (counts.openCourseSelectionRounds > 0 && counts.courseEnrollments === 0) alerts.push({ level: 'warning', title: t('dashboard.admin.alerts.selectionTitle'), detail: t('dashboard.admin.alerts.selectionDetail', { count: counts.openCourseSelectionRounds }), route: '/course-selections' })
    return alerts
  })

  const primaryActionRoute = computed(() =>
    todoItems.value[0]?.route ?? quickActions.value[0]?.route ?? '/notifications',
  )

  return {
    pendingTotal, todoItems, adminMetrics, quickActions, readiness, operationAlerts, primaryActionRoute, formatNumber,
  }
}
