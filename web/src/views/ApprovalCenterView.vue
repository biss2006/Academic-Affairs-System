<script setup lang="ts">
import { getDisplayLocale } from "../i18n";
import { useI18n } from "vue-i18n";
const { t, locale } = useI18n();
import { computed, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import {
  Clock,
  DocumentChecked,
  Plus,
  Refresh,
  Switch,
} from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../api/http";
import { useAuthStore } from "../stores/auth";
import { usePluginStore } from "../stores/plugins";
import StudentLeavePanel from "../components/StudentLeavePanel.vue";
import ApprovalProgressDialog from "./approvals/ApprovalProgressDialog.vue";

import ApprovalPendingList from "./approvals/ApprovalPendingList.vue";
import ApprovalApplicationDialog from "./approvals/ApprovalApplicationDialog.vue";
import ApprovalSettingsDialogs from "./approvals/ApprovalSettingsDialogs.vue";
import ApprovalAuditDialog from "./approvals/ApprovalAuditDialog.vue";
import type { CourseOption, GradeOption, GradeRecordOption } from "./approvals/applicationOptions";

const pendingList = ref<InstanceType<typeof ApprovalPendingList>>();
const application = ref<InstanceType<typeof ApprovalApplicationDialog>>();
const settings = ref<InstanceType<typeof ApprovalSettingsDialogs>>();
const audit = ref<InstanceType<typeof ApprovalAuditDialog>>();
const auth = useAuthStore();
const plugins = usePluginStore();
const route = useRoute();
const router = useRouter();
const isManager = computed(
  () =>
    auth.user?.roles.some((r) =>
      ["SuperAdmin", "AcademicAdmin", "CollegeAdmin"].includes(r),
    ) ?? false,
);
const isSuperAdmin = computed(
  () => auth.user?.roles.includes("SuperAdmin") ?? false,
);
const isApprover = computed(
  () =>
    auth.user?.roles.some((r) =>
      [
        "SuperAdmin",
        "AcademicAdmin",
        "CollegeAdmin",
        "Counselor",
        "Teacher",
        "DormitoryAdmin",
        "StudentAffairsAdmin",
        "Leader",
      ].includes(r),
    ) ?? false,
);
const isTeacher = computed(
  () => auth.user?.roles.includes("Teacher") ?? false,
);
const isStudent = computed(
  () => auth.user?.roles.includes("Student") && !isManager.value,
);

const leavePanel = ref<InstanceType<typeof StudentLeavePanel> | null>(null);
async function showLeave(id: string) {
  await leavePanel.value?.focusLeave(id);
  document.getElementById('student-leave-panel')?.scrollIntoView({ behavior: 'smooth' });
}
const reviewed = ref<any[]>([]);
const reviewedPage = ref(1);
const reviewedTotal = ref(0);
const pendingTotal = ref(0);
const pendingPageSize = 20;
const targetApprovalType = computed(() => {
  const value = route.query.type;
  return typeof value === "string" ? value : undefined;
});
const targetApprovalId = computed(() => {
  const value = route.query.id;
  return typeof value === "string" ? value : undefined;
});
const targetSecondaryId = computed(() => typeof route.query.secondaryId === 'string' ? route.query.secondaryId : undefined);
const loading = ref(false);
const tab = ref(isApprover.value ? "pending" : "mine");
const auditTypes = computed(() => {
  if (isManager.value) return ['CourseExemption', 'DeferredExam', 'CourseSubstitution', 'StudentLeave', 'StudentStatusChange', 'StudentDiscipline', 'DormitoryApplication', 'AssessmentDeclaration', 'AssessmentAppeal', 'GradeModification', 'CourseAdjustment', 'TeacherCourseApplication', 'GradeSheet', 'GradeSubmissionBatch', 'ExperimentGradeSheet', 'GradeAppeal', 'AttendanceAppeal', 'ClassroomReservation', 'CampusRegistration', 'TeachingImprovement', 'GraduationClearance'];
  const types: string[] = [];
  if (auth.user?.roles.includes('DormitoryAdmin')) types.push('DormitoryApplication');
  if (auth.user?.roles.includes('StudentAffairsAdmin')) types.push('StudentDiscipline', 'AssessmentDeclaration', 'AssessmentAppeal');
  return types;
});
const applicationLinks = computed(() => {
  const roles = auth.user?.roles ?? [];
  const has = (...required: string[]) => required.some(role => roles.includes(role));
  const links: { label: string; path: string; plugin?: string; visible: boolean }[] = [
    { label: t('approvalCenter.applicationLinks.studentStatusChange'), path: '/student-status-changes', plugin: 'mingxu.student-services', visible: has('Student', 'Counselor', 'CollegeAdmin', 'AcademicAdmin', 'SuperAdmin') },
    { label: t('approvalCenter.applicationLinks.housing'), path: '/dormitory-hygiene', plugin: 'mingxu.campus-services', visible: has('Student') },
    { label: t('approvalCenter.applicationLinks.assessments'), path: '/comprehensive-assessments', plugin: 'mingxu.comprehensive-assessment', visible: has('Student') },
    { label: t('approvalCenterExtra.gradeAppeal'), path: '/grades', visible: has('Student') },
    { label: t('approvalCenter.applicationLinks.attendanceAppeal'), path: '/my-attendance', visible: has('Student') },
    { label: t('approvalCenter.applicationLinks.campusRegistration'), path: '/campus-registrations', plugin: 'mingxu.campus-services', visible: has('Student') },
    { label: t('approvalCenterExtra.classroom'), path: '/classroom-reservations', plugin: 'mingxu.campus-services', visible: roles.length > 0 },
    { label: t('approvalCenterExtra.teacherCourse'), path: '/teaching-preferences', visible: has('Teacher') },
    { label: t('approvalCenter.applicationLinks.studentDiscipline'), path: '/student-disciplines', visible: has('Counselor', 'CollegeAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'SuperAdmin') },
  ];
  return links.filter(link => link.visible && plugins.isEnabled(link.plugin));
});
const progressDialog = ref<InstanceType<typeof ApprovalProgressDialog>>();
function openProgress(type: string, id: string) {
  return progressDialog.value?.open(type, id);
}
const progressTypes = new Set([
  "CourseExemption",
  "DeferredExam",
  "CourseSubstitution",
  "GradeModification",
  "StudentStatusChange",
  "TeacherCourseApplication",
  "ClassroomReservation",
  "CourseAdjustment",
  "DormitoryApplication",
  "GradeSheet",
  "GradeSubmissionBatch",
  "ExperimentGradeSheet",
  "AssessmentDeclaration",
  "AssessmentAppeal",
]);

const enrolledCourses = ref<CourseOption[]>([]);
const gradeRecords = ref<GradeRecordOption[]>([]);
const myGrades = ref<GradeOption[]>([]);
const myExemptions = ref<any[]>([]);
const myDeferred = ref<any[]>([]);
const mySubstitutions = ref<any[]>([]);

const recordCount = computed(
  () =>
    myExemptions.value.length +
    myDeferred.value.length +
    mySubstitutions.value.length,
);

let loadSequence = 0;
async function load() {
  const sequence = ++loadSequence;
  loading.value = true;
  try {
    if (isApprover.value) {
      const [reviewedResponse] = await Promise.all([
        http.get('/approvals/reviewed', { params: { page: reviewedPage.value, pageSize: pendingPageSize } }),
        pendingList.value?.load(),
      ]);
      if (sequence !== loadSequence) return;
      reviewed.value = reviewedResponse.data.items;
      reviewedTotal.value = reviewedResponse.data.total;
    }
    if (isStudent.value) {
      const [courses, grades, ex, df, substitutions] = await Promise.all([
        http.get("/approvals/my-courses"),
        http.get("/approvals/my-grades"),
        http.get("/approvals/exemptions/mine"),
        http.get("/approvals/deferred/mine"),
        http.get("/approvals/substitutions/mine"),
      ]);
      if (sequence !== loadSequence) return;
      enrolledCourses.value = courses.data;
      myGrades.value = grades.data;
      myExemptions.value = ex.data;
      myDeferred.value = df.data;
      mySubstitutions.value = substitutions.data;
    }
    if (isTeacher.value) {
      const { data } = await http.get("/approvals/grade-records");
      if (sequence !== loadSequence) return;
      gradeRecords.value = data;
    }
  } catch (e) {
    if (sequence === loadSequence) ElMessage.error(apiErrorMessage(e));
  } finally {
    if (sequence === loadSequence) loading.value = false;
  }
}

function progressLabel(kind: string) {
  const labels: Record<string, string> = {
    submitted: "submitted",
    started: "started",
    created: "created",
    approved: "approved",
    rejected: "rejected",
    returned: "returned",
    published: "published",
    cancelled: "cancelled",
    counselorApproved: "counselorApproved",
    counselorRejected: "counselorRejected",
    legacyReviewed: "legacyReviewed",
    collegeApproved: "collegeApproved",
    collegeRejected: "collegeRejected",
    receivingCollegeApproved: "receivingCollegeApproved",
    receivingCollegeRejected: "receivingCollegeRejected",
    finalApproved: "finalApproved",
    finalRejected: "finalRejected",
    dormitoryApproved: "dormitoryApproved",
    dormitoryRejected: "dormitoryRejected",
  };
  return t(`approvalProgress.${labels[kind] ?? "submitted"}`);
}

function approvalLabel(item: any) {
  const types: Record<string, string> = {
    CourseExemption: "courseExemption",
    DeferredExam: "deferredExam",
    GradeModification: "gradeChange",
    CourseSubstitution: "courseSubstitution",
    StudentStatusChange: "studentStatusChange",
    GradeSheet: "gradeReview",
    AttendanceAppeal: "attendanceAppeal",
  };
  if (item.type === "TeacherCourseApplication")
    return t("approvalCenterExtra.teacherCourse");
  if (item.type === "ClassroomReservation")
    return t("approvalCenterExtra.classroom");
  if (item.type === "GradeAppeal") return t("approvalCenterExtra.gradeAppeal");
  if (item.type === "TeachingImprovement")
    return t("approvalCenterExtra.teachingImprovement");
  if (item.type === "GraduationClearance") return t("approvalCenterClearance");
  if (item.type === "StudentLeave") return t('approvalCenter.studentLeave');
  if (item.type === "StudentDiscipline") return t('approvalCenter.studentDiscipline');
  const extra: Record<string, string> = {
    GradeSubmissionBatch: "gradeBatch",
    ExperimentGradeSheet: "experimentGrade",
    CampusRegistration: "campusRegistration",
    DormitoryApplication: "dormitory",
    AssessmentDeclaration: "assessmentDeclaration",
    AssessmentAppeal: "assessmentAppeal",
  };
  if (extra[item.type]) return t(`approvalCenterExtra.${extra[item.type]}`);
  if (item.type === "CourseAdjustment") {
    const adjustments: Record<string, string> = {
      调课: "reschedule",
      停课: "cancelClass",
      补课: "makeupClass",
      代课: "substituteTeacher",
    };
    return adjustments[item.label]
      ? t(`adjustmentBatch.${adjustments[item.label]}`)
      : item.label || t("approvalCenterAdjustment");
  }
  return types[item.type] ? t(`approvalBatch.${types[item.type]}`) : item.label;
}

function approvalCountLabel(type: string) {
  if (type === "CourseAdjustment") return t("approvalCenterAdjustment");
  return approvalLabel({ type, label: type });
}

function approvalRoute(type: string) {
  const routes: Record<string, string> = {
    StudentStatusChange: "/student-status-changes",
    GradeSheet: "/grades",
    AttendanceAppeal: "/teacher-attendance",
    TeacherCourseApplication: "/teaching-preferences",
    ClassroomReservation: "/classroom-reservations",
    GradeSubmissionBatch: "/grades",
    ExperimentGradeSheet: "/experiment-grades",
    CampusRegistration: "/campus-registrations",
    DormitoryApplication: "/dormitory-applications",
    AssessmentDeclaration: "/comprehensive-assessments",
    AssessmentAppeal: "/comprehensive-assessments",
    GradeAppeal: "/grades",
    TeachingImprovement: "/evaluations",
    GraduationClearance: "/graduation-clearance",
    StudentDiscipline: "/student-disciplines",
  };
  return routes[type];
}

function statusText(status: string) {
  return status === "Submitted"
    ? t("approvalBatch.pendingReview")
    : status === "Approved"
      ? t("approvalBatch.approved")
      : t("approvalBatch.rejected");
}

function statusType(status: string) {
  return status === "Approved"
    ? "success"
    : status === "Rejected"
      ? "danger"
      : "warning";
}

watch(locale, () => { void load(); });
watch([targetApprovalType, targetApprovalId, targetSecondaryId], () => {
  if (!isApprover.value) return;
  pendingList.value?.reset();
  tab.value = 'pending';
  void load();
});
onMounted(async () => {
  if (
    isApprover.value &&
    (route.query.tab === "pending" || targetApprovalId.value)
  )
    tab.value = "pending";
  await load();
  if (
    typeof route.query.progressType === "string" &&
    progressTypes.has(route.query.progressType) &&
    typeof route.query.progressId === "string"
  )
    await openProgress(route.query.progressType, route.query.progressId);
});
</script>

<template>
  <div class="page-stack appr-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.approvalCenter') }}</span>
        <h2>{{ t("dashboard.admin.actions.approvals.label") }}</h2>
        <p>
          {{
            isStudent
              ? t(
                  "approvalBatch.requestChangesForCoursesYouTakeAndTrackReviewProgressAndOutcomes",
                )
              : isTeacher
                ? t(
                    "approvalBatch.submitTeachingRequestsAndTrackTheirProgressInOnePlace",
                  )
                : t("approvalBatch.manageAcademicRequestsAndReviewsInOnePlace")
          }}
        </p>
      </div>
      <div>
        <el-button v-if="isSuperAdmin" @click="settings?.openAttachmentSettings()">{{ t('approvalCenter.attachments.open') }}</el-button>
        <el-button v-if="isSuperAdmin" @click="settings?.openArchiveSettings()">{{ t('approvalCenter.archive.open') }}</el-button>
        <el-button v-if="isSuperAdmin" @click="settings?.openApplicationWindows()">{{ t('approvalCenter.applicationWindows.open') }}</el-button>
        <el-button v-if="auditTypes.length" @click="audit?.openAudit()">{{ t('approvalCenter.audit.title') }}</el-button>
        <el-button v-if="isSuperAdmin" @click="settings?.openWorkflowSettings()">{{
          t("approvalCenterExtra.settings")
        }}</el-button>
        <el-button :icon="Refresh" @click="load">{{
          t("businessLabels.refresh")
        }}</el-button>
      </div>
    </section>

    <ApprovalSettingsDialogs v-if="isSuperAdmin" ref="settings" :approval-count-label="approvalCountLabel" />
    <ApprovalAuditDialog v-if="auditTypes.length" ref="audit" :audit-types="auditTypes"
      :approval-count-label="approvalCountLabel" :progress-label="progressLabel" />
    <ApprovalProgressDialog ref="progressDialog" :approval-label="approvalCountLabel" :progress-label="progressLabel" />

    <div id="student-leave-panel"><StudentLeavePanel v-if="isStudent || isManager" ref="leavePanel" :student="!!isStudent" :manager="isManager" @reviewed="load" /></div>

    <section v-if="isStudent" v-loading="loading" class="application-launcher">
      <button
        class="launch-card exemption"
        type="button"
        @click="application?.openDialog('exemption')"
      >
        <span class="launch-icon"><DocumentChecked /></span>
        <span class="launch-copy">
          <small>{{ t('displayLabels.courseExemption') }}</small>
          <b>{{ t("approvalBatch.requestExemption") }}</b>
          <em>{{
            t(
              "approvalBatch.selectFromCurrentCoursesOrCoursesWithPublishedTimetables",
            )
          }}</em>
        </span>
        <span class="launch-meta"
          >{{
            t("approvalBatch.countCoursesAvailable", {
              count: enrolledCourses.length,
            })
          }}
          <Plus
        /></span>
      </button>
      <button
        class="launch-card deferred"
        type="button"
        @click="application?.openDialog('deferred')"
      >
        <span class="launch-icon"><Clock /></span>
        <span class="launch-copy">
          <small>{{ t('displayLabels.deferredExam') }}</small>
          <b>{{ t("approvalBatch.requestDeferredExam") }}</b>
          <em>{{
            t("approvalBatch.courseAndTeachingClassDetailsAreSubmittedTogether")
          }}</em>
        </span>
        <span class="launch-meta"
          >{{
            t("approvalBatch.countCoursesAvailable", {
              count: enrolledCourses.length,
            })
          }}
          <Plus
        /></span>
      </button>
      <button
        class="launch-card substitution"
        type="button"
        @click="application?.openDialog('substitution')"
      >
        <span class="launch-icon"><Switch /></span>
        <span class="launch-copy">
          <small>{{ t('displayLabels.courseSubstitution') }}</small>
          <b>{{ t("approvalBatch.requestCourseSubstitution2") }}</b>
          <em>{{ t("approvalBatch.currentOrFailedCoursePassedCourse") }}</em>
        </span>
        <span class="launch-meta"
          >{{
            t("approvalBatch.countEligibleSubstitutes", {
              count: application?.passedCount ?? 0,
            })
          }}
          <Plus
        /></span>
      </button>
    </section>

    <section v-if="isTeacher" class="application-launcher teacher-launcher">
      <button
        class="launch-card adjustment"
        type="button"
        @click="
          $router.push({
            path: '/course-adjustments',
            query: { create: '1', from: 'approvals' },
          })
        "
      >
        <span class="launch-icon"><Switch /></span>
        <span class="launch-copy">
          <small>{{ t('displayLabels.courseAdjustment') }}</small>
          <b>{{ t("approvalBatch.requestAClassAdjustment") }}</b>
          <em>{{
            t(
              "approvalBatch.requestReschedulingCancellationMakeupClassesOrSubstitution",
            )
          }}</em>
        </span>
        <span class="launch-meta"
          >{{ t("approvalBatch.fillOutRequest") }} <Plus
        /></span>
      </button>
      <button
        class="launch-card grade-modification"
        type="button"
        @click="application?.openDialog('gradeMod')"
      >
        <span class="launch-icon"><DocumentChecked /></span>
        <span class="launch-copy">
          <small>{{ t('displayLabels.gradeModification') }}</small>
          <b>{{ t("approvalBatch.requestAGradeChange") }}</b>
          <em>{{
            t("approvalBatch.submitTheReasonForTheCorrectionForReview")
          }}</em>
        </span>
        <span class="launch-meta"
          >{{ t("approvalBatch.fillOutRequest") }} <Plus
        /></span>
      </button>
    </section>

    <section v-if="applicationLinks.length" class="application-directory">
      <h3>{{ t('approvalCenter.applicationLinks.title') }}</h3>
      <div class="application-directory-links">
        <el-button v-for="link in applicationLinks" :key="link.path" @click="router.push(link.path)">{{ link.label }}</el-button>
      </div>
    </section>

    <div class="approval-tabs">
      <el-segmented
        v-model="tab"
        :options="[
          ...(isApprover
            ? [
                {
                  label: t('approvalBatch.pendingCount', {
                    count: pendingTotal,
                  }),
                  value: 'pending',
                },
              ]
            : []),
          {
            label: isApprover
              ? t('approvalCenter.reviewed.title')
              : isStudent
              ? t('approvalBatch.myRecordsCount', { count: recordCount })
              : t('approvalBatch.myRecords'),
            value: 'mine',
          },
        ]"
      />
    </div>

    <ApprovalPendingList v-if="isApprover" :active="tab === 'pending'" ref="pendingList"
      v-model:total="pendingTotal" :is-manager="isManager" :progress-types="progressTypes"
      :approval-count-label="approvalCountLabel" :approval-label="approvalLabel" :approval-route="approvalRoute"
      @progress="openProgress" @leave="showLeave" @reviewed="load" />

    <section v-if="tab === 'mine'" v-loading="loading">
      <div v-if="isApprover" class="appr-list">
        <article v-for="item in reviewed" :key="`${item.type}-${item.id}-${item.time}`" class="appr-card">
          <el-tag size="small">{{ item.type === 'StudentLeave' ? t('approvalCenter.studentLeave') : approvalCountLabel(item.type) }}</el-tag>
          <el-tag v-if="item.approved != null" size="small" :type="item.approved ? 'success' : 'danger'">{{ item.approved ? t('approvalCenter.reviewed.approved') : t('approvalCenter.reviewed.returned') }}</el-tag>
          <div class="appr-body">
            <b>{{ item.title }}</b>
            <p v-if="item.comment">{{ item.comment }}</p>
            <small>{{ new Date(item.time).toLocaleString(getDisplayLocale()) }}</small>
          </div>
          <div class="appr-actions">
            <el-button v-if="progressTypes.has(item.type)" size="small" text type="primary" @click="openProgress(item.type, item.id)">{{ t('approvalProgress.title') }}</el-button>
            <el-button v-if="approvalRoute(item.type)" size="small" text type="primary" @click="$router.push({ path: approvalRoute(item.type), query: item.type === 'StudentDiscipline' ? { id: item.id } : {} })">{{ t('approvalBatch.view') }}</el-button>
          </div>
        </article>
        <el-empty v-if="!reviewed.length" :description="t('approvalCenter.reviewed.empty')" />
        <el-pagination v-if="reviewedTotal > pendingPageSize" v-model:current-page="reviewedPage" class="approval-pagination" layout="prev, pager, next" :page-size="pendingPageSize" :total="reviewedTotal" @current-change="() => load()" />
        <small>{{ t('approvalCenter.reviewed.hint') }}</small>
      </div>
      <template v-if="isStudent">
        <div v-if="recordCount" class="record-columns">
          <section class="record-group">
            <header>
              <span class="record-mark exemption"></span
              ><b>{{ t("approvalBatch.exemptionRequests") }}</b
              ><em>{{ myExemptions.length }}</em>
            </header>
            <div class="appr-list">
              <article
                v-for="item in myExemptions"
                :key="item.id"
                class="appr-card compact"
              >
                <el-tag size="small" :type="statusType(item.status)">{{
                  statusText(item.status)
                }}</el-tag>
                <div class="appr-body">
                  <b>{{ item.courseName }}</b>
                  <p>{{ item.reason }}</p>
                  <small v-if="item.reviewComment">{{
                    t("approvalBatch.reviewCommentComment", {
                      comment: item.reviewComment,
                    })
                  }}</small>
                </div>
                <el-button
                  size="small"
                  text
                  type="primary"
                  @click="openProgress('CourseExemption', item.id)"
                  >{{ t("approvalProgress.title") }}</el-button
                >
              </article>
              <p v-if="!myExemptions.length" class="record-empty">
                {{ t("approvalBatch.noExemptionRequestsSubmitted") }}
              </p>
            </div>
          </section>
          <section class="record-group">
            <header>
              <span class="record-mark deferred"></span
              ><b>{{ t("approvalBatch.deferredExamRequests") }}</b
              ><em>{{ myDeferred.length }}</em>
            </header>
            <div class="appr-list">
              <article
                v-for="item in myDeferred"
                :key="item.id"
                class="appr-card compact"
              >
                <el-tag size="small" :type="statusType(item.status)">{{
                  statusText(item.status)
                }}</el-tag>
                <div class="appr-body">
                  <b>{{ item.courseName }}</b>
                  <p>{{ item.reason }}</p>
                  <small v-if="item.reviewComment">{{
                    t("approvalBatch.reviewCommentComment", {
                      comment: item.reviewComment,
                    })
                  }}</small>
                </div>
                <el-button
                  size="small"
                  text
                  type="primary"
                  @click="openProgress('DeferredExam', item.id)"
                  >{{ t("approvalProgress.title") }}</el-button
                >
              </article>
              <p v-if="!myDeferred.length" class="record-empty">
                {{ t("approvalBatch.noDeferredExamRequestsSubmitted") }}
              </p>
            </div>
          </section>
          <section class="record-group substitution-records">
            <header>
              <span class="record-mark substitution"></span
              ><b>{{ t("approvalBatch.courseSubstitutionRequests") }}</b
              ><em>{{ mySubstitutions.length }}</em>
            </header>
            <div class="appr-list">
              <article
                v-for="item in mySubstitutions"
                :key="item.id"
                class="appr-card compact"
              >
                <el-tag size="small" :type="statusType(item.status)">{{
                  statusText(item.status)
                }}</el-tag>
                <div class="appr-body">
                  <b
                    >{{ item.substituteCourseCode }}
                    {{ item.substituteCourseName }} →
                    {{ item.originalCourseCode }}
                    {{ item.originalCourseName }}</b
                  >
                  <p>{{ item.reason }}</p>
                  <small v-if="item.reviewComment">{{
                    t("approvalBatch.reviewCommentComment", {
                      comment: item.reviewComment,
                    })
                  }}</small>
                </div>
                <el-button
                  size="small"
                  text
                  type="primary"
                  @click="openProgress('CourseSubstitution', item.id)"
                  >{{ t("approvalProgress.title") }}</el-button
                >
              </article>
              <p v-if="!mySubstitutions.length" class="record-empty">
                {{ t("approvalBatch.noCourseSubstitutionRequestsSubmitted") }}
              </p>
            </div>
          </section>
        </div>
        <el-empty v-else :description="t('approvalBatch.noRequestsYet')">
          <el-button type="primary" @click="application?.openDialog('exemption')">{{
            t("approvalBatch.submitYourFirstRequest")
          }}</el-button>
        </el-empty>
      </template>
    </section>

    <ApprovalApplicationDialog v-if="isStudent || isTeacher" ref="application" :enrolled-courses="enrolledCourses"
      :my-grades="myGrades" :grade-records="gradeRecords" @submitted="load" />
  </div>
</template>

<style scoped src="./approvals/approvalCards.css"></style>
<style scoped>
.application-directory { margin: 20px 0; }
.application-directory h3 { margin: 0 0 10px; font-size: 16px; }
.application-directory-links { display: flex; flex-wrap: wrap; gap: 8px; }
.application-directory-links :deep(.el-button + .el-button) { margin-left: 0; }
.application-launcher {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 12px;
}

.launch-card {
  position: relative;
  min-height: 132px;
  padding: 20px;
  display: flex;
  align-items: flex-start;
  gap: 14px;
  overflow: hidden;
  text-align: left;
  color: #1e293b;
  background: linear-gradient(145deg, #fff 48%, #f6f8fb);
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
  cursor: pointer;
  transition:
    transform 0.18s ease,
    border-color 0.18s ease,
    box-shadow 0.18s ease;
}

.launch-card::after {
  content: "";
  position: absolute;
  right: -26px;
  bottom: -50px;
  width: 120px;
  height: 120px;
  border: 18px solid rgba(67, 97, 238, 0.05);
  border-radius: 50%;
}

.launch-card:hover {
  transform: translateY(-2px);
  border-color: #aebbd0;
  box-shadow: var(--shadow-card);
}

.substitution .launch-icon {
  color: #087f5b;
  background: #e8f8f1;
}
.adjustment .launch-icon {
  color: #7c3aed;
  background: #f1eafe;
}
.grade-modification .launch-icon {
  color: #0d7490;
  background: #e1f5f8;
}
.teacher-launcher {
  grid-template-columns: repeat(2, minmax(0, 1fr));
}
.launch-copy {
  display: grid;
  gap: 3px;
  min-width: 0;
}
.launch-copy small {
  color: #8791a3;
  font:
    600 9px/1.2 ui-monospace,
    monospace;
  letter-spacing: 0.1em;
}
.launch-copy b {
  margin-top: 3px;
  font-size: 17px;
}
.launch-copy em {
  color: var(--muted);
  font-size: 11px;
  font-style: normal;
  line-height: 1.5;
}
.launch-meta {
  position: absolute;
  left: 76px;
  bottom: 17px;
  display: flex;
  align-items: center;
  gap: 5px;
  color: #506079;
  font-size: 10px;
}
.launch-meta svg {
  width: 12px;
}

.approval-tabs {
  display: flex;
  justify-content: space-between;
  gap: 12px;
}
.record-columns {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px;
  align-items: start;
}
.record-group {
  padding: 16px;
  background: var(--surface-muted);
  border: 1px solid #e5e9f0;
  border-radius: var(--radius-xl);
}
.record-group.substitution-records {
  grid-column: 1 / -1;
}
.record-group > header {
  margin-bottom: 12px;
  display: flex;
  align-items: center;
  gap: 8px;
}
.record-group > header b {
  font-size: 13px;
}
.record-group > header em {
  margin-left: auto;
  min-width: 22px;
  padding: 3px 7px;
  color: var(--muted);
  background: var(--surface);
  border-radius: var(--radius-card);
  font-size: 10px;
  font-style: normal;
  text-align: center;
}
.record-mark {
  width: 8px;
  height: 8px;
  background: #4b6fd8;
  border-radius: 50%;
  box-shadow: 0 0 0 4px #e8edfb;
}
.record-mark.deferred {
  background: #d5841c;
  box-shadow: 0 0 0 4px #fff0d8;
}
.record-mark.substitution {
  background: #13916a;
  box-shadow: 0 0 0 4px #dff5ed;
}
.record-empty {
  margin: 20px 0;
  color: var(--muted);
  font-size: 11px;
  text-align: center;
}

@media (max-width: 860px) {
  .application-launcher {
    grid-template-columns: 1fr;
  }
  .launch-card {
    min-height: 112px;
  }
  .record-columns {
    grid-template-columns: 1fr;
  }
  .record-group.substitution-records {
    grid-column: auto;
  }
}
@media (max-width: 600px) {
  .page-intro {
    align-items: flex-start;
  }
  .approval-tabs {
    align-items: flex-start;
  }
}
</style>
