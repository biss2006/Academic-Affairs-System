<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { Plus, Refresh } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../api/http'
import { useAuthStore } from '../stores/auth'
import { academicTermLabel, academicTermOptionClass, defaultAcademicTermId } from '../utils/academicTerms'

const auth = useAuthStore()
const { t } = useI18n()
const isReviewer = computed(() =>
  auth.user?.roles.some((role) =>
    ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'].includes(role)) ?? false)
const isTeacher = computed(() =>
  (auth.user?.roles.includes('Teacher') ?? false) && !isReviewer.value)
const loading = ref(false)
const rows = ref<any[]>([])
const terms = ref<any[]>([])
const courses = ref<any[]>([])
const teachers = ref<any[]>([])
const submitDialog = ref(false)
const reviewDialog = ref(false)
const assignmentDialog = ref(false)
const page = ref(1)
const total = ref(0)
const pageSize = 20
const form = reactive<Record<string, any>>({})
const reviewForm = reactive<Record<string, any>>({})
const assignmentForm = reactive<Record<string, any>>({})
const filters = reactive({
  academicTermId: undefined as string | undefined,
  status: isTeacher.value ? undefined : 'Pending' as string | undefined,
})
const statusValues = ['Pending', 'Approved', 'Rejected', 'Withdrawn']
const statusLabel = (value: string) => t(`teachingPreferences.statuses.${value}`)
const statusTypes: Record<string, 'success' | 'warning' | 'danger' | 'info'> = {
  Pending: 'warning',
  Approved: 'success',
  Rejected: 'danger',
  Withdrawn: 'info',
}

async function load(resetPage = false) {
  if (resetPage) page.value = 1
  loading.value = true
  try {
    const endpoint = isTeacher.value
      ? '/teacher-course-applications/mine'
      : '/teacher-course-applications/reviews'
    const { data } = await http.get(endpoint, {
      params: { ...filters, page: page.value, pageSize },
    })
    rows.value = data.items
    total.value = data.total
    if (rows.value.length === 0 && page.value > 1) {
      page.value--
      await load()
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

function openSubmit() {
  Object.assign(form, {
    academicTermId: filters.academicTermId ??
      defaultAcademicTermId(terms.value),
    courseId: undefined,
    statement: '',
  })
  submitDialog.value = true
}

async function submit() {
  if (!form.academicTermId || !form.courseId) {
    ElMessage.warning(t('teachingPreferences.messages.selectTermCourse'))
    return
  }
  try {
    await http.post('/teacher-course-applications/mine', form)
    submitDialog.value = false
    ElMessage.success(t('teachingPreferences.messages.submitted'))
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

async function withdraw(row: any) {
  try {
    await ElMessageBox.confirm(t('teachingPreferences.messages.withdrawConfirm', { course: row.courseName }), t('teachingPreferences.messages.withdrawTitle'), {
      type: 'warning',
    })
    await http.delete(`/teacher-course-applications/mine/${row.id}`)
    await load()
  } catch (error: any) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  }
}

function openReview(row: any) {
  Object.assign(reviewForm, {
    id: row.id,
    title: `${row.teacherName} · ${row.courseCode} ${row.courseName}`,
    statement: row.statement,
    status: 'Approved',
    reviewComment: '',
  })
  reviewDialog.value = true
}

async function review() {
  try {
    await http.post(`/teacher-course-applications/${reviewForm.id}/review`, {
      status: reviewForm.status,
      reviewComment: reviewForm.reviewComment,
    })
    reviewDialog.value = false
    ElMessage.success(t(reviewForm.status === 'Approved' ? 'teachingPreferences.messages.approved' : 'teachingPreferences.messages.rejected'))
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

function openAssignment() {
  Object.assign(assignmentForm, {
    academicTermId: filters.academicTermId ??
      defaultAcademicTermId(terms.value),
    teacherId: undefined,
    courseId: undefined,
    comment: '',
  })
  assignmentDialog.value = true
}

async function assignTeacher() {
  if (!assignmentForm.academicTermId ||
      !assignmentForm.teacherId ||
      !assignmentForm.courseId) {
    ElMessage.warning(t('teachingPreferences.messages.selectAll'))
    return
  }
  try {
    await http.post('/teacher-course-applications/assign', assignmentForm)
    assignmentDialog.value = false
    ElMessage.success(t('teachingPreferences.messages.assigned'))
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

onMounted(async () => {
  const requests: Promise<any>[] = [http.get('/base-data/terms')]
  if (isTeacher.value) {
    requests.push(http.get('/teacher-course-applications/course-options'))
  } else {
    requests.push(http.get('/teacher-course-applications/assignment-options'))
  }
  const [termRes, optionRes] = await Promise.all(requests)
  terms.value = termRes.data
  if (isTeacher.value) {
    courses.value = optionRes?.data ?? []
  } else {
    courses.value = optionRes?.data?.courses ?? []
    teachers.value = optionRes?.data?.teachers ?? []
  }
  filters.academicTermId = defaultAcademicTermId(terms.value)
  await load()
})
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.teachingEligibility') }}</span>
        <h2>{{ t(isTeacher ? 'teachingPreferences.teacherTitle' : 'teachingPreferences.reviewerTitle') }}</h2><p>{{ t(isTeacher ? 'teachingPreferences.teacherDescription' : 'teachingPreferences.reviewerDescription') }}</p>
      </div>
      <div class="page-actions">
        <el-button v-if="isTeacher" type="primary" :icon="Plus" @click="openSubmit">
          {{ t('teachingPreferences.apply') }}
        </el-button>
        <el-button v-else type="primary" :icon="Plus" @click="openAssignment">
          {{ t('teachingPreferences.assign') }}
        </el-button>
      </div>
    </section>

    <section class="eligibility-flow">
      <div class="active"><span>{{ t('teachingPreferences.teacher') }}</span><b>{{ t('teachingPreferences.selectTermSubject') }}</b></div>
      <i>→</i>
      <div><span>{{ t('teachingPreferences.college') }}</span><b>{{ t('teachingPreferences.reviewAssign') }}</b></div>
      <i>→</i>
      <div><span>{{ t('teachingPreferences.academicOffice') }}</span><b>{{ t('teachingPreferences.mergeAssign') }}</b></div>
      <i>→</i>
      <div><span>{{ t('teachingPreferences.scheduling') }}</span><b>{{ t('teachingPreferences.generateTimetable') }}</b></div>
    </section>

    <section class="data-card">
      <div class="filter-bar">
        <el-select v-model="filters.academicTermId" clearable :placeholder="t('teachingPreferences.allTerms')" @change="load(true)">
          <el-option v-for="item in terms" :key="item.id" :label="academicTermLabel(item)" :value="item.id" :class="academicTermOptionClass(item)" />
        </el-select>
        <el-select v-model="filters.status" clearable :placeholder="t('teachingPreferences.allStatuses')" @change="load(true)">
          <el-option v-for="value in statusValues" :key="value" :label="statusLabel(value)" :value="value" />
        </el-select>
        <el-button :icon="Refresh" @click="() => load()">{{ t('teachingPreferences.refresh') }}</el-button><span>{{ t('teachingPreferences.total', { count: total }) }}</span>
      </div>

      <el-table v-loading="loading" :data="rows" class="data-table">
        <el-table-column v-if="!isTeacher" :label="t('teachingPreferences.applicant')" min-width="170">
          <template #default="{ row }">
            <div class="course-name"><b>{{ row.teacherName }}</b><span>{{ row.teacherNumber }} · {{ row.teacherCollegeName }}</span></div>
          </template>
        </el-table-column>
        <el-table-column :label="t('teachingPreferences.course')" min-width="220">
          <template #default="{ row }">
            <div class="course-name"><b>{{ row.courseName }}</b><span>{{ row.courseCode }} · {{ row.courseCollegeName || row.collegeName }}</span></div>
          </template>
        </el-table-column>
        <el-table-column prop="termName" :label="t('teachingPreferences.term')" min-width="180" />
        <el-table-column :label="t('teachingPreferences.statement')" min-width="180">
          <template #default="{ row }">{{ row.statement || '—' }}</template>
        </el-table-column>
        <el-table-column :label="t('teachingPreferences.status')" width="100">
          <template #default="{ row }"><el-tag :type="statusTypes[row.status]">{{ statusLabel(row.status) }}</el-tag></template>
        </el-table-column>
        <el-table-column :label="t('teachingPreferences.reviewComment')" min-width="160">
          <template #default="{ row }">{{ row.reviewComment || '—' }}</template>
        </el-table-column>
        <el-table-column :label="t('teachingPreferences.actions')" width="180" fixed="right">
          <template #default="{ row }">
            <el-button link type="primary" @click="$router.push({ path: '/approvals', query: { progressType: 'TeacherCourseApplication', progressId: row.id } })">{{ t('approvalProgress.title') }}</el-button>
            <el-button v-if="isTeacher && row.status === 'Pending'" link type="danger" @click="withdraw(row)">{{ t('teachingPreferences.withdraw') }}</el-button><el-button v-if="!isTeacher && row.status === 'Pending'" link type="primary" @click="openReview(row)">{{ t('teachingPreferences.review') }}</el-button><span v-if="row.status !== 'Pending'" class="muted-action">{{ t('teachingPreferences.processed') }}</span>
          </template>
        </el-table-column>
        <template #empty><el-empty :description="t(isTeacher ? 'teachingPreferences.emptyTeacher' : 'teachingPreferences.emptyReviewer')" /></template>
      </el-table>
      <el-pagination
        v-if="total > pageSize"
        v-model:current-page="page"
        :page-size="pageSize"
        :total="total"
        layout="total, prev, pager, next"
        class="table-pagination"
        @current-change="() => load()"
      />
    </section>

    <el-dialog v-model="submitDialog" :title="t('teachingPreferences.submitTitle')" width="600px">
      <el-form label-position="top">
        <div class="form-grid">
          <el-form-item :label="t('teachingPreferences.term')" required>
            <el-select v-model="form.academicTermId">
              <el-option v-for="item in terms" :key="item.id" :label="academicTermLabel(item)" :value="item.id" :class="academicTermOptionClass(item)" />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('teachingPreferences.proposedCourse')" required>
            <el-select v-model="form.courseId" filterable>
              <el-option v-for="item in courses" :key="item.id" :label="`${item.code} · ${item.name}`" :value="item.id" />
            </el-select>
          </el-form-item>
        </div>
        <el-form-item :label="t('teachingPreferences.statement')">
          <el-input v-model="form.statement" type="textarea" :rows="4" maxlength="500" show-word-limit :placeholder="t('teachingPreferences.statementPlaceholder')" />
        </el-form-item>
      </el-form>
      <template #footer><el-button @click="submitDialog = false">{{ t('teachingPreferences.cancel') }}</el-button><el-button type="primary" @click="submit">{{ t('teachingPreferences.submitReview') }}</el-button></template>
    </el-dialog>

    <el-dialog v-model="reviewDialog" :title="t('teachingPreferences.reviewTitle')" width="580px">
      <div class="constraint-title">{{ reviewForm.title }}</div>
      <el-descriptions :column="1" border>
        <el-descriptions-item :label="t('teachingPreferences.teacherStatement')">{{ reviewForm.statement || t('teachingPreferences.notProvided') }}</el-descriptions-item>
      </el-descriptions>
      <el-form label-position="top" style="margin-top: 16px">
        <el-form-item :label="t('teachingPreferences.conclusion')">
          <el-radio-group v-model="reviewForm.status">
            <el-radio-button value="Approved">{{ t('teachingPreferences.approve') }}</el-radio-button><el-radio-button value="Rejected">{{ t('teachingPreferences.reject') }}</el-radio-button>
          </el-radio-group>
        </el-form-item>
        <el-form-item :label="t('teachingPreferences.reviewComment')">
          <el-input v-model="reviewForm.reviewComment" type="textarea" :rows="3" maxlength="500" show-word-limit />
        </el-form-item>
      </el-form>
      <template #footer><el-button @click="reviewDialog = false">{{ t('teachingPreferences.cancel') }}</el-button><el-button type="primary" @click="review">{{ t('teachingPreferences.confirmReview') }}</el-button></template>
    </el-dialog>

    <el-dialog v-model="assignmentDialog" :title="t('teachingPreferences.assignmentTitle')" width="640px">
      <el-alert
        :title="t('teachingPreferences.assignmentHint')"
        type="info"
        :closable="false"
        show-icon
      />
      <el-form label-position="top" style="margin-top: 18px">
        <el-form-item :label="t('teachingPreferences.term')" required>
          <el-select v-model="assignmentForm.academicTermId" style="width: 100%">
            <el-option v-for="item in terms" :key="item.id" :label="academicTermLabel(item)" :value="item.id" :class="academicTermOptionClass(item)" />
          </el-select>
        </el-form-item>
        <div class="form-grid">
          <el-form-item :label="t('teachingPreferences.teacher')" required>
            <el-select
              v-model="assignmentForm.teacherId"
              filterable
              style="width: 100%"
              :placeholder="t('teachingPreferences.teacherPlaceholder')"
            >
              <el-option
                v-for="item in teachers"
                :key="item.id"
                :label="`${item.teacherNumber} · ${item.name}`"
                :value="item.id"
              >
                <span>{{ item.teacherNumber }} · {{ item.name }}</span>
                <small class="option-hint">{{ item.collegeName }}{{ item.title ? ` · ${item.title}` : '' }}</small>
              </el-option>
            </el-select>
          </el-form-item>
          <el-form-item :label="t('teachingPreferences.courseLabel')" required>
            <el-select
              v-model="assignmentForm.courseId"
              filterable
              style="width: 100%"
              :placeholder="t('teachingPreferences.coursePlaceholder')"
            >
              <el-option
                v-for="item in courses"
                :key="item.id"
                :label="`${item.code} · ${item.name}`"
                :value="item.id"
              >
                <span>{{ item.code }} · {{ item.name }}</span>
                <small class="option-hint">{{ item.collegeName }} · {{ t('teachingPreferences.credits', { count: item.credits }) }}</small>
              </el-option>
            </el-select>
          </el-form-item>
        </div>
        <el-form-item :label="t('teachingPreferences.assignmentComment')">
          <el-input
            v-model="assignmentForm.comment"
            type="textarea"
            :rows="3"
            maxlength="500"
            show-word-limit
            :placeholder="t('teachingPreferences.assignmentPlaceholder')"
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="assignmentDialog = false">{{ t('teachingPreferences.cancel') }}</el-button><el-button type="primary" @click="assignTeacher">{{ t('teachingPreferences.confirmAssign') }}</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.option-hint {
  float: right;
  margin-left: 20px;
  color: #8a93a5;
  font-size: 11px;
}
</style>
