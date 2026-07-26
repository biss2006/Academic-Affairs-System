<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { Collection, OfficeBuilding, School, UserFilled } from '@element-plus/icons-vue'
import http from '../api/http'
import { useAuthStore } from '../stores/auth'
import StudentDashboardView from './StudentDashboardView.vue'

interface DashboardData {
  currentTerm?: { name: string; startDate: string; endDate: string }
  counts: Record<string, number>
}

const router = useRouter()
const auth = useAuthStore()
const isStudentOverview = computed(() =>
  auth.user?.roles.includes('Student') &&
  !auth.user.roles.some((role) =>
    ['SuperAdmin', 'AcademicAdmin', 'CollegeAdmin'].includes(role),
  ),
)
const loading = ref(true)
const data = ref<DashboardData>({ counts: {} })

const stats = computed(() => [
  { label: '学院', value: data.value.counts.colleges ?? 0, unit: '个', icon: School },
  { label: '教师档案', value: data.value.counts.teachers ?? 0, unit: '人', icon: UserFilled },
  { label: '学生档案', value: data.value.counts.students ?? 0, unit: '人', icon: OfficeBuilding },
  { label: '课程库', value: data.value.counts.courses ?? 0, unit: '门', icon: Collection },
])

onMounted(async () => {
  if (isStudentOverview.value) {
    loading.value = false
    return
  }
  try {
    data.value = (await http.get('/dashboard')).data
  } finally {
    loading.value = false
  }
})
</script>

<template>
  <StudentDashboardView v-if="isStudentOverview" />
  <div v-else v-loading="loading" class="dashboard">
    <section class="term-hero">
      <div>
        <span class="section-kicker">CURRENT TERM</span>
        <h2>{{ data.currentTerm?.name ?? '尚未设置当前学期' }}</h2>
        <p v-if="data.currentTerm">
          {{ data.currentTerm.startDate }} 至 {{ data.currentTerm.endDate }}
        </p>
        <p v-else>请先在基础数据中建立学期档案。</p>
      </div>
      <button
        v-if="auth.user?.roles.some((role) => ['SuperAdmin', 'AcademicAdmin'].includes(role))"
        type="button"
        @click="router.push('/base-data')"
      >
        <span>维护学期与组织数据</span>
        <b>→</b>
      </button>
    </section>

    <section class="metric-grid">
      <article v-for="stat in stats" :key="stat.label" class="metric-card">
        <el-icon><component :is="stat.icon" /></el-icon>
        <div>
          <span>{{ stat.label }}</span>
          <strong>{{ stat.value }}<small>{{ stat.unit }}</small></strong>
        </div>
      </article>
    </section>

    <section class="dashboard-grid">
      <article class="work-card foundation-card">
        <div class="card-heading">
          <div>
            <span class="section-kicker">FOUNDATION</span>
            <h3>基础数据完整度</h3>
          </div>
          <span class="status-chip">运行中</span>
        </div>
        <div class="foundation-list">
          <div>
            <span>组织体系</span>
            <b>校区 → 学院 → 专业 → 行政班</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>教学空间</span>
            <b>校区 → 教学楼 → 教室</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>权限体系</span>
            <b>角色权限 + 学院数据范围</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>人员课程</span>
            <b>教师档案 + 学生档案 + 课程库</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>培养方案</span>
            <b>{{ data.counts.curriculumPlans ?? 0 }} 个版本 · 模块化课程结构</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>教学任务</span>
            <b>{{ data.counts.teachingTasks ?? 0 }} 个教学班 · 教师与行政班</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>排课课表</span>
            <b>{{ data.counts.schedulePlans ?? 0 }} 个版本 · 冲突校验与发布</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>学生选课</span>
            <b>{{ data.counts.courseSelectionRounds ?? 0 }} 个批次 · {{ data.counts.courseEnrollments ?? 0 }} 条有效选课</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>成绩管理</span>
            <b>{{ data.counts.gradeSheets ?? 0 }} 张登记册 · {{ data.counts.publishedGradeSheets ?? 0 }} 张已发布</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>考试考场</span>
            <b>{{ data.counts.examPlans ?? 0 }} 个计划 · {{ data.counts.examSessions ?? 0 }} 个场次</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>学籍异动</span>
            <b>{{ data.counts.studentStatusChanges ?? 0 }} 项申请 · {{ data.counts.pendingStudentStatusChanges ?? 0 }} 项审核中</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>毕业审核</span>
            <b>{{ data.counts.graduationAuditBatches ?? 0 }} 个批次 · {{ data.counts.publishedGraduationAuditBatches ?? 0 }} 个已发布</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>学位授予</span>
            <b>{{ data.counts.degreeAwardBatches ?? 0 }} 个批次 · {{ data.counts.publishedDegreeAwardBatches ?? 0 }} 个已发布</b>
            <i class="done">已建立</i>
          </div>
          <div>
            <span>毕业离校</span>
            <b>{{ data.counts.graduationClearanceBatches ?? 0 }} 个批次 · {{ data.counts.openGraduationClearanceBatches ?? 0 }} 个办理中</b>
            <i class="done">已建立</i>
          </div>
        </div>
      </article>

      <article class="work-card phase-card">
        <span class="section-kicker">NEXT MILESTONE</span>
        <h3>下一段业务链</h3>
        <p>毕业离校事项配置、责任角色分工、学生进度与批次关闭已就绪，核心教务业务链已形成闭环。</p>
        <div class="phase-line">
          <span class="active">基础底座</span>
          <span class="active">人员档案</span>
          <span class="active">培养方案</span>
          <span class="active">排课课表</span>
          <span class="active">学生选课</span>
          <span class="active">成绩管理</span>
          <span class="active">考试考场</span>
          <span class="active">学籍异动</span>
          <span class="active">毕业审核</span>
          <span class="active">学位授予</span>
          <span class="active">毕业离校</span>
        </div>
      </article>
    </section>
  </div>
</template>
