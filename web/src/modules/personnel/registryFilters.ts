export type Registry = 'teachers' | 'students'

interface RegistryFilters {
  isArchived?: boolean
  keyword: string
  collegeId?: string
  majorId?: string
  classId?: string
  enrollmentYear?: number
  status?: string
}

export function registryFilters(registry: Registry, query: RegistryFilters) {
  const common = {
    isArchived: query.isArchived,
    keyword: query.keyword || undefined,
    collegeId: query.collegeId,
  }
  if (registry === 'teachers') return { ...common, teacherStatus: query.status }
  return {
    ...common,
    majorId: query.majorId,
    classId: query.classId,
    enrollmentYear: query.enrollmentYear,
    studentStatus: query.status,
  }
}
