import enUS from '../src/i18n/messages/en-US.ts'
import zhCN from '../src/i18n/messages/zh-CN.ts'
import { readFileSync, readdirSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

function readMessages(value, locale, prefix = '') {
  return Object.entries(value).flatMap(([key, child]) => {
    const path = prefix ? `${prefix}.${key}` : key
    // Status codes and HTTP error codes are also used as message keys.
    if (!/^[A-Za-z0-9]+(?:[._-][A-Za-z0-9]+)*$/.test(key)) {
      throw new Error(`${locale}: invalid message key "${path}"`)
    }
    if (child && typeof child === 'object' && !Array.isArray(child)) {
      return readMessages(child, locale, path)
    }
    if (typeof child !== 'string' || !child.trim()) {
      throw new Error(`${locale}: expected a non-empty message for "${path}"`)
    }
    return [[path, child]]
  })
}

function catalog(messages, locale) {
  const entries = readMessages(messages, locale)
  const result = new Map(entries)
  if (result.size !== entries.length) throw new Error(`${locale}: duplicate message paths`)
  for (const [key, value] of result) {
    if (value.includes('.') && result.has(value)) {
      throw new Error(`${locale}: "${key}" uses a message key as its translation`)
    }
  }
  return result
}

const reference = catalog(zhCN, 'zh-CN')
const candidate = catalog(enUS, 'en-US')
const missing = [...reference.keys()].filter((key) => !candidate.has(key))
const extra = [...candidate.keys()].filter((key) => !reference.has(key))

// Fully migrated pages must not silently reintroduce hardcoded Chinese UI copy.
const completedViews = ['CoursesView.vue', 'OtherExamsView.vue', 'BaseDataView.vue', 'OfficialDocumentsView.vue', 'CampusRegistrationsView.vue', 'ClassroomReservationsView.vue', 'CourseAdjustmentsView.vue', 'UsersView.vue', 'OperationsConsoleView.vue', 'PhysicalFitnessView.vue', 'TeacherAttendanceView.vue', 'TimetableView.vue', 'GradeAnalyticsView.vue', 'CourseSelectionView.vue', 'ExamsView.vue', 'ExperimentsView.vue', 'MakeupExamsView.vue', 'TeachingTasksView.vue']
const hardcoded = completedViews.filter((name) => {
  const file = fileURLToPath(new URL(`../src/views/${name}`, import.meta.url))
  let source = readFileSync(file, 'utf8')
  // These are editable persisted business defaults, not display labels.
  if (name === 'BaseDataView.vue') source = source.replace("degreeType: '学士'", '').replace("roomType: '普通教室'", '')
  return /\p{Script=Han}/u.test(source)
})
// These pages retain Chinese API values or editable business defaults in script.
// Guard their templates separately, ignoring non-rendered comments.
for (const name of ['TeachingMonitoringView.vue', 'AcademicPlanningView.vue', 'PersonnelView.vue', 'StatisticsView.vue', 'EvaluationView.vue', 'ApprovalCenterView.vue', 'StudentAttendanceView.vue', 'NotificationCenterView.vue', 'GradeAnalyticsView.vue', 'ExperimentGradesView.vue', 'TimetableView.vue', 'TeacherAttendanceView.vue', 'GradesView.vue', 'ExamsView.vue', 'MakeupExamsView.vue', 'CurriculumView.vue', 'PhysicalFitnessView.vue', 'CourseSelectionView.vue', 'TeachingTasksView.vue', 'ComprehensiveAssessmentsView.vue', 'DormitoryHygieneView.vue', 'ExperimentsView.vue', 'SchedulesView.vue']) {
  const source = readFileSync(new URL(`../src/views/${name}`, import.meta.url), 'utf8')
  const start = source.indexOf('<template>')
  const end = source.lastIndexOf('</template>')
  if (start < 0 || end < start) throw new Error(`Missing template in ${name}`)
  const template = source.slice(start, end).replace(/<!--[\s\S]*?-->/g, '')
  if (/\p{Script=Han}/u.test(template)) hardcoded.push(name)
}
const viewsDirectory = new URL('../src/views/', import.meta.url)
const missingReferences = []
const numericPlaceholderReferences = []
for (const name of readdirSync(viewsDirectory).filter((file) => file.endsWith('.vue'))) {
  const source = readFileSync(new URL(name, viewsDirectory), 'utf8')
  for (const match of source.matchAll(/(?:^|[.\"'])k\d+(?=[.\"']|$)/gm)) {
    numericPlaceholderReferences.push(`${name}: ${match[0].trim()}`)
  }
  for (const match of source.matchAll(/(?<![\w.])(?:\$?t|translate)\(\s*(['"])([^'"\r\n]+)\1/g)) {
    if (!reference.has(match[2])) missingReferences.push(`${name}: ${match[2]}`)
  }
}
const fixedLocaleViews = readdirSync(viewsDirectory).filter((name) => name.endsWith('.vue') &&
  /(?:toLocale(?:Date|Time)?String|DateTimeFormat|NumberFormat|Collator)\(['"]zh-CN['"]/.test(readFileSync(new URL(name, viewsDirectory), 'utf8')))

const placeholders = (value) => [...new Set([...value.matchAll(/\{(\w+)\}/g)].map((match) => match[1]))].sort().join(',')
const mismatched = [...reference].filter(([key, value]) => candidate.has(key) && placeholders(value) !== placeholders(candidate.get(key))).map(([key]) => key)

if (missing.length || extra.length || hardcoded.length || mismatched.length || fixedLocaleViews.length || missingReferences.length || numericPlaceholderReferences.length) {
  if (missing.length) console.error(`en-US missing keys:\n${missing.join('\n')}`)
  if (extra.length) console.error(`en-US extra keys:\n${extra.join('\n')}`)
  if (hardcoded.length) console.error(`Hardcoded Chinese in completed views:\n${hardcoded.join('\n')}`)
  if (mismatched.length) console.error(`Interpolation parameters differ:\n${mismatched.join('\n')}`)
  if (fixedLocaleViews.length) console.error(`Fixed Chinese display formats:\n${fixedLocaleViews.join('\n')}`)
  if (missingReferences.length) console.error(`Missing view translations:\n${missingReferences.join('\n')}`)
  if (numericPlaceholderReferences.length) console.error(`Numeric placeholder i18n references:\n${numericPlaceholderReferences.join('\n')}`)
  process.exitCode = 1
} else {
  console.log(`i18n catalogs match (${reference.size} keys).`)
}
