<script setup lang="ts">
import { getDisplayLocale } from "../i18n";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, reactive, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import {
  Check,
  Clock,
  Close,
  DocumentChecked,
  Plus,
  Refresh,
  Search,
  Switch,
} from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../api/http";
import { downloadApiFile } from "../api/excel";
import { useAuthStore } from "../stores/auth";
import { usePluginStore } from "../stores/plugins";
import StudentLeavePanel from "../components/StudentLeavePanel.vue";
import AttachmentPicker from "../components/AttachmentPicker.vue";
import RecordAttachmentList from "../components/RecordAttachmentList.vue";
import StudentIdentityChangePanel from "../components/StudentIdentityChangePanel.vue";

interface CourseOption {
  teachingTaskId: string;
  courseId: string;
  taskNumber: string;
  courseCode: string;
  courseName: string;
  credits: number;
  academicTermName: string;
  teacherNames: string[];
  hasPublishedSchedule: boolean;
  schedulingMode: "Standard" | "Flexible";
}

interface GradeOption {
  courseId: string;
  courseCode: string;
  courseName: string;
  credits: number;
  totalScore: number | null;
  gradePoint: number | null;
  examStatus: string;
  academicTermName: string;
  taskNumber: string;
  publishedAt: string | null;
}

interface SubstitutionTarget {
  courseId: string;
  courseCode: string;
  courseName: string;
  credits: number;
  source: "assigned" | "failed";
  detail: string;
}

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

const pending = ref<any[]>([]);
const timelinessEnabled = ref(false);
function approvalDeadline(value: string) {
  const deadline = new Date(/(?:Z|[+-]\d\d:\d\d)$/i.test(value) ? value : value + 'Z');
  const label = new Intl.DateTimeFormat(getDisplayLocale(), { timeZone: 'Asia/Shanghai', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(deadline);
  return t(Date.now() >= deadline.getTime() ? 'approvalDeadlineOverdue' : 'approvalDeadlineTarget', { time: label });
}
const leavePanel = ref<InstanceType<typeof StudentLeavePanel> | null>(null);
async function showLeave(id: string) {
  await leavePanel.value?.focusLeave(id);
  document.getElementById('student-leave-panel')?.scrollIntoView({ behavior: 'smooth' });
}
const reviewed = ref<any[]>([]);
const reviewedPage = ref(1);
const reviewedTotal = ref(0);
const pendingPage = ref(1);
const pendingTotal = ref(0);
const pendingPageSize = 20;
const oldestPending = ref<any | null>(null);
const oldestFirst = ref(false);
const selectedPendingType = ref("");
const pendingCounts = ref<Record<string, number>>({});
const storedOverdueHours = Number(
  localStorage.getItem("jiaowu_approval_overdue_hours"),
);
const overdueHours = ref(
  Number.isInteger(storedOverdueHours) &&
    storedOverdueHours >= 1 &&
    storedOverdueHours <= 8760
    ? storedOverdueHours
    : 72,
);
const overdueOnly = ref(false);
const targetApprovalType = computed(() => {
  const value = route.query.type;
  return typeof value === "string" ? value : undefined;
});
const targetApprovalId = computed(() => {
  const value = route.query.id;
  return typeof value === "string" ? value : undefined;
});
const targetSecondaryId = computed(() => typeof route.query.secondaryId === 'string' ? route.query.secondaryId : undefined);
const targetMissing = ref(false);
const loading = ref(false);
const submitting = ref(false);
const tab = ref(isApprover.value ? "pending" : "mine");
const dialog = ref(false);
const dialogType = ref("");
const courseKeyword = ref("");
const originalKeyword = ref("");
const substituteKeyword = ref("");
const rejectDialog = ref(false);
const rejectItem = ref<any>(null);
const rejectComment = ref("");
const approveDialog = ref(false);
const approveTarget = ref<any>(null);
const approveComment = ref("");
const reviewInProgress = ref(false);
const workflowDialog = ref(false);
const archiveSettingsDialog = ref(false);
const applicationWindowsDialog = ref(false);
const applicationWindows = ref<{ type: string; startsAt: Date | null; endsAt: Date | null }[]>([]);
const applicationWindowSaving = ref('');
const auditDialog = ref(false);
const auditDetailDialog = ref(false);
const auditType = ref('CourseExemption');
const auditPage = ref(1);
const auditTotal = ref(0);
const auditRows = ref<any[]>([]);
const auditLoading = ref(false);
const auditDetail = ref<any>(null);
const auditTitle = ref('');
const auditTypes = computed(() => {
  if (isManager.value) return ['CourseExemption', 'DeferredExam', 'CourseSubstitution', 'StudentLeave', 'StudentStatusChange', 'StudentDiscipline', 'DormitoryApplication', 'AssessmentDeclaration', 'AssessmentAppeal', 'GradeModification', 'CourseAdjustment', 'TeacherCourseApplication', 'GradeSheet', 'GradeSubmissionBatch', 'ExperimentGradeSheet', 'GradeAppeal', 'AttendanceAppeal', 'ClassroomReservation', 'CampusRegistration', 'TeachingImprovement', 'GraduationClearance'];
  const types: string[] = [];
  if (auth.user?.roles.includes('DormitoryAdmin')) types.push('DormitoryApplication');
  if (auth.user?.roles.includes('StudentAffairsAdmin')) types.push('StudentDiscipline', 'AssessmentDeclaration', 'AssessmentAppeal');
  return types;
});
const archiveSettings = ref<{ type: string; departmentsText: string }[]>([]);
const archiveSaving = ref("");
const workflowSettings = ref<{ type: string; reviewerRole: string }[]>([]);
const workflowSaving = ref("");
const attachmentSettingsDialog = ref(false);
const attachmentPolicies = ref<{ approvalType: string; allowedExtensions: string; maxFileBytes: number; maxFileCount: number }[]>([]);
const attachmentPolicySaving = ref("");
const attachmentStorage = ref({ provider: 'Local', s3Configured: false });
const attachmentStorageSaving = ref(false);
const attachmentText = (cn: string, en: string) => getDisplayLocale().startsWith("zh") ? cn : en;
const applicationLinks = computed(() => {
  const roles = auth.user?.roles ?? [];
  const has = (...required: string[]) => required.some(role => roles.includes(role));
  const links: { label: string; path: string; plugin?: string; visible: boolean }[] = [
    { label: attachmentText('学籍异动申请', 'Student status change'), path: '/student-status-changes', plugin: 'mingxu.student-services', visible: has('Student', 'Counselor', 'CollegeAdmin', 'AcademicAdmin', 'SuperAdmin') },
    { label: attachmentText('住宿申请', 'Housing application'), path: '/dormitory-hygiene', plugin: 'mingxu.campus-services', visible: has('Student') },
    { label: attachmentText('综合测评材料与申诉', 'Assessment declarations and appeals'), path: '/comprehensive-assessments', plugin: 'mingxu.comprehensive-assessment', visible: has('Student') },
    { label: attachmentText('成绩异议', 'Grade appeal'), path: '/grades', visible: has('Student') },
    { label: attachmentText('考勤申诉', 'Attendance appeal'), path: '/my-attendance', visible: has('Student') },
    { label: attachmentText('校园报名', 'Campus registration'), path: '/campus-registrations', plugin: 'mingxu.campus-services', visible: has('Student') },
    { label: attachmentText('教室借用', 'Classroom reservation'), path: '/classroom-reservations', plugin: 'mingxu.campus-services', visible: roles.length > 0 },
    { label: attachmentText('课程申报', 'Course application'), path: '/teaching-preferences', visible: has('Teacher') },
    { label: attachmentText('学生处分申请', 'Student discipline'), path: '/student-disciplines', visible: has('Counselor', 'CollegeAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'SuperAdmin') },
  ];
  return links.filter(link => link.visible && plugins.isEnabled(link.plugin));
});
const progressDialog = ref(false);
const progressSteps = ref<
  { kind: string; time: string; comment?: string | null }[]
>([]);
const progressType = ref("");
const progressId = ref("");
const courseAttachments = ref<File[]>([]);
const progressIncomplete = ref(false);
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
const gradeRecords = ref<any[]>([]);
const myGrades = ref<GradeOption[]>([]);
const myExemptions = ref<any[]>([]);
const myDeferred = ref<any[]>([]);
const mySubstitutions = ref<any[]>([]);

const form = reactive({
  teachingTaskId: "",
  reason: "",
  originalCourseId: "",
  substituteCourseId: "",
  gradeRecordId: "",
  requestedScore: 0,
});

const dialogTitle = computed(
  () =>
    ({
      exemption: t("approvalBatch.requestCourseExemption"),
      deferred: t("approvalBatch.requestADeferredExam"),
      gradeMod: t("approvalBatch.gradeChangeRequest"),
      substitution: t("approvalBatch.requestCourseSubstitution"),
    })[dialogType.value] ?? t("approvalBatch.newRequest"),
);

const actionableApprovalTypes = [
  "CourseExemption",
  "DeferredExam",
  "CourseSubstitution",
  "CourseAdjustment",
  "GradeModification",
  "StudentStatusChange",
  "TeacherCourseApplication",
  "ClassroomReservation",
  "CampusRegistration",
  "AttendanceAppeal",
];
const isActionable = (item: any) =>
  actionableApprovalTypes.includes(item.type) ||
  (item.type === "AssessmentDeclaration" && item.stage === "counselor") ||
  (item.type === "DormitoryApplication" && item.stage === "counselor");

const selectedCourse = computed(() =>
  enrolledCourses.value.find(
    (course) => course.teachingTaskId === form.teachingTaskId,
  ),
);

const filteredCourses = computed(() => {
  const keyword = courseKeyword.value.trim().toLocaleLowerCase();
  if (!keyword) return enrolledCourses.value;
  return enrolledCourses.value.filter((course) =>
    [
      course.courseCode,
      course.courseName,
      course.taskNumber,
      ...course.teacherNames,
    ].some((value) => value?.toLocaleLowerCase().includes(keyword)),
  );
});

function uniqueGrades(predicate: (grade: GradeOption) => boolean) {
  const result = new Map<string, GradeOption>();
  for (const grade of myGrades.value) {
    if (predicate(grade) && !result.has(grade.courseId))
      result.set(grade.courseId, grade);
  }
  return [...result.values()];
}

const failedGrades = computed(() =>
  uniqueGrades(
    (grade) => grade.totalScore != null && Number(grade.totalScore) < 60,
  ),
);
const passedGrades = computed(() =>
  uniqueGrades(
    (grade) => grade.totalScore != null && Number(grade.totalScore) >= 60,
  ),
);

const substitutionTargets = computed<SubstitutionTarget[]>(() => {
  const result = new Map<string, SubstitutionTarget>();
  for (const course of enrolledCourses.value) {
    result.set(course.courseId, {
      courseId: course.courseId,
      courseCode: course.courseCode,
      courseName: course.courseName,
      credits: course.credits,
      source: "assigned",
      detail: `${course.academicTermName} · ${course.taskNumber}`,
    });
  }
  for (const grade of failedGrades.value) {
    if (!result.has(grade.courseId)) {
      result.set(grade.courseId, {
        courseId: grade.courseId,
        courseCode: grade.courseCode,
        courseName: grade.courseName,
        credits: grade.credits,
        source: "failed",
        detail: `${grade.academicTermName} · ${t("approvalBatch.scorePoints", { score: grade.totalScore })}`,
      });
    }
  }
  return [...result.values()];
});

function matchesCourse(
  item: { courseCode: string; courseName: string },
  keyword: string,
) {
  const normalized = keyword.trim().toLocaleLowerCase();
  return (
    !normalized ||
    item.courseCode.toLocaleLowerCase().includes(normalized) ||
    item.courseName.toLocaleLowerCase().includes(normalized)
  );
}

function selectOriginal(courseId: string) {
  form.originalCourseId = courseId;
  if (form.substituteCourseId === courseId) form.substituteCourseId = "";
}

const filteredOriginalCourses = computed(() =>
  substitutionTargets.value.filter((item) =>
    matchesCourse(item, originalKeyword.value),
  ),
);
const filteredSubstituteCourses = computed(() =>
  passedGrades.value.filter((item) =>
    matchesCourse(item, substituteKeyword.value),
  ),
);

const selectedOriginal = computed(() =>
  substitutionTargets.value.find(
    (item) => item.courseId === form.originalCourseId,
  ),
);
const selectedSubstitute = computed(() =>
  passedGrades.value.find((item) => item.courseId === form.substituteCourseId),
);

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
      const reviewedResponse = await http.get('/approvals/reviewed', { params: { page: reviewedPage.value, pageSize: pendingPageSize } });
      if (sequence !== loadSequence) return;
      reviewed.value = reviewedResponse.data.items;
      reviewedTotal.value = reviewedResponse.data.total;
      if (targetApprovalType.value && targetApprovalId.value) {
        pending.value = [];
        pendingTotal.value = 0;
        pendingCounts.value = {};
        targetMissing.value = false;
        let data;
        try {
          ({ data } = await http.get(
            `/approvals/pending/${encodeURIComponent(targetApprovalType.value)}/${encodeURIComponent(targetApprovalId.value)}`,
            { params: { secondaryId: targetSecondaryId.value } },
          ));
        } catch (error: any) {
          if (sequence !== loadSequence) return;
          if (error?.response?.status !== 404) throw error;
          pending.value = [];
          pendingTotal.value = 0;
          pendingCounts.value = {};
          targetMissing.value = true;
          return;
        }
        if (sequence !== loadSequence) return;
        targetMissing.value = false;
        pending.value = [data];
        timelinessEnabled.value = false;
        pendingTotal.value = 1;
        pendingCounts.value = {};
      } else {
        targetMissing.value = false;
        const { data } = await http.get("/approvals/pending", {
          params: {
            page: pendingPage.value,
            pageSize: pendingPageSize,
            oldestFirst: oldestFirst.value,
            type: selectedPendingType.value || undefined,
            overdueHours: overdueOnly.value ? overdueHours.value : undefined,
          },
        });
        if (sequence !== loadSequence) return;
        pending.value = data.items;
        timelinessEnabled.value = data.timelinessEnabled;
        if (timelinessEnabled.value) oldestFirst.value = true;
        pendingTotal.value = data.total;
        pendingCounts.value = data.counts ?? {};
      }
      oldestPending.value =
        oldestFirst.value && pendingPage.value === 1 && !targetApprovalId.value
          ? (pending.value[0] ?? null)
          : null;
      if (!pending.value.length && pendingPage.value > 1) {
        pendingPage.value--;
        return await load();
      }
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

function openDialog(type: string) {
  dialogType.value = type;
  courseAttachments.value = [];
  courseKeyword.value = "";
  originalKeyword.value = "";
  substituteKeyword.value = "";
  Object.assign(form, {
    teachingTaskId: "",
    reason: "",
    originalCourseId: "",
    substituteCourseId: "",
    gradeRecordId: "",
    requestedScore: 0,
  });
  dialog.value = true;
}

async function submitForm() {
  if (!form.reason.trim()) {
    ElMessage.warning(t("approvalBatch.enterAReasonForTheRequest"));
    return;
  }
  submitting.value = true;
  try {
    if (dialogType.value === "exemption") {
      if (!form.teachingTaskId) {
        ElMessage.warning(t("approvalBatch.selectACourseForExemption"));
        return;
      }
      const body = new FormData(); body.append('teachingTaskId', form.teachingTaskId); body.append('reason', form.reason); courseAttachments.value.forEach(file => body.append('files', file));
      await http.post("/approvals/exemptions-with-attachments", body, { timeout: 120000 });
    } else if (dialogType.value === "deferred") {
      if (!form.teachingTaskId) {
        ElMessage.warning(t("approvalBatch.selectACourseForADeferredExam"));
        return;
      }
      const body = new FormData(); body.append('teachingTaskId', form.teachingTaskId); body.append('reason', form.reason); courseAttachments.value.forEach(file => body.append('files', file));
      await http.post("/approvals/deferred-with-attachments", body, { timeout: 120000 });
    } else if (dialogType.value === "gradeMod") {
      if (!form.gradeRecordId) {
        ElMessage.warning(t("approvalBatch.selectAGradeRecord"));
        return;
      }
      await http.post("/approvals/grade-modifications", {
        gradeRecordId: form.gradeRecordId,
        requestedScore: form.requestedScore,
        reason: form.reason,
      });
    } else if (dialogType.value === "substitution") {
      if (!form.originalCourseId || !form.substituteCourseId) {
        ElMessage.warning(
          t("approvalBatch.selectBothTheOriginalAndSubstituteCourses"),
        );
        return;
      }
      await http.post("/approvals/substitutions", {
        originalCourseId: form.originalCourseId,
        substituteCourseId: form.substituteCourseId,
        reason: form.reason,
      });
    }
    dialog.value = false;
    ElMessage.success(t("approvalBatch.requestSubmitted"));
    await load();
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    submitting.value = false;
  }
}

async function approveItem(item: any) {
  if (reviewInProgress.value) return;
  if (["CourseExemption", "DeferredExam", "CourseSubstitution"].includes(item.type)) {
    approveTarget.value = item;
    approveComment.value = "";
    approveDialog.value = true;
    return;
  }
  await approveWithComment(item, "");
}

async function approveWithComment(item: any, comment: string) {
  if (reviewInProgress.value) return;
  reviewInProgress.value = true;
  try {
    if (await submitReview(item, true, comment)) {
      approveDialog.value = false;
      ElMessage.success(t("approvalBatch.approved"));
      if (targetApprovalId.value)
        await router.replace({ path: "/approvals", query: { tab: "pending" } });
      await load();
    }
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    reviewInProgress.value = false;
  }
}

async function openWorkflowSettings() {
  try {
    workflowSettings.value = (
      await http.get("/approvals/workflow-settings")
    ).data;
    workflowDialog.value = true;
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}

async function openArchiveSettings() {
  try {
    const { data } = await http.get('/approval-archive-settings');
    archiveSettings.value = data.map((item: { type: string; departments: string[] }) => ({ type: item.type, departmentsText: item.departments.join('、') }));
    archiveSettingsDialog.value = true;
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
}

async function loadAudit() {
  auditLoading.value = true;
  try {
    const { data } = await http.get('/approvals/audit', { params: { type: auditType.value, page: auditPage.value, pageSize: 20 } });
    auditRows.value = data.items;
    auditTotal.value = data.total;
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
  finally { auditLoading.value = false; }
}

async function openAudit() {
  auditPage.value = 1;
  if (!auditTypes.value.includes(auditType.value)) auditType.value = auditTypes.value[0] ?? '';
  auditDialog.value = true;
  await loadAudit();
}

async function openAuditDetail(item: any) {
  try {
    const { data } = await http.get(`/approvals/audit/${item.type}/${item.id}`, { params: { secondaryId: item.secondaryId || undefined } });
    auditTitle.value = item.title;
    auditDetail.value = data;
    auditDetailDialog.value = true;
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
}

function auditStatus(value: string) {
  const labels: Record<string, [string, string]> = {
    Draft: ['草稿', 'Draft'], Submitted: ['已提交', 'Submitted'], Pending: ['待处理', 'Pending'],
    PendingReview: ['待审核', 'Pending review'], TeacherSubmitted: ['待学院审核', 'Pending college review'],
    CounselorApproved: ['辅导员已通过', 'Counselor approved'], CollegeApproved: ['学院已通过', 'College approved'],
    Approved: ['已通过', 'Approved'], Rejected: ['已驳回', 'Rejected'], Returned: ['已退回', 'Returned'],
    Published: ['已发布', 'Published'], Cancelled: ['已取消', 'Cancelled'], Withdrawn: ['已撤回', 'Withdrawn'],
    Effective: ['已生效', 'Effective'], Completed: ['已完成', 'Completed'], Waived: ['已豁免', 'Waived'],
    Reviewed: ['已复评', 'Reviewed'], Rework: ['需整改', 'Rework'], InProgress: ['进行中', 'In progress'],
    PendingPayment: ['待缴费', 'Pending payment'], Waitlisted: ['候补', 'Waitlisted'],
    ModificationPending: ['成绩修改审批中', 'Grade modification pending'], Resolved: ['已完成', 'Resolved'],
    ModificationRejected: ['成绩修改已驳回', 'Grade modification rejected'], Lifted: ['已解除', 'Lifted'], Revoked: ['已撤销', 'Revoked'],
    approved: ['通过', 'Approved'], rejected: ['驳回', 'Rejected'], legacyReviewed: ['已审核（历史记录）', 'Reviewed (legacy)'],
    receivingCollegeReview: ['接收学院审核', 'Receiving college review'],
    counselor: ['辅导员', 'Counselor'], college: ['学院', 'College'], final: ['终审', 'Final'],
  };
  const label = labels[value];
  return label ? attachmentText(label[0], label[1]) : value;
}

function auditTime(value: string) {
  const utc = /(?:Z|[+-]\d{2}:\d{2})$/i.test(value) ? value : `${value}Z`;
  return new Date(utc).toLocaleString(getDisplayLocale());
}

async function openApplicationWindows() {
  try {
    const { data } = await http.get('/approval-application-windows');
    applicationWindows.value = data.map((item: { type: string; startsAt: string | null; endsAt: string | null }) => ({
      type: item.type, startsAt: item.startsAt ? new Date(item.startsAt) : null, endsAt: item.endsAt ? new Date(item.endsAt) : null,
    }));
    applicationWindowsDialog.value = true;
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
}

async function saveApplicationWindow(item: any) {
  if (item.startsAt && item.endsAt && item.startsAt >= item.endsAt) {
    ElMessage.error(attachmentText('结束时间必须晚于开始时间。', 'The end must be after the start.'));
    return;
  }
  applicationWindowSaving.value = item.type;
  try {
    await http.put(`/approval-application-windows/${item.type}`, { startsAt: item.startsAt?.toISOString() ?? null, endsAt: item.endsAt?.toISOString() ?? null });
    ElMessage.success(attachmentText('设置已保存', 'Settings saved'));
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
  finally { applicationWindowSaving.value = ''; }
}

async function saveArchiveSettings(item: any) {
  archiveSaving.value = item.type;
  try {
    const departments = (item.departmentsText as string).split(/[、,，\n]/).map(x => x.trim()).filter(Boolean);
    await http.put(`/approval-archive-settings/${item.type}`, { departments });
    item.departmentsText = [...new Set(departments)].join('、');
    ElMessage.success(attachmentText('设置已保存', 'Settings saved'));
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
  finally { archiveSaving.value = ''; }
}

async function openAttachmentSettings() {
  try {
    attachmentPolicies.value = (await http.get('/approval-attachment-policies')).data;
    attachmentStorage.value = (await http.get('/approval-attachment-storage')).data;
    attachmentSettingsDialog.value = true;
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
}

async function saveAttachmentStorage() {
  attachmentStorageSaving.value = true;
  try { await http.put('/approval-attachment-storage', { provider: attachmentStorage.value.provider }); ElMessage.success(attachmentText('设置已保存', 'Settings saved')); }
  catch (e) { ElMessage.error(apiErrorMessage(e)); }
  finally { attachmentStorageSaving.value = false; }
}

async function saveAttachmentPolicy(policy: any) {
  attachmentPolicySaving.value = policy.approvalType;
  try {
    await http.put(`/approval-attachment-policies/${policy.approvalType}`, policy);
    ElMessage.success(attachmentText('设置已保存', 'Settings saved'));
  } catch (e) { ElMessage.error(apiErrorMessage(e)); }
  finally { attachmentPolicySaving.value = ''; }
}

async function openProgress(type: string, id: string) {
  try {
    const { data } = await http.get(`/approvals/progress/${type}/${id}`);
    progressType.value = type;
    progressId.value = id;
    progressSteps.value = data.steps;
    progressIncomplete.value = data.historyIncomplete ?? false;
    progressDialog.value = true;
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  }
}

async function downloadApprovalForm() {
  try {
    await downloadApiFile(`/approvals/forms/${progressType.value}/${progressId.value}.docx`, "approval-form.docx");
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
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

async function saveWorkflowSetting(setting: {
  type: string;
  reviewerRole: string;
}) {
  workflowSaving.value = setting.type;
  try {
    await http.put(`/approvals/workflow-settings/${setting.type}`, {
      reviewerRole: setting.reviewerRole,
    });
    ElMessage.success(t("approvalCenterExtra.settingsSaved"));
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    workflowSaving.value = "";
  }
}

function openReject(item: any) {
  rejectItem.value = item;
  rejectComment.value = "";
  rejectDialog.value = true;
}

async function rejectSubmit() {
  if (!rejectItem.value || reviewInProgress.value) return;
  if (!rejectComment.value.trim()) {
    ElMessage.warning(t("approvalBatch.enterTheReasonForRejection"));
    return;
  }
  reviewInProgress.value = true;
  try {
    if (
      await submitReview(rejectItem.value, false, rejectComment.value.trim())
    ) {
      rejectDialog.value = false;
      ElMessage.success(t("statusChanges.states.Rejected"));
      if (targetApprovalId.value)
        await router.replace({ path: "/approvals", query: { tab: "pending" } });
      await load();
    }
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    reviewInProgress.value = false;
  }
}

async function submitReview(item: any, approved: boolean, comment: string) {
  if (item.type === "StudentStatusChange")
    await http.post(`/student-status-changes/${item.id}/${item.stage === 'receivingCollege' ? 'receiving-college-review' : 'review'}`, {
      approved,
      comment: comment || null,
    });
  else if (item.type === "TeacherCourseApplication")
    await http.post(`/teacher-course-applications/${item.id}/review`, {
      status: approved ? "Approved" : "Rejected",
      reviewComment: comment || null,
    });
  else if (item.type === "ClassroomReservation")
    await http.post(
      `/classroom-reservations/${item.id}/${approved ? "approve" : "reject"}`,
      { comment: comment || null },
    );
  else if (item.type === "CampusRegistration")
    await http.post(`/campus-registrations/applications/${item.id}/review`, {
      approved,
      comment: comment || null,
    });
  else if (item.type === "AttendanceAppeal" && item.secondaryId)
    await http.post(
      `/attendance/appeals/${item.secondaryId}/${item.id}/review`,
      { approve: approved, comment: comment || null },
    );
  else if (item.type === "DormitoryApplication" && item.stage === "counselor")
    await http.post(
      `/dormitory-services/applications/${item.id}/counselor-review`,
      { approved, comment: comment || null },
    );
  else if (item.type === "AssessmentDeclaration" && item.stage === "counselor")
    await http.post(`/comprehensive-assessments/declarations/${item.id}/review`, {
      approved, comment: comment || null,
    });
  else {
    const ep = approvalEndpoint(item.type);
    if (!ep) return false;
    const action = approved
      ? item.type === "GradeModification" && item.stage === "college"
        ? "college-approve"
        : "approve"
      : "reject";
    await http.post(
      `${ep}/${item.id}/${action}`,
      approved && !["CourseExemption", "DeferredExam", "CourseSubstitution"].includes(item.type) ? undefined : { comment },
    );
  }
  return true;
}

function approvalEndpoint(type: string) {
  if (type === "CourseAdjustment") return "/course-adjustments";
  if (type === "GradeModification") return "/approvals/grade-modifications";
  const segment =
    type === "CourseExemption"
      ? "exemptions"
      : type === "DeferredExam"
        ? "deferred"
        : type === "CourseSubstitution"
          ? "substitutions"
          : "";
  return segment ? `/approvals/${segment}` : "";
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
  if (item.type === "StudentLeave") return attachmentText("学生请假", "Student leave");
  if (item.type === "StudentDiscipline") return attachmentText("学生处分", "Student discipline");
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

function selectPendingType(type: string) {
  selectedPendingType.value = type;
  pendingPage.value = 1;
  void load();
}

function updateOverdueHours(value: number | undefined) {
  if (!value || !Number.isInteger(value) || value < 1 || value > 8760) return;
  overdueHours.value = value;
  localStorage.setItem("jiaowu_approval_overdue_hours", String(value));
  if (overdueOnly.value) {
    pendingPage.value = 1;
    void load();
  }
}

function approvalStageLabel(stage: string) {
  if (stage === "receivingCollege") return attachmentText("转入学院审核", "Receiving college review");
  if (stage === "counselor") return t("approvalCenterCounselorStage");
  if (stage === "dormitory") return t("approvalCenterDormitoryStage");
  return stage === "college"
    ? t("approvalCenterExtra.collegeStage")
    : t("approvalCenterExtra.finalStage");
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

function approvalQuery(item: any) {
  if (item.type === 'StudentDiscipline' || item.type === 'DormitoryApplication') return { id: item.id };
  if (item.type === 'ClassroomReservation') return { tab: 'review' };
  if (item.type === 'AssessmentDeclaration') return { tab: 'reviews', id: item.id };
  if (item.type === 'AssessmentAppeal') return { tab: 'appeals', id: item.id };
  if (item.type === 'GradeSheet') return { sheetId: item.id };
  if (item.type === 'GradeSubmissionBatch' && item.secondaryId) return { sheetId: item.secondaryId };
  if (item.type === 'GradeAppeal') return { appealId: item.id };
  return {};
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

function courseScheduleText(course: CourseOption) {
  if (course.schedulingMode === "Flexible")
    return t("approvalBatch.flexibleCourse");
  return course.hasPublishedSchedule
    ? t("approvalBatch.timetablePublished")
    : t("approvalBatch.awaitingTimetablePublication");
}

watch([targetApprovalType, targetApprovalId, targetSecondaryId], () => {
  if (!isApprover.value) return;
  tab.value = 'pending';
  pendingPage.value = 1;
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
        <span class="section-kicker">APPROVAL CENTER</span>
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
        <el-button v-if="isSuperAdmin" @click="openAttachmentSettings">{{ attachmentText('附件规则', 'Attachment rules') }}</el-button>
        <el-button v-if="isSuperAdmin" @click="openArchiveSettings">{{ attachmentText('存档部门', 'Archive departments') }}</el-button>
        <el-button v-if="isSuperAdmin" @click="openApplicationWindows">{{ attachmentText('申请时间', 'Application windows') }}</el-button>
        <el-button v-if="auditTypes.length" @click="openAudit">{{ attachmentText('审批审计', 'Approval audit') }}</el-button>
        <el-button v-if="isSuperAdmin" @click="openWorkflowSettings">{{
          t("approvalCenterExtra.settings")
        }}</el-button>
        <el-button :icon="Refresh" @click="load">{{
          t("businessLabels.refresh")
        }}</el-button>
      </div>
    </section>

    <el-dialog v-model="auditDialog" :title="attachmentText('审批审计', 'Approval audit')" width="min(1000px, 95vw)">
      <p>{{ attachmentText('按审批类型查看权限范围内的全部状态；查看记录可查阅已保存的审核事件。', 'View all statuses within your scope by approval type and inspect recorded decisions.') }}</p>
      <el-select v-model="auditType" @change="auditPage = 1; loadAudit()">
        <el-option v-for="type in auditTypes" :key="type" :value="type" :label="approvalCountLabel(type)" />
      </el-select>
      <el-table v-loading="auditLoading" :data="auditRows">
        <el-table-column prop="title" :label="attachmentText('事项', 'Item')" min-width="220" />
        <el-table-column :label="attachmentText('当前状态', 'Current status')" min-width="150"><template #default="{ row }">{{ auditStatus(row.status) }}</template></el-table-column>
        <el-table-column :label="attachmentText('申请时间', 'Application time')" min-width="180"><template #default="{ row }">{{ auditTime(row.time) }}</template></el-table-column>
        <el-table-column :label="attachmentText('操作', 'Action')" width="90"><template #default="{ row }"><el-button link type="primary" @click="openAuditDetail(row)">{{ attachmentText('查看', 'View') }}</el-button></template></el-table-column>
      </el-table>
      <el-pagination v-if="auditTotal > 20" v-model:current-page="auditPage" layout="prev, pager, next" :page-size="20" :total="auditTotal" @current-change="loadAudit" />
    </el-dialog>
    <el-dialog v-model="auditDetailDialog" :title="auditTitle" width="min(800px, 95vw)">
      <el-alert :closable="false" type="info" show-icon :title="attachmentText('历史记录仅包含系统当时保存的信息；旧记录或被覆盖的历史无法补回。', 'History includes only information saved at the time; older or overwritten history cannot be recovered.')" />
      <p v-if="auditDetail?.description"><strong>{{ attachmentText('当前申请说明：', 'Current application details: ') }}</strong>{{ auditDetail.description }}</p>
      <h4>{{ attachmentText('审核事件', 'Review events') }}</h4>
      <el-table :data="auditDetail?.events ?? []">
        <el-table-column :label="attachmentText('时间', 'Time')" min-width="180"><template #default="{ row }">{{ auditTime(row.time) }}</template></el-table-column>
        <el-table-column :label="attachmentText('处理人', 'Reviewer')" min-width="120"><template #default="{ row }">{{ row.actorName || row.actorId }}</template></el-table-column>
        <el-table-column :label="attachmentText('阶段', 'Stage')" min-width="100"><template #default="{ row }">{{ row.stage ? auditStatus(row.stage) : '—' }}</template></el-table-column>
        <el-table-column :label="attachmentText('结果', 'Decision')" min-width="100"><template #default="{ row }">{{ auditStatus(row.action) }}</template></el-table-column>
        <el-table-column prop="comment" :label="attachmentText('意见', 'Comment')" min-width="180" />
      </el-table>
      <template v-if="auditDetail?.progress">
        <h4>{{ attachmentText('当前记录中的流程信息', 'Workflow information on the current record') }}</h4>
        <p v-if="auditDetail.progress.historyIncomplete">{{ attachmentText('当前记录的流程历史不完整。', 'The workflow history is incomplete.') }}</p>
        <ul><li v-for="(step, index) in auditDetail.progress.steps" :key="index">{{ progressLabel(step.kind) }} · {{ auditTime(step.time) }} <span v-if="step.comment"> · {{ step.comment }}</span></li></ul>
      </template>
    </el-dialog>
    <el-dialog v-model="applicationWindowsDialog" :title="attachmentText('申请时间限制', 'Application windows')" width="min(1000px, 95vw)">
      <p>{{ attachmentText('按事项设置允许提交的时间，留空表示该方向不限制。时间按当前设备时区显示；开始时间包含，结束时间不包含。原有业务时间规则仍然生效。', 'Set submission windows by type. Empty fields have no limit. Times use your device time zone; the start is inclusive and the end is exclusive. Existing business rules still apply.') }}</p>
      <el-table :data="applicationWindows">
        <el-table-column :label="attachmentText('审批业务', 'Approval type')" min-width="150"><template #default="{ row }">{{ approvalCountLabel(row.type) }}</template></el-table-column>
        <el-table-column :label="attachmentText('开始时间', 'Start')" min-width="220"><template #default="{ row }"><el-date-picker v-model="row.startsAt" type="datetime" clearable /></template></el-table-column>
        <el-table-column :label="attachmentText('结束时间', 'End')" min-width="220"><template #default="{ row }"><el-date-picker v-model="row.endsAt" type="datetime" clearable /></template></el-table-column>
        <el-table-column :label="attachmentText('操作', 'Action')" width="90"><template #default="{ row }"><el-button link type="primary" :loading="applicationWindowSaving === row.type" :disabled="!!applicationWindowSaving" @click="saveApplicationWindow(row)">{{ t('businessLabels.save') }}</el-button></template></el-table-column>
      </el-table>
    </el-dialog>
    <el-dialog v-model="archiveSettingsDialog" :title="attachmentText('申请表存档部门', 'Form archive departments')" width="min(800px, 95vw)">
      <p>{{ attachmentText('按审批类型设置存档部门，多个部门请用顿号或逗号分隔。', 'Configure departments by approval type, separated by commas.') }}</p>
      <el-table :data="archiveSettings">
        <el-table-column :label="attachmentText('审批业务', 'Approval type')" min-width="150"><template #default="{ row }">{{ row.type === 'StudentLeave' ? attachmentText('学生请假', 'Student leave') : approvalLabel({ type: row.type }) }}</template></el-table-column>
        <el-table-column :label="attachmentText('存档部门', 'Departments')" min-width="280"><template #default="{ row }"><el-input v-model="row.departmentsText" /></template></el-table-column>
        <el-table-column :label="attachmentText('操作', 'Action')" width="90"><template #default="{ row }"><el-button link type="primary" :loading="archiveSaving === row.type" :disabled="!!archiveSaving" @click="saveArchiveSettings(row)">{{ t('businessLabels.save') }}</el-button></template></el-table-column>
      </el-table>
    </el-dialog>
    <el-dialog v-model="attachmentSettingsDialog" :title="attachmentText('审批附件规则', 'Approval attachment rules')" width="min(960px, 95vw)">
      <div class="workflow-setting-row">
        <strong>{{ attachmentText('新附件存储方式', 'Storage for new attachments') }}</strong>
        <el-select v-model="attachmentStorage.provider">
          <el-option :label="attachmentText('本地存储', 'Local storage')" value="Local" />
          <el-option :label="attachmentText('S3 兼容存储', 'S3-compatible storage')" value="S3" :disabled="!attachmentStorage.s3Configured" />
        </el-select>
        <el-button :loading="attachmentStorageSaving" @click="saveAttachmentStorage">{{ t('businessLabels.save') }}</el-button>
      </div>
      <p>{{ attachmentText('S3 地址和凭据通过服务器配置提供；切换方式后，原附件仍从原存储读取。', 'Configure S3 endpoint and credentials on the server. Existing attachments continue to use their original storage.') }}</p>
      <p>{{ attachmentText('按审批业务配置允许的文件扩展名、单个文件的最大字节数和附件数量。', 'Configure allowed extensions, maximum bytes per file, and number of attachments for each approval type.') }}</p>
      <el-table :data="attachmentPolicies">
        <el-table-column :label="attachmentText('审批业务', 'Approval type')" min-width="160"><template #default="{ row }">{{ approvalLabel({ type: row.approvalType }) }}</template></el-table-column>
        <el-table-column :label="attachmentText('允许的扩展名（逗号分隔）', 'Extensions (comma separated)')" min-width="220"><template #default="{ row }"><el-input v-model="row.allowedExtensions" /></template></el-table-column>
        <el-table-column :label="attachmentText('单文件大小（字节）', 'Maximum bytes')" min-width="180"><template #default="{ row }"><el-input-number v-model="row.maxFileBytes" :min="1" :max="104857600" :controls="false" /></template></el-table-column>
        <el-table-column :label="attachmentText('数量', 'Count')" min-width="140"><template #default="{ row }"><el-input-number v-model="row.maxFileCount" :min="1" :max="20" /></template></el-table-column>
        <el-table-column :label="attachmentText('操作', 'Action')" width="90"><template #default="{ row }"><el-button link type="primary" :loading="attachmentPolicySaving === row.approvalType" :disabled="!!attachmentPolicySaving" @click="saveAttachmentPolicy(row)">{{ t('businessLabels.save') }}</el-button></template></el-table-column>
      </el-table>
    </el-dialog>

    <el-dialog
      v-model="workflowDialog"
      :title="t('approvalCenterExtra.settings')"
      width="min(620px, 95vw)"
    >
      <p>{{ t("approvalCenterExtra.settingsHint") }}</p>
      <div
        v-for="setting in workflowSettings"
        :key="setting.type"
        class="workflow-setting-row"
      >
        <strong>{{ approvalLabel({ type: setting.type }) }}</strong>
        <el-select v-model="setting.reviewerRole">
          <el-option
            value="AnyManager"
            :label="t('approvalCenterExtra.anyManager')"
          />
          <el-option
            value="CollegeAdmin"
            :label="t('approvalCenterExtra.collegeReviewer')"
          />
          <el-option
            value="AcademicAdmin"
            :label="t('approvalCenterExtra.academicReviewer')"
          />
        </el-select>
        <el-button
          type="primary"
          :disabled="!!workflowSaving"
          :loading="workflowSaving === setting.type"
          @click="saveWorkflowSetting(setting)"
          >{{ t("businessLabels.save") }}</el-button
        >
      </div>
    </el-dialog>

    <el-dialog
      v-model="progressDialog"
      :title="`${approvalLabel({ type: progressType })} · ${t('approvalProgress.title')}`"
      width="min(520px, 95vw)"
    >
      <el-alert
        v-if="progressIncomplete"
        :title="t('approvalProgress.incomplete')"
        type="info"
        :closable="false"
        show-icon
      />
      <el-alert
        v-if="progressType === 'TeacherCourseApplication'"
        :title="t('approvalTeacherCurrentCycle')"
        type="info"
        :closable="false"
        show-icon
      />
      <el-alert
        v-if="
          [
            'GradeSheet',
            'GradeSubmissionBatch',
            'ExperimentGradeSheet',
            'AssessmentDeclaration',
          ].includes(progressType)
        "
        :title="t('approvalCurrentCycleOnly')"
        type="info"
        :closable="false"
        show-icon
      />
      <ol class="approval-progress">
        <li v-for="(step, index) in progressSteps" :key="index">
          <strong>{{ progressLabel(step.kind) }}</strong>
          <time>{{
            new Date(step.time).toLocaleString(getDisplayLocale())
          }}</time>
          <p v-if="step.comment">{{ step.comment }}</p>
        </li>
      </ol>
      <RecordAttachmentList v-if="progressDialog && ['CourseExemption', 'DeferredExam', 'AssessmentDeclaration'].includes(progressType)" :key="`${progressType}-${progressId}`" :endpoint="`/approval-attachments/${progressType}/${progressId}`" show-title />
      <template #footer>
        <el-button v-if="['CourseExemption', 'DeferredExam', 'CourseSubstitution', 'StudentStatusChange', 'DormitoryApplication', 'AssessmentDeclaration', 'GradeModification', 'CourseAdjustment', 'TeacherCourseApplication', 'GradeSheet', 'GradeSubmissionBatch', 'ExperimentGradeSheet'].includes(progressType)" @click="downloadApprovalForm">
          {{ attachmentText('下载 Word 申请表', 'Download Word form') }}
        </el-button>
      </template>
    </el-dialog>

    <div id="student-leave-panel"><StudentLeavePanel v-if="isStudent || isManager" ref="leavePanel" :student="!!isStudent" :manager="isManager" @reviewed="load" /></div>

    <section v-if="isStudent" v-loading="loading" class="application-launcher">
      <button
        class="launch-card exemption"
        type="button"
        @click="openDialog('exemption')"
      >
        <span class="launch-icon"><DocumentChecked /></span>
        <span class="launch-copy">
          <small>COURSE EXEMPTION</small>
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
        @click="openDialog('deferred')"
      >
        <span class="launch-icon"><Clock /></span>
        <span class="launch-copy">
          <small>DEFERRED EXAM</small>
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
        @click="openDialog('substitution')"
      >
        <span class="launch-icon"><Switch /></span>
        <span class="launch-copy">
          <small>COURSE SUBSTITUTION</small>
          <b>{{ t("approvalBatch.requestCourseSubstitution2") }}</b>
          <em>{{ t("approvalBatch.currentOrFailedCoursePassedCourse") }}</em>
        </span>
        <span class="launch-meta"
          >{{
            t("approvalBatch.countEligibleSubstitutes", {
              count: passedGrades.length,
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
          <small>COURSE ADJUSTMENT</small>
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
        @click="openDialog('gradeMod')"
      >
        <span class="launch-icon"><DocumentChecked /></span>
        <span class="launch-copy">
          <small>GRADE MODIFICATION</small>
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
      <h3>{{ attachmentText('其他申请事项', 'Other applications') }}</h3>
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
              ? attachmentText('我的已处理', 'Reviewed by me')
              : isStudent
              ? t('approvalBatch.myRecordsCount', { count: recordCount })
              : t('approvalBatch.myRecords'),
            value: 'mine',
          },
        ]"
      />
    </div>

    <section v-if="tab === 'pending'" v-loading="loading" class="appr-list">
      <StudentIdentityChangePanel v-if="isManager && !targetApprovalId" reviewer />
      <el-alert v-if="targetApprovalId && targetApprovalType" :closable="false" :type="targetMissing ? 'warning' : 'info'" show-icon>
        {{ targetMissing ? attachmentText('该事项已处理、不存在或当前账号无权处理。', 'This item is no longer pending, does not exist, or is unavailable to this account.') : attachmentText('正在查看通知指定的待办事项。', 'Showing the item selected from the notification.') }}
        <el-button link type="primary" @click="router.replace({ path: '/approvals', query: { tab: 'pending' } })">{{ attachmentText('查看全部待办', 'Show all pending') }}</el-button>
      </el-alert>
      <div class="approval-monitor">
        <span>{{
          t("approvalCenterExtra.pendingTotal", { count: pendingTotal })
        }}</span>
        <span v-if="oldestPending">{{
          t("approvalCenterExtra.oldest", {
            title: oldestPending.title,
            time: new Date(oldestPending.time).toLocaleString(
              getDisplayLocale(),
            ),
          })
        }}</span>
        <el-switch
          v-model="oldestFirst"
          :disabled="timelinessEnabled || !!targetApprovalId"
          :active-text="t('approvalCenterExtra.oldestFirst')"
          @change="
            pendingPage = 1;
            load();
          "
        />
        <div class="approval-overdue-filter">
          <el-switch
            v-model="overdueOnly"
            :disabled="!!targetApprovalId"
            :active-text="t('approvalOverdue.only')"
            @change="
              pendingPage = 1;
              load();
            "
          />
          <el-input-number
            :model-value="overdueHours"
            :disabled="!!targetApprovalId"
            :min="1"
            :max="8760"
            :step="1"
            :precision="0"
            size="small"
            @change="updateOverdueHours"
          />
          <span>{{ t("approvalOverdue.hours") }}</span>
        </div>
        <small v-if="overdueOnly">{{ t("approvalOverdue.hint") }}</small>
        <div
          v-if="Object.keys(pendingCounts).length"
          class="approval-monitor-counts"
        >
          <el-button
            size="small"
            :type="selectedPendingType ? 'default' : 'primary'"
            @click="selectPendingType('')"
            >{{ t("approvalCenterAllTypes") }}</el-button
          >
          <el-button
            v-for="(count, type) in pendingCounts"
            :key="type"
            size="small"
            :type="selectedPendingType === type ? 'primary' : 'default'"
            @click="selectPendingType(String(type))"
            >{{ approvalCountLabel(String(type)) }} · {{ count }}</el-button
          >
        </div>
      </div>
      <article
        v-for="item in pending"
        :key="`${item.type}-${item.id}-${item.secondaryId ?? ''}`"
        class="appr-card"
      >
        <el-tag
          size="small"
          :type="item.type === 'AttendanceAppeal' ? 'warning' : 'primary'"
          >{{ approvalLabel(item) }}</el-tag
        >
        <div class="appr-body">
          <b>{{ item.title }}</b>
          <p v-if="timelinessEnabled && item.deadlineUtc">{{ approvalDeadline(item.deadlineUtc) }}</p>
          <el-text v-if="timelinessEnabled && item.missingHolidayYears?.length" type="warning" tag="p">{{ t('approvalHolidayMissing', { years: item.missingHolidayYears.join(', ') }) }}</el-text>
          <p>{{ item.desc }}</p>
          <small
            >{{ item.college }} ·
            {{ new Date(item.time).toLocaleString(getDisplayLocale())
            }}<template v-if="item.stage">
              · {{ approvalStageLabel(item.stage) }}</template
            ></small
          >
        </div>
        <div v-if="isActionable(item)" class="appr-actions">
          <el-button
            v-if="progressTypes.has(item.type)"
            size="small"
            text
            type="primary"
            @click="openProgress(item.type, item.id)"
            >{{ t("approvalProgress.title") }}</el-button
          >
          <el-button
            v-if="approvalRoute(item.type)"
            size="small"
            text
            type="primary"
            @click="
              $router.push({
                path: approvalRoute(item.type),
                query: approvalQuery(item),
              })
            "
            >{{ t("approvalBatch.view") }}</el-button
          >
          <el-button
            size="small"
            type="danger"
            plain
            :disabled="reviewInProgress"
            :icon="Close"
            @click="openReject(item)"
            >{{ t("businessLabels.reject") }}</el-button
          >
          <el-button
            size="small"
            type="success"
            :disabled="reviewInProgress"
            :icon="Check"
            @click="approveItem(item)"
            >{{ t("businessLabels.approve") }}</el-button
          >
        </div>
        <div v-else-if="item.type === 'StudentLeave'" class="appr-actions">
          <el-button size="small" text type="primary" @click="showLeave(item.id)">{{ t('approvalBatch.view') }}</el-button>
        </div>
        <div v-else-if="approvalRoute(item.type)" class="appr-actions">
          <el-button
            v-if="progressTypes.has(item.type)"
            size="small"
            text
            type="primary"
            @click="openProgress(item.type, item.id)"
            >{{ t("approvalProgress.title") }}</el-button
          >
          <el-button
            size="small"
            text
            type="primary"
            @click="
              $router.push({
                path: approvalRoute(item.type),
                query: approvalQuery(item),
              })
            "
          >
            {{ t("approvalBatch.view") }}
          </el-button>
        </div>
      </article>
      <el-empty
        v-if="!pending.length"
        :description="t('approvalBatch.noPendingRequests')"
      />
      <el-pagination
        v-if="pendingTotal > pendingPageSize"
        v-model:current-page="pendingPage"
        class="approval-pagination"
        layout="prev, pager, next"
        :page-size="pendingPageSize"
        :total="pendingTotal"
        @current-change="() => load()"
      />
    </section>

    <section v-if="tab === 'mine'" v-loading="loading">
      <div v-if="isApprover" class="appr-list">
        <article v-for="item in reviewed" :key="`${item.type}-${item.id}-${item.time}`" class="appr-card">
          <el-tag size="small">{{ item.type === 'StudentLeave' ? attachmentText('学生请假', 'Student leave') : approvalCountLabel(item.type) }}</el-tag>
          <el-tag v-if="item.approved != null" size="small" :type="item.approved ? 'success' : 'danger'">{{ item.approved ? attachmentText('通过', 'Approved') : attachmentText('退回', 'Returned') }}</el-tag>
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
        <el-empty v-if="!reviewed.length" :description="attachmentText('暂无已处理记录', 'No reviewed records')" />
        <el-pagination v-if="reviewedTotal > pendingPageSize" v-model:current-page="reviewedPage" class="approval-pagination" layout="prev, pager, next" :page-size="pendingPageSize" :total="reviewedTotal" @current-change="() => load()" />
        <small>{{ attachmentText('记录按保存的审核人显示；旧记录未保存审核人的不会显示。', 'Records are shown when the reviewer was saved; older records may be missing.') }}</small>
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
          <el-button type="primary" @click="openDialog('exemption')">{{
            t("approvalBatch.submitYourFirstRequest")
          }}</el-button>
        </el-empty>
      </template>
    </section>

    <el-dialog
      v-model="dialog"
      :title="dialogTitle"
      width="min(780px, calc(100vw - 24px))"
      class="application-dialog"
      destroy-on-close
    >
      <el-form label-position="top">
        <template
          v-if="dialogType === 'exemption' || dialogType === 'deferred'"
        >
          <div class="dialog-lead">
            <span :class="['dialog-lead-icon', dialogType]">
              <DocumentChecked v-if="dialogType === 'exemption'" />
              <Clock v-else />
            </span>
            <div>
              <b>{{
                dialogType === "exemption"
                  ? t("approvalBatch.selectATeachingClassForExemption")
                  : t("approvalBatch.selectATeachingClassForADeferredExam")
              }}</b>
              <p>
                {{
                  t(
                    "approvalBatch.theListIncludesCurrentTermCoursesAndUnarchivedAssignedOrEnrolledCoursesWithPublishedTimetables",
                  )
                }}
              </p>
            </div>
          </div>
          <el-form-item :label="t('businessLabels.course')" required>
            <el-input
              v-model="courseKeyword"
              :prefix-icon="Search"
              clearable
              :placeholder="
                t(
                  'approvalBatch.searchByCourseNameCodeTeachingClassNumberOrTeacher',
                )
              "
            />
            <div v-if="filteredCourses.length" class="course-picker">
              <button
                v-for="course in filteredCourses"
                :key="course.teachingTaskId"
                type="button"
                :class="[
                  'course-choice',
                  { selected: form.teachingTaskId === course.teachingTaskId },
                ]"
                @click="form.teachingTaskId = course.teachingTaskId"
              >
                <span class="course-code">{{ course.courseCode }}</span>
                <span class="course-main">
                  <b>{{ course.courseName }}</b>
                  <small
                    >{{ course.taskNumber }} ·
                    {{ course.academicTermName }}</small
                  >
                  <em>{{
                    t("approvalBatch.teacherCreditsCredits", {
                      teacher: course.teacherNames.length
                        ? course.teacherNames.join(
                            t("academicPlanning.separator"),
                          )
                        : t("approvalBatch.teacherToBeAssigned"),
                      credits: course.credits,
                    })
                  }}</em>
                </span>
                <span
                  :class="[
                    'schedule-state',
                    {
                      ready:
                        course.hasPublishedSchedule ||
                        course.schedulingMode === 'Flexible',
                    },
                  ]"
                >
                  {{ courseScheduleText(course) }}
                </span>
                <span class="choice-check"><Check /></span>
              </button>
            </div>
            <el-empty
              v-else
              :description="
                enrolledCourses.length
                  ? t('approvalBatch.noMatchingCourses')
                  : t('approvalBatch.noEligibleCourses')
              "
              :image-size="76"
            >
              <p v-if="!enrolledCourses.length" class="empty-explanation">
                {{
                  t(
                    "approvalBatch.coursesMustBePublishedTeachingTasksAssignedToYourAdministrativeClassOrSelectedByYouCurrentTermCoursesAndCoursesWithPublishedTimetablesAreShown",
                  )
                }}
              </p>
            </el-empty>
          </el-form-item>
        </template>

        <template v-if="dialogType === 'substitution'">
          <el-alert
            :title="t('approvalBatch.bothSubstitutionConditionsMustBeMet')"
            :description="
              t(
                'approvalBatch.theOriginalCourseMustBeACurrentOrScheduledCourseYouTakeOrOneYouFailedTheSubstituteMustHaveAPublishedScoreOfAtLeast60',
              )
            "
            type="info"
            :closable="false"
            show-icon
          />
          <div class="substitution-flow">
            <section class="substitution-column">
              <header>
                <span>1</span>
                <div>
                  <b>{{ t("approvalBatch.originalCourse") }}</b
                  ><small>{{
                    t("approvalBatch.currentCoursesPreviouslyFailed")
                  }}</small>
                </div>
              </header>
              <el-input
                v-model="originalKeyword"
                :prefix-icon="Search"
                clearable
                :placeholder="t('approvalBatch.searchCourses')"
              />
              <div
                v-if="filteredOriginalCourses.length"
                class="mini-course-list"
              >
                <button
                  v-for="course in filteredOriginalCourses"
                  :key="course.courseId"
                  type="button"
                  :class="{
                    selected: form.originalCourseId === course.courseId,
                  }"
                  @click="selectOriginal(course.courseId)"
                >
                  <span
                    ><b>{{ course.courseCode }} · {{ course.courseName }}</b
                    ><small
                      >{{ course.detail }} ·
                      {{
                        t("approvalBatch.countCredits", {
                          count: course.credits,
                        })
                      }}</small
                    ></span
                  >
                  <el-tag
                    size="small"
                    :type="course.source === 'assigned' ? 'primary' : 'danger'"
                  >
                    {{
                      course.source === "assigned"
                        ? t("approvalBatch.enrolled")
                        : t("approvalBatch.failed")
                    }}
                  </el-tag>
                </button>
              </div>
              <el-empty
                v-else
                :image-size="62"
                :description="t('approvalBatch.noEligibleOriginalCourses')"
              />
            </section>
            <div class="flow-arrow">→</div>
            <section class="substitution-column">
              <header>
                <span>2</span>
                <div>
                  <b>{{ t("equivalency.substitute") }}</b
                  ><small>{{ t("approvalBatch.publishedPassingGrade") }}</small>
                </div>
              </header>
              <el-input
                v-model="substituteKeyword"
                :prefix-icon="Search"
                clearable
                :placeholder="t('approvalBatch.searchCourses')"
              />
              <div
                v-if="filteredSubstituteCourses.length"
                class="mini-course-list"
              >
                <button
                  v-for="course in filteredSubstituteCourses"
                  :key="course.courseId"
                  type="button"
                  :disabled="course.courseId === form.originalCourseId"
                  :class="{
                    selected: form.substituteCourseId === course.courseId,
                  }"
                  @click="form.substituteCourseId = course.courseId"
                >
                  <span
                    ><b>{{ course.courseCode }} · {{ course.courseName }}</b
                    ><small
                      >{{ course.academicTermName }} ·
                      {{
                        t("approvalBatch.countCredits", {
                          count: course.credits,
                        })
                      }}</small
                    ></span
                  >
                  <strong
                    >{{ course.totalScore
                    }}<small>{{ t("approvalBatch.points") }}</small></strong
                  >
                </button>
              </div>
              <el-empty
                v-else
                :image-size="62"
                :description="t('approvalBatch.noPassedCourses')"
              >
                <p class="empty-explanation">
                  {{
                    t(
                      "approvalBatch.scheduledCoursesWithoutPublishedGradesCannotBeUsedAsSubstitutes",
                    )
                  }}
                </p>
              </el-empty>
            </section>
          </div>
        </template>

        <template v-if="dialogType === 'gradeMod'">
          <el-form-item :label="t('approvalBatch.gradeRecord')" required>
            <el-select
              v-model="form.gradeRecordId"
              filterable
              :placeholder="t('approvalBatch.selectAPublishedGrade')"
            >
              <el-option
                v-for="record in gradeRecords"
                :key="record.id"
                :label="`${record.studentName}(${record.studentNumber}) — ${record.courseName} — ${t('approvalBatch.scorePoints', { score: record.totalScore })}`"
                :value="record.id"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('approvalBatch.changeTo')" required>
            <el-input-number
              v-model="form.requestedScore"
              :min="0"
              :max="100"
            />
          </el-form-item>
        </template>

        <el-form-item
          class="reason-field"
          :label="t('approvalBatch.reasonForRequest')"
          required
        >
          <el-input
            v-model="form.reason"
            type="textarea"
            :rows="4"
            maxlength="500"
            show-word-limit
            :placeholder="
              dialogType === 'deferred'
                ? t('approvalBatch.explainWhyYouCannotAttendTheExamOnTime')
                : dialogType === 'substitution'
                  ? t(
                      'approvalBatch.explainHowTheCoursesCorrespondInContentCreditsOrDegreeRequirements',
                    )
                  : t(
                      'approvalBatch.explainTheBasisAndCircumstancesOfYourRequest',
                    )
            "
          />
        </el-form-item>
        <el-form-item v-if="dialog && (dialogType === 'exemption' || dialogType === 'deferred')" :label="attachmentText('附件', 'Attachments')">
          <AttachmentPicker :key="dialogType" :policy-endpoint="`/approval-attachments/policy/${dialogType === 'exemption' ? 'CourseExemption' : 'DeferredExam'}`" @change="courseAttachments = $event" />
        </el-form-item>
      </el-form>
      <template #footer>
        <div class="dialog-footer">
          <span v-if="selectedCourse"
            >{{ selectedCourse.courseCode }} ·
            {{ selectedCourse.courseName }}</span
          >
          <span v-else-if="selectedOriginal || selectedSubstitute">
            {{
              selectedSubstitute?.courseName ??
              t("approvalBatch.selectASubstituteCourse")
            }}
            →
            {{
              selectedOriginal?.courseName ??
              t("approvalBatch.selectTheOriginalCourse")
            }}
          </span>
          <el-button @click="dialog = false">{{
            t("businessLabels.cancel")
          }}</el-button>
          <el-button type="primary" :loading="submitting" @click="submitForm">{{
            t("statusChanges.submit")
          }}</el-button>
        </div>
      </template>
    </el-dialog>

    <el-dialog v-model="approveDialog" :title="attachmentText('审核通过', 'Approve')" width="min(480px, 95vw)">
      <el-input v-model="approveComment" type="textarea" :rows="4" maxlength="500" show-word-limit
        :placeholder="attachmentText('审核意见（选填）', 'Review comment (optional)')" />
      <template #footer>
        <el-button @click="approveDialog = false">{{ t('businessLabels.cancel') }}</el-button>
        <el-button type="primary" :loading="reviewInProgress" @click="approveTarget && approveWithComment(approveTarget, approveComment.trim())">{{ t('businessLabels.approve') }}</el-button>
      </template>
    </el-dialog>
    <el-dialog
      v-model="rejectDialog"
      :title="t('statusChanges.rejectTitle')"
      width="min(460px, calc(100vw - 24px))"
    >
      <el-input
        v-model="rejectComment"
        type="textarea"
        :rows="3"
        :maxlength="rejectItem?.type === 'AttendanceAppeal' ? 300 : 500"
        show-word-limit
        :placeholder="t('approvalBatch.enterTheReasonForRejection')"
      />
      <template #footer>
        <el-button @click="rejectDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button
          type="danger"
          :loading="reviewInProgress"
          @click="rejectSubmit"
          >{{ t("statusChanges.confirmReject") }}</el-button
        >
      </template>
    </el-dialog>
  </div>
</template>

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

.launch-icon,
.dialog-lead-icon {
  width: 42px;
  height: 42px;
  flex: 0 0 auto;
  display: grid;
  place-items: center;
  color: #3556b5;
  background: #edf2ff;
  border-radius: var(--radius-xl);
}

.launch-icon svg,
.dialog-lead-icon svg {
  width: 21px;
}
.deferred .launch-icon,
.dialog-lead-icon.deferred {
  color: #a85d00;
  background: #fff3dc;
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
.appr-list {
  display: grid;
  gap: 8px;
}
.approval-monitor {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 12px 20px;
  padding: 12px 16px;
  color: #475467;
  background: #f3f6fb;
  border-radius: var(--radius-card);
  font-size: 13px;
}
.approval-monitor .el-switch {
  margin-left: auto;
}
.approval-monitor-counts {
  display: flex;
  flex-basis: 100%;
  flex-wrap: wrap;
  gap: 6px;
}
.approval-overdue-filter {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
}
.approval-progress {
  display: grid;
  gap: 18px;
  padding-left: 24px;
}
.approval-progress li {
  padding-left: 4px;
}
.approval-progress time {
  display: block;
  margin-top: 4px;
  color: var(--muted);
  font-size: 12px;
}
.approval-progress p {
  margin: 6px 0 0;
  white-space: pre-wrap;
}
.workflow-setting-row {
  display: grid;
  grid-template-columns: 1fr 1.5fr auto;
  gap: 12px;
  align-items: center;
  margin: 12px 0;
}
.appr-card {
  display: flex;
  align-items: center;
  gap: 14px;
  padding: 14px 18px;
  background: var(--surface);
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
}
.appr-card.compact {
  align-items: flex-start;
  padding: 13px;
}
.appr-body {
  flex: 1;
  min-width: 0;
}
.appr-body b {
  display: block;
  margin-bottom: 4px;
  font-size: 13px;
}
.appr-body p {
  margin: 0 0 4px;
  color:var(--muted);
  font-size: 12px;
  line-height: 1.55;
}
.appr-body small {
  color: var(--muted);
  font-size: 10px;
}
.appr-actions {
  display: flex;
  flex-wrap: wrap;
  flex-shrink: 0;
  gap: 6px;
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

.dialog-lead {
  margin-bottom: 18px;
  padding: 14px;
  display: flex;
  align-items: center;
  gap: 12px;
  background: var(--surface-muted);
  border: 1px solid #e6eaf1;
  border-radius: var(--radius-card);
}
.dialog-lead b {
  display: block;
  margin-bottom: 3px;
  font-size: 13px;
}
.dialog-lead p {
  margin: 0;
  color: var(--muted);
  font-size: 11px;
}
.course-picker {
  width: 100%;
  max-height: 330px;
  margin-top: 10px;
  display: grid;
  gap: 8px;
  overflow: auto;
}
.course-choice {
  width: 100%;
  padding: 13px;
  display: grid;
  grid-template-columns: 68px minmax(0, 1fr) auto 20px;
  align-items: center;
  gap: 12px;
  text-align: left;
  background: var(--surface);
  border: 1px solid #e1e6ee;
  border-radius: var(--radius-card);
  cursor: pointer;
  transition:
    border-color 0.15s,
    background 0.15s;
}
.course-choice:hover {
  border-color: #9aabd4;
}
.course-choice.selected {
  background: #f4f7ff;
  border-color: #4b6fd8;
  box-shadow: inset 3px 0 #4b6fd8;
}
.course-code {
  color: #3651a3;
  font:
    700 11px/1.3 ui-monospace,
    monospace;
}
.course-main {
  display: grid;
  min-width: 0;
  gap: 3px;
}
.course-main b {
  color: #1e293b;
  font-size: 13px;
}
.course-main small,
.course-main em {
  overflow: hidden;
  color: var(--text-subtle);
  font-size: 10px;
  font-style: normal;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.schedule-state {
  padding: 4px 7px;
  color: #8a6116;
  background: #fff4d9;
  border-radius: var(--radius-sm);
  font-size: 9px;
}
.schedule-state.ready {
  color: #006b50;
  background: #e5f7ef;
}
.choice-check {
  display: grid;
  place-items: center;
  width: 18px;
  height: 18px;
  color: transparent;
  border: 1px solid #cfd5df;
  border-radius: 50%;
}
.choice-check svg {
  width: 11px;
}
.course-choice.selected .choice-check {
  color: #fff;
  background: #4b6fd8;
  border-color: #4b6fd8;
}
.empty-explanation {
  max-width: 450px;
  margin: -10px auto 0;
  color: var(--muted);
  font-size: 10px;
  line-height: 1.6;
}

.substitution-flow {
  margin-top: 16px;
  display: grid;
  grid-template-columns: minmax(0, 1fr) 24px minmax(0, 1fr);
  align-items: stretch;
  gap: 10px;
}
.substitution-column {
  min-width: 0;
  padding: 14px;
  background: var(--surface-muted);
  border: 1px solid #e5e9f0;
  border-radius: var(--radius-xl);
}
.substitution-column > header {
  margin-bottom: 12px;
  display: flex;
  align-items: center;
  gap: 9px;
}
.substitution-column > header > span {
  width: 25px;
  height: 25px;
  display: grid;
  place-items: center;
  color: #fff;
  background: #405fb7;
  border-radius: var(--radius-control);
  font:
    700 11px/1 ui-monospace,
    monospace;
}
.substitution-column > header div {
  display: grid;
  gap: 2px;
}
.substitution-column > header b {
  font-size: 12px;
}
.substitution-column > header small {
  color: var(--muted);
  font-size: 9px;
}
.flow-arrow {
  display: grid;
  place-items: center;
  color: #7d8fbf;
  font-size: 18px;
}
.mini-course-list {
  max-height: 255px;
  margin-top: 9px;
  display: grid;
  align-content: start;
  gap: 6px;
  overflow: auto;
}
.mini-course-list button {
  padding: 10px;
  display: flex;
  align-items: center;
  gap: 8px;
  text-align: left;
  background: var(--surface);
  border: 1px solid #e2e7ee;
  border-radius: var(--radius-control);
  cursor: pointer;
}
.mini-course-list button:hover {
  border-color: var(--selection-border);
}
.mini-course-list button.selected {
  color: var(--indigo);
  background: var(--selection-surface);
  border-color: var(--selection-border);
  box-shadow: inset 3px 0 var(--selection-border);
}
.mini-course-list button:disabled {
  color: var(--muted);
  background: var(--surface-muted);
  border-color: var(--line);
  cursor: not-allowed;
}
.mini-course-list button:disabled > strong { color: var(--muted); }
.mini-course-list button > span {
  min-width: 0;
  display: grid;
  flex: 1;
  gap: 3px;
}
.mini-course-list button b {
  overflow: hidden;
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.mini-course-list button span small {
  color: var(--text-subtle);
  font-size: 9px;
}
.mini-course-list button > strong {
  color: #087f5b;
  font-size: 16px;
}
.mini-course-list button > strong small {
  margin-left: 1px;
  font-size: 8px;
  font-weight: 500;
}
.reason-field {
  margin-top: 18px;
}
.dialog-footer {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 8px;
}
.dialog-footer > span {
  margin-right: auto;
  overflow: hidden;
  color: var(--muted);
  font-size: 10px;
  text-overflow: ellipsis;
  white-space: nowrap;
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
  .substitution-flow {
    grid-template-columns: 1fr;
  }
  .flow-arrow {
    transform: rotate(90deg);
  }
}

@media (max-width: 600px) {
  .page-intro {
    align-items: flex-start;
  }
  .approval-tabs {
    align-items: flex-start;
  }
  .course-choice {
    grid-template-columns: 58px minmax(0, 1fr) 18px;
  }
  .schedule-state {
    grid-column: 2;
    justify-self: start;
  }
  .appr-card {
    align-items: flex-start;
    flex-wrap: wrap;
  }
  .appr-actions {
    width: 100%;
    justify-content: flex-end;
  }
}
</style>
