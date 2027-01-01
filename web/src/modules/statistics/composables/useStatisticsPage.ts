import { useI18n } from 'vue-i18n'
import { nextTick, onMounted, reactive, ref, watch } from 'vue'
import { useStatisticsCharts } from '../composables/useStatisticsCharts'
import { downloadApiFile } from '../../../api/excel'
import http from '../../../api/http'
import { defaultAcademicTermId } from '../../../utils/academicTerms'

export function useStatisticsPage() {
  const { t, locale } = useI18n()

  // ── Reference data ──
  const terms = ref<any[]>([])
  const colleges = ref<any[]>([])
  const courseCategories = ref<any[]>([])

  // ── Active tab ──
  const activeTab = ref('students')

  const { disposeCharts, renderPie, renderBar, renderBarHorizontal, renderLine } = useStatisticsCharts()

  function courseNatureLabel(value: string, fallback: string) {
    const keys: Record<string, string> = { GeneralRequired: 'generalRequired', MajorRequired: 'majorRequired', MajorElective: 'majorElective', GeneralElective: 'generalElective', Practice: 'practice' }
    return keys[value] ? t(`courses.${keys[value]}`) : fallback
  }

  function studentStatusLabel(value: string) {
    if (value === 'Retained') return t('statusChangeImpact.retained')
    const keys: Record<string, string> = { Active: 'active', Suspended: 'suspended', Graduated: 'graduated', Withdrawn: 'withdrawn' }
    return keys[value] ? t(`statisticsStatuses.${keys[value]}`) : value
  }

  function scoreBandLabel(range: string, fallback: string) {
    const keys: Record<string, string> = { '0-59': 'fail', '60-69': 'pass', '70-79': 'average', '80-89': 'good', '90-100': 'excellent' }
    return keys[range] ? t(`statisticsStatuses.${keys[range]}`) : fallback
  }

  // ── Shared filter state ──
  const globalTermId = ref<string>()

  // ── 1. Students ──
  const studentFilter = reactive({ collegeId: undefined as string | undefined, majorId: undefined as string | undefined, classId: undefined as string | undefined, grade: undefined as number | undefined })
  const studentMajors = ref<any[]>([]); const studentClasses = ref<any[]>([])
  const studentStats = ref<any>(null); const studentLoading = ref(false)

  async function loadStudentStats() {
    studentLoading.value = true
    try {
      const params = buildFilterParams('students')
      const { data } = await http.get('/statistics/students/summary', { params })
      studentStats.value = data
      await nextTick()
      renderStudentCharts(data)
    } finally { studentLoading.value = false }
  }

  function renderStudentCharts(d: any) {
    const key = 'student-'
    disposeCharts(key)
    renderPie(key + 'college', 'student-college-chart', d.byCollege?.map((x: any) => ({ name: x.collegeName, value: x.count })) ?? [], t('statisticsPage.studentCollege'))
    renderPie(key + 'gender', 'student-gender-chart', d.byGender?.map((x: any) => ({ name: x.gender === 'Male' ? t('statisticsPage.male') : x.gender === 'Female' ? t('statisticsPage.female') : x.gender === 'Unknown' ? t('statisticsStatuses.unknown') : x.gender, value: x.count })) ?? [], t('statisticsPage.genderDistribution'))
    renderBar(key + 'status', 'student-status-chart', d.byStatus?.map((x: any) => studentStatusLabel(x.status)) ?? [], d.byStatus?.map((x: any) => x.count) ?? [], t('statisticsPage.studentStatus'))
    renderLine(key + 'trend', 'student-trend-chart', d.enrollmentTrend?.map((x: any) => t('statisticsPage.year', { year: x.year })) ?? [], d.enrollmentTrend?.map((x: any) => x.count) ?? [], t('statisticsPage.enrollmentTrend'))
  }

  async function loadStudentMajors() {
    if (studentFilter.collegeId) {
      const { data } = await http.get('/base-data/majors')
      studentMajors.value = (data as any[]).filter((m: any) => m.collegeId === studentFilter.collegeId)
    } else { studentMajors.value = [] }
  }
  async function onStudentCollegeChange() {
    studentFilter.majorId = undefined; studentFilter.classId = undefined; studentClasses.value = []
    await loadStudentMajors()
  }
  async function onStudentMajorChange() {
    studentFilter.classId = undefined; studentClasses.value = []
    if (studentFilter.majorId) {
      const { data } = await http.get('/base-data/classes')
      studentClasses.value = (data as any[]).filter((c: any) => c.majorId === studentFilter.majorId)
    }
  }

  // ── 2. Courses ──
  const courseFilter = reactive({ collegeId: undefined as string | undefined, categoryId: undefined as string | undefined, nature: undefined as string | undefined })
  const courseStats = ref<any>(null); const courseLoading = ref(false)

  async function loadCourseStats() {
    courseLoading.value = true
    try {
      const params: any = {}
      if (courseFilter.collegeId) params.collegeId = courseFilter.collegeId
      if (courseFilter.categoryId) params.categoryId = courseFilter.categoryId
      if (courseFilter.nature) params.nature = courseFilter.nature
      const { data } = await http.get('/statistics/courses/summary', { params })
      courseStats.value = data
      await nextTick()
      renderCourseCharts(data)
    } finally { courseLoading.value = false }
  }

  function renderCourseCharts(d: any) {
    const key = 'course-'
    disposeCharts(key)
    renderBar(key + 'college', 'course-college-chart', d.byCollege?.map((x: any) => x.collegeName) ?? [], d.byCollege?.map((x: any) => x.count) ?? [], t('statisticsPage.coursesByCollege'))
    renderPie(key + 'nature', 'course-nature-chart', d.byNature?.map((x: any) => ({ name: courseNatureLabel(x.nature, x.natureLabel), value: x.count })) ?? [], t('statisticsPage.courseNature'))
    renderBar(key + 'credit', 'course-credit-chart', d.creditDistribution?.map((x: any) => x.range) ?? [], d.creditDistribution?.map((x: any) => x.count) ?? [], t('statisticsPage.creditDistribution'))
    renderPie(key + 'assessment', 'course-assessment-chart', d.byAssessment?.map((x: any) => ({ name: x.method === 'Examination' ? t('courses.examination') : x.method === 'Assessment' ? t('courses.assessment') : x.label, value: x.count })) ?? [], t('statisticsPage.assessment'))
  }

  // ── 3. Grades ──
  const gradeFilter = reactive({ collegeId: undefined as string | undefined, majorId: undefined as string | undefined, classId: undefined as string | undefined, courseId: undefined as string | undefined })
  const gradeMajors = ref<any[]>([]); const gradeClasses = ref<any[]>([])
  const gradeStats = ref<any>(null); const gradeLoading = ref(false)

  async function loadGradeStats() {
    gradeLoading.value = true
    try {
      const params = buildFilterParams('grades')
      const { data } = await http.get('/statistics/grades/summary', { params })
      gradeStats.value = data
      await nextTick()
      renderGradeCharts(data)
    } finally { gradeLoading.value = false }
  }

  function renderGradeCharts(d: any) {
    const key = 'grade-'
    disposeCharts(key)
    renderBar(key + 'score', 'grade-score-chart', d.scoreDistribution?.map((x: any) => scoreBandLabel(x.range, x.label)) ?? [], d.scoreDistribution?.map((x: any) => x.count) ?? [], t('statisticsPage.scoreDistribution'))
    renderBar(key + 'gpa', 'grade-gpa-chart', d.gpaDistribution?.map((x: any) => x.range) ?? [], d.gpaDistribution?.map((x: any) => x.count) ?? [], t('statisticsPage.gpaDistribution'))
    const prbc = d.passRateByCollege ?? []
    renderBarHorizontal(key + 'pr-college', 'grade-pr-college-chart', prbc.map((x: any) => x.collegeName), prbc.map((x: any) => +(x.passRate * 100).toFixed(1)), t('statisticsPage.collegePassRate'))
    const abc = (d.averageByCourse ?? []).slice(0, 15)
    renderBarHorizontal(key + 'avg-course', 'grade-avg-course-chart', abc.map((x: any) => x.courseName), abc.map((x: any) => x.averageScore), t('statisticsPage.courseAverageTop'))
  }

  async function onGradeCollegeChange() {
    gradeFilter.majorId = undefined; gradeFilter.classId = undefined; gradeMajors.value = []; gradeClasses.value = []
    if (gradeFilter.collegeId) {
      const { data } = await http.get('/base-data/majors')
      gradeMajors.value = (data as any[]).filter((m: any) => m.collegeId === gradeFilter.collegeId)
    }
  }
  async function onGradeMajorChange() {
    gradeFilter.classId = undefined; gradeClasses.value = []
    if (gradeFilter.majorId) {
      const { data } = await http.get('/base-data/classes')
      gradeClasses.value = (data as any[]).filter((c: any) => c.majorId === gradeFilter.majorId)
    }
  }

  // ── 4. Pass Rates ──
  const passRateFilter = reactive({ collegeId: undefined as string | undefined, courseId: undefined as string | undefined })
  const passRateStats = ref<any>(null); const passRateLoading = ref(false)

  async function loadPassRateStats() {
    passRateLoading.value = true
    try {
      const params = buildFilterParams('pass-rates')
      const { data } = await http.get('/statistics/pass-rates/summary', { params })
      passRateStats.value = data
      await nextTick()
      renderPassRateCharts(data)
    } finally { passRateLoading.value = false }
  }

  function renderPassRateCharts(d: any) {
    const key = 'pr-'
    disposeCharts(key)
    const bc = d.byCollege ?? []
    renderBar(key + 'college', 'pr-college-chart', bc.map((x: any) => x.collegeName), bc.map((x: any) => +(x.passRate * 100).toFixed(1)), t('statisticsPage.collegePassRate'))
    const bcn = (d.byCourse ?? []).slice(0, 15)
    renderBar(key + 'course', 'pr-course-chart', bcn.map((x: any) => x.courseName), bcn.map((x: any) => +(x.passRate * 100).toFixed(1)), t('statisticsPage.coursePassRateTop'))
    renderLine(key + 'trend', 'pr-trend-chart', d.trendByTerm?.map((x: any) => x.termName) ?? [], d.trendByTerm?.map((x: any) => +(x.passRate * 100).toFixed(1)) ?? [], t('statisticsPage.termPassTrend'))
    renderPie(key + 'nature', 'pr-nature-chart', d.passRateByNature?.map((x: any) => ({ name: courseNatureLabel(x.nature, x.natureLabel), value: x.total })) ?? [], t('statisticsPage.natureRecords'))
  }

  // ── 5. Teacher Workload ──
  const workloadFilter = reactive({ collegeId: undefined as string | undefined })
  const workloadStats = ref<any>(null); const workloadLoading = ref(false)

  async function loadWorkloadStats() {
    workloadLoading.value = true
    try {
      const params = buildFilterParams('teacher-workload')
      const { data } = await http.get('/statistics/teacher-workload/summary', { params })
      workloadStats.value = data
      await nextTick()
      renderWorkloadCharts(data)
    } finally { workloadLoading.value = false }
  }

  function renderWorkloadCharts(d: any) {
    const key = 'wl-'
    disposeCharts(key)
    const bt = (d.byTeacher ?? []).slice(0, 20)
    renderBarHorizontal(key + 'teacher', 'wl-teacher-chart', bt.map((x: any) => x.teacherName), bt.map((x: any) => x.totalHours), t('statisticsPage.teacherWorkloadTop'))
    const bcol = d.byCollege ?? []
    renderBar(key + 'college', 'wl-college-chart', bcol.map((x: any) => x.collegeName), bcol.map((x: any) => x.avgHoursPerTeacher), t('statisticsPage.collegeHours'))
    const btit = d.byTitle ?? []
    renderBar(key + 'title', 'wl-title-chart', btit.map((x: any) => x.title), btit.map((x: any) => x.avgHours), t('statisticsPage.titleHours'))
    // distribute teachers by workload range
    const ranges = [
      { range: '0-50', min: 0, max: 50 },
      { range: '51-100', min: 51, max: 100 },
      { range: '101-150', min: 101, max: 150 },
      { range: '151-200', min: 151, max: 200 },
      { range: '200+', min: 201, max: 9999 },
    ]
    const dist = ranges.map(r => ({
      name: t('statisticsPage.hoursRange', { range: r.range }),
      value: (d.byTeacher ?? []).filter((x: any) => x.totalHours >= r.min && x.totalHours <= r.max).length
    }))
    renderPie(key + 'dist', 'wl-dist-chart', dist, t('statisticsPage.workloadDistribution'))
  }

  // ── 6. Classroom Utilization ──
  const classroomFilter = reactive({ buildingId: undefined as string | undefined, campusId: undefined as string | undefined })
  const classroomBuildings = ref<any[]>([]); const classroomCampuses = ref<any[]>([])
  const classroomStats = ref<any>(null); const classroomLoading = ref(false)

  async function loadClassroomStats() {
    classroomLoading.value = true
    try {
      const params = buildFilterParams('classroom-utilization')
      const { data } = await http.get('/statistics/classroom-utilization/summary', { params })
      classroomStats.value = data
      await nextTick()
      renderClassroomCharts(data)
    } finally { classroomLoading.value = false }
  }

  function renderClassroomCharts(d: any) {
    const key = 'cr-'
    disposeCharts(key)
    const bb = d.byBuilding ?? []
    renderBar(key + 'building', 'cr-building-chart', bb.map((x: any) => x.buildingName), bb.map((x: any) => +(x.utilizationRate * 100).toFixed(1)), t('statisticsPage.buildingUtilization'))
    const bdow = d.byDayOfWeek ?? []
    renderBar(key + 'dow', 'cr-dow-chart', bdow.map((x: any) => x.day >= 1 && x.day <= 7 ? t(`freeClassrooms.weekdays.${x.day}`) : x.dayLabel), bdow.map((x: any) => +(x.utilizationRate * 100).toFixed(1)), t('statisticsPage.dayUtilization'))
    const bts = d.byTimeSlot ?? []
    renderBar(key + 'slot', 'cr-slot-chart', bts.map((x: any) => t('statisticsPage.period', { number: x.period })), bts.map((x: any) => +(x.utilizationRate * 100).toFixed(1)), t('statisticsPage.slotUtilization'))
    renderBar(key + 'type', 'cr-type-chart', d.byClassroomType?.map((x: any) => x.roomType) ?? [], d.byClassroomType?.map((x: any) => +(x.utilizationRate * 100).toFixed(1)) ?? [], t('statisticsPage.typeUtilization'))
  }

  // ── Excel export ──
  function buildFilterParams(type: string): any {
    const p: any = {}
    if (globalTermId.value) p.academicTermId = globalTermId.value
    if (type === 'students') { if (studentFilter.collegeId) p.collegeId = studentFilter.collegeId; if (studentFilter.majorId) p.majorId = studentFilter.majorId; if (studentFilter.classId) p.classId = studentFilter.classId; if (studentFilter.grade) p.grade = studentFilter.grade }
    if (type === 'courses') { if (courseFilter.collegeId) p.collegeId = courseFilter.collegeId; if (courseFilter.categoryId) p.categoryId = courseFilter.categoryId; if (courseFilter.nature) p.nature = courseFilter.nature }
    if (type === 'grades') { if (gradeFilter.collegeId) p.collegeId = gradeFilter.collegeId; if (gradeFilter.majorId) p.majorId = gradeFilter.majorId; if (gradeFilter.classId) p.classId = gradeFilter.classId; if (gradeFilter.courseId) p.courseId = gradeFilter.courseId }
    if (type === 'pass-rates') { if (passRateFilter.collegeId) p.collegeId = passRateFilter.collegeId; if (passRateFilter.courseId) p.courseId = passRateFilter.courseId }
    if (type === 'teacher-workload') { if (workloadFilter.collegeId) p.collegeId = workloadFilter.collegeId }
    if (type === 'classroom-utilization') { if (classroomFilter.buildingId) p.buildingId = classroomFilter.buildingId; if (classroomFilter.campusId) p.campusId = classroomFilter.campusId }
    return p
  }
  async function exportStats(type: string) {
    const labelMap: Record<string, string> = { students: t('statisticsPage.students'), courses: t('statisticsPage.courses'), grades: t('statisticsPage.grades'), 'pass-rates': t('statisticsPage.passRates'), 'teacher-workload': t('statisticsPage.workloadExport'), 'classroom-utilization': t('statisticsPage.classroomsExport') }
    await downloadApiFile(`/statistics/${type}/export`, `${labelMap[type] ?? type}.xlsx`, { params: buildFilterParams(type) })
  }

  // ── Tab switching ──
  watch(activeTab, async (tab) => {
    const loadMap: Record<string, { load: () => Promise<void>; stats: any }> = {
      'students': { load: loadStudentStats, stats: studentStats },
      'courses': { load: loadCourseStats, stats: courseStats },
      'grades': { load: loadGradeStats, stats: gradeStats },
      'pass-rates': { load: loadPassRateStats, stats: passRateStats },
      'teacher-workload': { load: loadWorkloadStats, stats: workloadStats },
      'classroom-utilization': { load: loadClassroomStats, stats: classroomStats },
    }
    const entry = loadMap[tab]
    if (!entry) return
    if (!entry.stats.value) { await entry.load() } else { await nextTick(); renderActiveCharts() }
  })

  function renderActiveCharts() {
    const renderers: Record<string, () => void> = {
      students: () => studentStats.value && renderStudentCharts(studentStats.value),
      courses: () => courseStats.value && renderCourseCharts(courseStats.value),
      grades: () => gradeStats.value && renderGradeCharts(gradeStats.value),
      'pass-rates': () => passRateStats.value && renderPassRateCharts(passRateStats.value),
      'teacher-workload': () => workloadStats.value && renderWorkloadCharts(workloadStats.value),
      'classroom-utilization': () => classroomStats.value && renderClassroomCharts(classroomStats.value),
    }
    renderers[activeTab.value]?.()
  }
  watch(locale, async () => { await nextTick(); renderActiveCharts() })

  // ── Init ──
  onMounted(async () => {
    const [tRes, cRes, catRes, bRes, campRes] = await Promise.all([
      http.get('/base-data/terms'),
      http.get('/base-data/colleges'),
      http.get('/base-data/course-categories'),
      http.get('/base-data/buildings').catch(() => ({ data: [] })),
      http.get('/base-data/campuses').catch(() => ({ data: [] })),
    ])
    terms.value = tRes.data
    colleges.value = cRes.data
    courseCategories.value = catRes.data
    classroomBuildings.value = bRes.data
    classroomCampuses.value = campRes.data
    globalTermId.value = defaultAcademicTermId(terms.value) ?? ''
    loadStudentStats()
  })

  return {
    t, terms, colleges, courseCategories, activeTab, globalTermId, studentFilter, studentMajors,
    studentClasses, studentStats, studentLoading, loadStudentStats, onStudentCollegeChange,
    onStudentMajorChange, courseFilter, courseStats, courseLoading, loadCourseStats, gradeFilter,
    gradeMajors, gradeClasses, gradeStats, gradeLoading, loadGradeStats, onGradeCollegeChange,
    onGradeMajorChange, passRateFilter, passRateStats, passRateLoading, loadPassRateStats,
    workloadFilter, workloadStats, workloadLoading, loadWorkloadStats, classroomFilter,
    classroomBuildings, classroomCampuses, classroomStats, classroomLoading, loadClassroomStats,
    exportStats,
  }
}
