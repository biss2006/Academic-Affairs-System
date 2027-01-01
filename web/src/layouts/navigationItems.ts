export interface NavigationItem {
  id?: string
  path: string
  label: string
}

export interface NavigationGroup {
  key: string
  label: string
  direct?: boolean
  items: NavigationItem[]
}

export interface NavigationCategory {
  key: string
  label: string
  groups: NavigationGroup[]
}

const stableNavigationIds: Record<string, string> = {
  '/dashboard': 'dashboard',
  '/academic-calendar': 'academic-calendar',
  '/statistics': 'statistics',
  '/experiments': 'experiments',
  '/experiment-grades': 'experiment-grades',
  '/base-data/organization': 'base-data.organization',
  '/base-data/terms': 'base-data.terms',
  '/base-data/facilities': 'base-data.facilities',
  '/teachers': 'teachers',
  '/students': 'students',
  '/users': 'users',
  '/plugins': 'plugins',
  '/operations': 'operations',
  '/business-settings': 'business-settings',
  '/licenses': 'licenses',
  '/data-quality': 'data-quality',
  '/base-data/course-categories': 'base-data.course-categories',
  '/courses': 'courses',
  '/teaching-preferences': 'teaching-preferences',
  '/curriculum': 'curriculum',
  '/course-equivalency-rules': 'course-equivalency-rules',
  '/my-curriculum': 'my-curriculum',
  '/teaching-tasks': 'teaching-tasks',
  '/schedules': 'schedules',
  '/my-timetable': 'my-timetable',
  '/free-classrooms': 'free-classrooms',
  '/venue-displays': 'venue-displays',
  '/portal-management': 'portal-management',
  '/class-timetable': 'class-timetable',
  '/classroom-reservations': 'classroom-reservations',
  '/campus-registrations': 'campus-registrations',
  '/campus-wallets': 'campus-wallets',
  '/tuition': 'tuition',
  '/classroom-repairs': 'classroom-repairs',
  '/dormitory-services': 'dormitory-services',
  '/dormitory-overview': 'dormitory-overview',
  '/dormitory-buildings': 'dormitory-buildings',
  '/dormitory-allocation': 'dormitory-allocation',
  '/dormitory-applications': 'dormitory-applications',
  '/dormitory-hygiene-scores': 'dormitory-hygiene-scores',
  '/course-selections': 'course-selections',
  '/course-enrollments': 'course-enrollments',
  '/teacher-attendance': 'teacher-attendance',
  '/teaching-monitoring': 'teaching-monitoring',
  '/my-attendance': 'my-attendance',
  '/evaluations': 'evaluations',
  '/teacher-roster': 'teacher-roster',
  '/grades': 'grades',
  '/academic-overview': 'academic-overview',
  '/grade-analytics': 'grade-analytics',
  '/event-analytics': 'event-analytics',
  '/other-exams': 'other-exams',
  '/exams': 'exams',
  '/makeup-exams': 'makeup-exams',
  '/physical-fitness': 'physical-fitness',
  '/comprehensive-assessments': 'comprehensive-assessments',
  '/my-profile': 'my-profile',
  '/student-status-changes': 'student-status-changes',
  '/student-disciplines': 'student-disciplines',
  '/official-documents': 'official-documents',
  '/approvals': 'approvals',
  '/warnings': 'warnings',
  '/academic-planning': 'academic-planning',
  '/graduation-audits': 'graduation-audits',
  '/graduation-theses': 'graduation-theses',
  '/degree-awards': 'degree-awards',
  '/graduation-clearance': 'graduation-clearance',
}

export function navigationItemId(item: NavigationItem) {
  return item.id ?? stableNavigationIds[item.path]
    ?? item.path.replace(/^\//, '').replaceAll('/', '.')
}
