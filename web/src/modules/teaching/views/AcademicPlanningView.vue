<script setup lang="ts">
import { useI18n } from 'vue-i18n'
const { t, locale } = useI18n()
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { Delete, MagicStick, Refresh, Search } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../../../api/http'

import { usePlanningSimulation, type PlanningTerm } from '../composables/usePlanningSimulation'

import { useRouter } from 'vue-router'
import { usePlanningTrial, type PlanOverview } from '../../../stores/planningTrial'

const trial = usePlanningTrial()
const router = useRouter()
function trySemester(term: PlanningTerm) {
  const plan: PlanOverview = payload.value
  trial.draft = {
    planId: plan.plan.id,
    semester: term.semester,
    termIds: (plan.termMap ?? []).filter(item => item.semester === term.semester).map(item => item.academicTermId),
    terms: terms.value.map(item => ({ semester: item.semester, courseIds: [...item.courseIds] })),
  }
  void router.push({ path: '/course-selections', query: { trial: 'plan' } })
}

const loading = ref(false)
const initialized = ref(false)
const payload = ref<any>(null)
const terms = ref<PlanningTerm[]>([])
const keyword = ref('')
const moduleFilter = ref('')
const selectedCourseIds = ref<string[]>([])
const batchSemester = ref<number>()
let loadRequest = 0
const { simulation, simulationLoading, simulate, cancelSimulation } = usePlanningSimulation(terms, initialized)

const courses = computed<any[]>(() => payload.value?.courses ?? [])
const baseline = computed(() => payload.value?.baseline ?? {})
const projected = computed(() => simulation.value?.projected ?? {
  earnedCredits: baseline.value.earnedCredits ?? 0,
  planCompletedCredits: baseline.value.planCompletedCredits ?? 0,
  creditGap: baseline.value.creditGap ?? 0,
  completionRate: baseline.value.completionRate ?? 0,
  requirementCount: baseline.value.requirementCount ?? 0,
  passedRequirementCount: baseline.value.passedRequirementCount ?? 0,
  missingRequirements: baseline.value.missingRequirements ?? [],
  graduationConclusion: 'Ineligible',
  estimatedGraduationTerm: t('academicPlanning.waiting'),
  isBeyondStandard: false,
})
const modules = computed(() =>
  [...new Map(courses.value.map((course) =>
    [course.moduleCode, { code: course.moduleCode, name: course.moduleName }],
  )).values()],
)
const assigned = computed(() => {
  const result = new Map<string, number>()
  for (const term of terms.value) {
    for (const courseId of term.courseIds) result.set(courseId, term.semester)
  }
  return result
})
const remainingCourses = computed(() => {
  const normalized = keyword.value.trim().toLowerCase()
  return courses.value.filter((course) => {
    if (['Completed', 'InProgress', 'Retaking'].includes(course.status)) return false
    if (moduleFilter.value && course.moduleCode !== moduleFilter.value) return false
    return !normalized ||
      `${course.courseCode} ${course.courseName} ${course.moduleName}`
        .toLowerCase()
        .includes(normalized)
  })
})
const plannedCourseCount = computed(() =>
  terms.value.reduce((count, term) => count + term.courseIds.length, 0),
)
const plannedCredits = computed(() =>
  courses.value
    .filter((course) => assigned.value.has(course.courseId))
    .reduce((sum, course) => sum + Number(course.credits), 0),
)
const conflictCourseIds = computed(() =>
  new Set<string>((simulation.value?.conflicts ?? []).map((item: any) => item.courseId)),
)
const termSummaryMap = computed(() =>
  new Map<number, any>((simulation.value?.termSummaries ?? [])
    .map((item: any) => [item.semester, item])),
)

function courseById(courseId: string) {
  return courses.value.find((course) => course.courseId === courseId)
}

function typeLabel(type: string) {
  return t(type === 'Required' ? 'academicPlanning.required' : 'academicPlanning.elective')
}

function setCourseSemester(courseId: string, semester?: number) {
  for (const term of terms.value) {
    term.courseIds = term.courseIds.filter((id) => id !== courseId)
  }
  if (semester) {
    const target = terms.value.find((term) => term.semester === semester)
    if (target) target.courseIds.push(courseId)
  }
}

function removeCourse(courseId: string) {
  setCourseSemester(courseId)
}

function setCourseSelected(courseId: string, selected: boolean) {
  if (selected) {
    if (!selectedCourseIds.value.includes(courseId)) {
      selectedCourseIds.value.push(courseId)
    }
    return
  }
  selectedCourseIds.value = selectedCourseIds.value.filter((id) => id !== courseId)
}

function arrangeSelectedCourses() {
  if (!batchSemester.value || !selectedCourseIds.value.length) return
  const courseIds = selectedCourseIds.value.filter((courseId) =>
    courses.value.some((course) => course.courseId === courseId),
  )
  for (const courseId of courseIds) {
    setCourseSemester(courseId, batchSemester.value)
  }
  selectedCourseIds.value = []
  const target = terms.value.find((term) => term.semester === batchSemester.value)
  ElMessage.success(t('academicPlanning.arranged', { count: courseIds.length, term: target ? target.label : t('academicPlanning.semester', { number: batchSemester.value }) }))
}

function applySuggestion() {
  const target = terms.value.find(
    (term) => term.semester === payload.value?.plan?.nextSemester,
  )
  if (!target) return
  const ids = (payload.value?.nextSemesterSuggestion ?? [])
    .map((course: any) => course.courseId)
    .filter((courseId: string) => !assigned.value.has(courseId))
  target.courseIds.push(...ids)
  ElMessage.success(t('academicPlanning.suggestionsApplied', { count: ids.length }))
}

function clearPlan() {
  for (const term of terms.value) term.courseIds = []
}

async function load(preserveDraft = false, restore = false) {
  const request = ++loadRequest
  cancelSimulation()
  loading.value = true
  initialized.value = false
  try {
    const { data } = await http.get('/student/academic-planning')
    if (request !== loadRequest) return
    const coursesBySemester = new Map(terms.value.map(term => [term.semester, term.courseIds]))
    const saved = restore && trial.draft?.planId === data.plan.id ? trial.draft : undefined
    const available = new Set(data.courses.filter((course: { status: string }) =>
      !['Completed', 'InProgress', 'Retaking'].includes(course.status)).map((course: { courseId: string }) => course.courseId))
    if (!preserveDraft) trial.draft = undefined
    payload.value = data
    terms.value = data.terms.map((term: PlanningTerm) => ({
      ...term,
      courseIds: (preserveDraft ? coursesBySemester.get(term.semester)
        : saved?.terms.find(item => item.semester === term.semester)?.courseIds)?.filter(id => available.has(id)) ?? [],
    }))
    if (!preserveDraft) {
      selectedCourseIds.value = []
      batchSemester.value = undefined
    }
    await simulate()
  } catch (error) {
    if (request === loadRequest) ElMessage.error(apiErrorMessage(error))
  } finally {
    if (request === loadRequest) {
      initialized.value = payload.value !== null
      loading.value = false
    }
  }
}

watch(locale, () => void load(true))
onMounted(() => void load(false, true))
onBeforeUnmount(() => {
  ++loadRequest
})
</script>

<template>
  <div class="page-stack academic-planning-page" v-loading="loading">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.degreeFlightPlan') }}</span>
        <h2>{{ t('studentCurriculum.planning') }}</h2>
        <p>{{ t('academicPlanning.intro') }}</p>
      </div>
      <div class="page-actions">
        <el-button :icon="Refresh" @click="load()">{{ t('academicPlanning.reset') }}</el-button>
        <el-button
          type="primary"
          :icon="MagicStick"
          :disabled="!payload?.nextSemesterSuggestion?.length"
          @click="applySuggestion"
        >
          {{ t('academicPlanning.applySuggestion') }}
        </el-button>
      </div>
    </section>

    <template v-if="payload">
      <section class="planning-cockpit academic-banner">
        <div class="student-call-sign">
          <span>{{ t('academicPlanning.studentYear', { year: payload.student.enrollmentYear, college: payload.student.collegeName }) }}</span>
          <h3>{{ t('academicPlanning.studentPlan', { name: payload.student.name }) }}</h3>
          <p>{{ payload.student.studentNumber }} · {{ payload.student.majorName }} · {{ payload.plan.name }} {{ payload.plan.version }}</p>
        </div>
        <div class="completion-dial" :aria-label="t('academicPlanning.completionAria')">
          <span>{{ t('academicPlanning.completion') }}</span>
          <b>{{ projected.completionRate }}<small>%</small></b>
          <i><em :style="{ width: `${projected.completionRate}%` }" /></i>
        </div>
        <div class="arrival-board">
          <span>{{ t('academicPlanning.graduation') }}</span>
          <b>{{ projected.estimatedGraduationTerm }}</b>
          <small :class="{ delayed: projected.isBeyondStandard }">
            {{ t(projected.isBeyondStandard ? 'academicPlanning.beyondStandard' : 'academicPlanning.withinStandard') }}
          </small>
        </div>
      </section>

      <section class="planning-metrics" :aria-label="t('academicPlanning.summaryAria')">
        <div>
          <span>{{ t('academicPlanning.earnedProjected') }}</span>
          <b>{{ baseline.earnedCredits }} <small>→</small> {{ projected.earnedCredits }}</b>
        </div>
        <div :class="{ alert: projected.creditGap > 0 }">
          <span>{{ t('academicPlanning.creditGap') }}</span>
          <b>{{ t('academicPlanning.credits', { count: projected.creditGap }) }}</b>
        </div>
        <div>
          <span>{{ t('academicPlanning.requirements') }}</span>
          <b>{{ t('academicPlanning.requirementsCount', { passed: projected.passedRequirementCount, total: projected.requirementCount }) }}</b>
        </div>
        <div>
          <span>{{ t('academicPlanning.simulation') }}</span>
          <b>{{ t('academicPlanning.coursesCredits', { count: plannedCourseCount, credits: plannedCredits }) }}</b>
        </div>
      </section>

      <section class="next-term-brief">
        <header>
          <span>{{ t('displayLabels.nextTermAdvice') }}</span>
          <h3>{{ t('academicPlanning.nextAdvice') }}</h3>
          <p>{{ payload.terms[0]?.label }}</p>
        </header>
        <div v-if="payload.nextSemesterSuggestion.length" class="suggestion-list">
          <article
            v-for="course in payload.nextSemesterSuggestion"
            :key="course.courseId"
          >
            <div>
              <span>{{ course.courseCode }} · {{ typeLabel(course.type) }}</span>
              <b>{{ course.courseName }}</b>
            </div>
            <small>{{ t('academicPlanning.credits', { count: course.credits }) }}</small>
            <p>{{ course.reason }}</p>
          </article>
        </div>
        <p v-else class="no-suggestion">
          {{ t('academicPlanning.noSuggestion') }}
        </p>
      </section>

      <section
        v-if="payload.latestGraduationAudit"
        class="official-audit-strip"
      >
        <div>
          <span>{{ t('academicPlanning.latestAudit') }}</span>
          <b>{{ payload.latestGraduationAudit.batchName }}</b>
          <small>{{ payload.latestGraduationAudit.publishedAt?.slice(0, 10) }}</small>
        </div>
        <p>
          {{ t('academicPlanning.officialResult', { result: t(payload.latestGraduationAudit.conclusion === 'Eligible' ? 'academicPlanning.eligible' : 'academicPlanning.ineligible'), credits: payload.latestGraduationAudit.earnedCredits }) }}
        </p>
        <em>{{ t('academicPlanning.auditNote') }}</em>
      </section>

      <section
        v-if="simulation?.conflicts?.length || simulation?.warnings?.length"
        class="planning-alerts"
      >
        <article v-for="item in simulation.conflicts" :key="`${item.type}-${item.courseId}-${item.prerequisiteCourseId}`">
          <span>{{ t('academicPlanning.prerequisiteConflict') }}</span>
          <p>{{ item.message }}</p>
        </article>
        <article v-for="(item, index) in simulation.warnings" :key="`${item.type}-${index}`" class="warning">
          <span>{{ t('academicPlanning.planningWarning') }}</span>
          <p>{{ item.message }}</p>
        </article>
      </section>

      <section class="planner-workspace">
        <aside class="course-pool">
          <header>
            <div>
              <span>{{ t('displayLabels.courseManifest') }}</span>
              <h3>{{ t('academicPlanning.coursePool') }}</h3>
            </div>
            <b>{{ remainingCourses.length }}</b>
          </header>
          <div class="pool-filters">
            <el-input
              v-model="keyword"
              :prefix-icon="Search"
              clearable
              :placeholder="t('academicPlanning.searchCourses')"
            />
            <el-select v-model="moduleFilter" clearable :placeholder="t('academicPlanning.allModules')">
              <el-option
                v-for="module in modules"
                :key="module.code"
                :label="module.name"
                :value="module.code"
              />
            </el-select>
          </div>
          <div class="batch-arrange-bar">
            <el-checkbox
              :model-value="remainingCourses.length > 0 && remainingCourses.every((course) => selectedCourseIds.includes(course.courseId))"
              :indeterminate="selectedCourseIds.some((courseId) => remainingCourses.some((course) => course.courseId === courseId)) && !remainingCourses.every((course) => selectedCourseIds.includes(course.courseId))"
              @change="(selected) => remainingCourses.forEach((course) => setCourseSelected(course.courseId, selected === true))"
            >
              {{ t('academicPlanning.selectAll', { count: selectedCourseIds.length }) }}
            </el-checkbox>
            <div>
              <el-select v-model="batchSemester" :placeholder="t('academicPlanning.batchSemester')">
                <el-option
                  v-for="term in terms"
                  :key="term.semester"
                  :label="t('academicPlanning.termOption', { number: term.semester, label: term.label })"
                  :value="term.semester"
                />
              </el-select>
              <el-button
                type="primary"
                :disabled="!batchSemester || !selectedCourseIds.length"
                @click="arrangeSelectedCourses"
              >
                {{ t('academicPlanning.batchArrange') }}
              </el-button>
            </div>
          </div>
          <div class="pool-list">
            <article
              v-for="course in remainingCourses"
              :key="course.courseId"
              :class="{
                assigned: assigned.has(course.courseId),
                conflicted: conflictCourseIds.has(course.courseId),
              }"
            >
              <div class="course-manifest-line">
                <el-checkbox
                  :model-value="selectedCourseIds.includes(course.courseId)"
                  :aria-label="t('academicPlanning.selectCourse', { name: course.courseName })"
                  @change="(selected) => setCourseSelected(course.courseId, selected === true)"
                >
                  {{ course.courseCode }} · {{ course.moduleName }}
                </el-checkbox>
                <i>{{ t('academicPlanning.credits', { count: course.credits }) }}</i>
              </div>
              <h4>{{ course.courseName }}</h4>
              <div class="course-flags">
                <span>{{ typeLabel(course.type) }}</span>
                <span>{{ t('academicPlanning.recommended', { number: course.recommendedSemester }) }}</span>
                <span v-if="course.status === 'Failed'" class="failed">{{ t('studentCurriculum.hasFailure') }}</span>
              </div>
              <p v-if="course.prerequisites.length">
                {{ t('academicPlanning.prerequisites') }}
                <template v-for="(item, index) in course.prerequisites" :key="item.courseId">
                  <b :class="{ ready: item.isCompleted || item.isInProgress }">{{ item.courseName }}</b>{{ Number(index) < course.prerequisites.length - 1 ? t('academicPlanning.separator') : '' }}
                </template>
              </p>
              <el-select
                :model-value="assigned.get(course.courseId)"
                clearable
                :placeholder="t('academicPlanning.scheduleSemester')"
                @change="setCourseSemester(course.courseId, $event)"
              >
                <el-option
                  v-for="term in terms"
                  :key="term.semester"
                  :label="t('academicPlanning.termOption', { number: term.semester, label: term.label })"
                  :value="term.semester"
                />
              </el-select>
            </article>
            <el-empty v-if="!remainingCourses.length" :description="t('academicPlanning.noCourses')" />
          </div>
        </aside>

        <main class="semester-runway" v-loading="simulationLoading">
          <header>
            <div>
              <span>{{ t('displayLabels.semesterRunway') }}</span>
              <h3>{{ t('academicPlanning.futureTerms') }}</h3>
              <p>{{ t('academicPlanning.futureHint') }}</p>
            </div>
            <el-button text :icon="Delete" @click="clearPlan">{{ t('academicPlanning.clear') }}</el-button>
          </header>

          <div class="runway-line">
            <article
              v-for="term in terms"
              :key="term.semester"
              class="semester-stop"
              :class="{ beyond: term.isBeyondStandard }"
            >
              <div class="semester-marker">
                <i>{{ term.semester }}</i>
                <span>{{ term.isBeyondStandard ? t('academicPlanning.extended') : t('academicPlanning.semester', { number: term.semester }) }}</span>
              </div>
              <div class="semester-sheet">
                <header>
                  <div>
                    <span>{{ term.label }}</span>
                    <h4>{{ term.semester === payload.plan.nextSemester ? t('academicPlanning.nextTerm') : t('academicPlanning.futureSemester', { number: term.semester - payload.plan.currentSemester }) }}</h4>
                  </div>
                  <b>
                    {{ termSummaryMap.get(term.semester)?.credits ?? 0 }}
                    <small>{{ t('businessLabels.credits') }}</small>
                  </b>
                </header>
                <el-button v-if="term.courseIds.length" type="primary" plain size="small" @click="trySemester(term)">
                  {{ t('planTrial.try') }}
                </el-button>
                <div v-if="term.courseIds.length" class="scheduled-courses">
                  <article
                    v-for="courseId in term.courseIds"
                    :key="courseId"
                    :class="{ conflicted: conflictCourseIds.has(courseId) }"
                  >
                    <div>
                      <span>{{ courseById(courseId)?.courseCode }} · {{ typeLabel(courseById(courseId)?.type) }}</span>
                      <b>{{ courseById(courseId)?.courseName }}</b>
                    </div>
                    <small>{{ t('academicPlanning.credits', { count: courseById(courseId)?.credits }) }}</small>
                    <el-button
                      text
                      type="danger"
                      :aria-label="t('academicPlanning.removeCourse')"
                      @click="removeCourse(courseId)"
                    >×</el-button>
                  </article>
                </div>
                <p v-else class="empty-semester">{{ t('academicPlanning.emptySemester') }}</p>
              </div>
            </article>
            <div class="graduation-gate" :class="{ ready: projected.graduationConclusion === 'Eligible' }">
              <span>{{ t('displayLabels.graduationGate') }}</span>
              <b>{{ t(projected.graduationConclusion === 'Eligible' ? 'academicPlanning.simulationEligible' : 'academicPlanning.simulationIncomplete') }}</b>
              <p>{{ projected.estimatedGraduationTerm }}</p>
            </div>
          </div>
        </main>
      </section>

      <section class="planning-closeout">
        <div>
          <span>{{ t('academicPlanning.remaining') }}</span>
          <h3>{{ projected.missingRequirements?.length ? t('academicPlanning.remainingCount', { count: projected.missingRequirements.length }) : t('academicPlanning.requirementsCovered') }}</h3>
        </div>
        <div class="missing-requirements">
          <span v-for="item in projected.missingRequirements" :key="item">{{ item }}</span>
          <em v-if="!projected.missingRequirements?.length">{{ t('academicPlanning.allCovered') }}</em>
        </div>
        <ul>
          <li v-for="item in payload.assumptions" :key="item">{{ item }}</li>
        </ul>
      </section>
    </template>
  </div>
</template>

<style scoped src="./AcademicPlanningView.css"></style>
