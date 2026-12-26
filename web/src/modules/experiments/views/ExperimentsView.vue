<script setup lang="ts">
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, reactive, ref } from "vue";
import { Calendar, Check, Plus, Refresh, User } from "@element-plus/icons-vue";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { useAuthStore } from "../../../stores/auth";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from "../../../utils/academicTerms";
import BatchRenameDialog from "../components/BatchRenameDialog.vue";
import BatchSessionDialog from "../components/BatchSessionDialog.vue";
import SessionParticipants from "../components/SessionParticipants.vue";
import ProjectDialog from "../components/ProjectDialog.vue";
import type { LabProject } from "../types/projects";
import type { SessionTime } from "../types/sessions";
import { useProjectActions } from "../composables/useProjectActions";

const renameDialog = ref<InstanceType<typeof BatchRenameDialog>>();
const batchSessions = ref<InstanceType<typeof BatchSessionDialog>>();
const roster = ref<InstanceType<typeof SessionParticipants>>();
const projectEditor = ref<InstanceType<typeof ProjectDialog>>();

const auth = useAuthStore();
const isStudent = computed(() => auth.user?.roles.includes("Student") ?? false);
const loading = ref(false);
const terms = ref<any[]>([]);
const termId = ref("");
const projects = ref<any[]>([]);
const total = ref(0);
const page = ref(1);
const pageSize = ref(20);
const selectedProjectIds = ref<string[]>([]);
const options = reactive({
  tasks: [] as any[],
  colleges: [] as any[],
  scheduleEntries: [] as any[],
  classrooms: [] as any[],
  teachers: [] as any[],
  periods: [] as any[],
  taskTotal: 0,
  tasksTruncated: false,
  scheduleEntryTotal: 0,
  scheduleEntriesTruncated: false,
});
const modeFilter = ref("");
const statusFilter = ref("");
const offeringCollegeId = ref("");
const courseKeyword = ref("");
const classKeyword = ref("");
const teacherKeyword = ref("");
const taskKeyword = ref("");

const sessionDialog = ref(false);
const selectedProject = ref<any>(null);
const sessionForm = reactive({
  classroomId: "",
  sessionDate: "",
  startPeriod: undefined as number | undefined,
  periodCount: 2,
  capacity: 30,
  notes: "",
  instructorTeacherIds: [] as string[],
});

const projectGroups = computed(() => {
  const groups = new Map<string, any>();
  projects.value.forEach((project) => {
    const classKey = [...(project.classNames ?? [])].sort().join("|");
    const key = `${project.academicTermId}-${project.courseCode}-${classKey}`;
    const group = groups.get(key) ?? {
      key,
      termName: project.termName,
      courseCode: project.courseCode,
      courseName: project.courseName,
      classNames: project.classNames,
      teacherNames: project.teacherNames,
      taskNumbers: [],
      projects: [],
    };
    if (!group.taskNumbers.includes(project.taskNumber))
      group.taskNumbers.push(project.taskNumber);
    group.projects.push(project);
    groups.set(key, group);
  });
  return [...groups.values()];
});
const draftSelectedProjectIds = computed(() =>
  selectedProjectIds.value.filter((id) =>
    projects.value.some(
      (project) => project.id === id && project.status === "Draft",
    ),
  ),
);
const allPageDraftSelected = computed(() => {
  const ids = projects.value
    .filter((project) => project.status === "Draft")
    .map((project) => project.id);
  return (
    ids.length > 0 && ids.every((id) => selectedProjectIds.value.includes(id))
  );
});
const activePeriods = computed(() =>
  options.periods.filter(
    (period) =>
      !selectedProject.value ||
      period.academicTermId === selectedProject.value.academicTermId,
  ),
);
const experimentClassrooms = computed(() => options.classrooms);

const modeMeta = computed<Record<string, { label: string; note: string }>>(
  () => ({
    Centralized: {
      label: t("experimentsScript.scheduled2"),
      note: t("experimentsScript.attendAsScheduledNoStudentBookingRequired"),
    },
    SelfScheduled: {
      label: t("experimentsScript.selfBooked"),
      note: t(
        "experimentsScript.studentsBookAnOpenSessionForTheRequiredProject",
      ),
    },
  }),
);

const statusLabels = computed<Record<string, string>>(() => ({
  Draft: t("experimentsScript.draft"),
  Published: t("experimentsScript.inProgress"),
  Closed: t("experimentsScript.closed"),
}));

function runProjectAction(id: string, action?: (project: LabProject) => void) {
  const project = batchProject(id);
  if (project) action?.(project);
}

function batchProject(projectId: string): LabProject | undefined {
  return projects.value.find((project) => project.id === projectId);
}

function openSession(project: any) {
  selectedProject.value = project;
  const firstPeriod = options.periods.find(
    (item) => item.academicTermId === project.academicTermId,
  );
  Object.assign(sessionForm, {
    classroomId: "",
    sessionDate: project.startDate,
    startPeriod: firstPeriod?.periodNumber,
    periodCount: 2,
    capacity: 30,
    notes: "",
    instructorTeacherIds: [],
  });
  sessionDialog.value = true;
}

async function saveSession() {
  if (
    !selectedProject.value ||
    !sessionForm.classroomId ||
    !sessionForm.sessionDate ||
    !sessionForm.startPeriod ||
    !sessionForm.instructorTeacherIds.length
  ) {
    ElMessage.warning(
      t("experimentsScript.selectTheLabDatePeriodsLaboratoryAndInstructor"),
    );
    return;
  }
  try {
    await http.post(
      `/experiments/${selectedProject.value.id}/sessions`,
      sessionForm,
    );
    sessionDialog.value = false;
    ElMessage.success(t("experimentsScript.labSessionScheduled"));
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

const { publishProject, closeProject, deleteProject, publishSelectedProjects, deleteSelectedProjects } =
  useProjectActions(draftSelectedProjectIds, selectedProjectIds, load);
function instructorsForProject(projectId: string) {
  return options.teachers.filter(
    (teacher) =>
      teacher.teachingTaskId === projectId ||
      teacher.teachingTaskId === batchProject(projectId)?.teachingTaskId,
  );
}

function instructorsForSelectedProject() {
  return selectedProject.value
    ? instructorsForProject(selectedProject.value.id)
    : [];
}

function togglePageDraftSelection(value: unknown) {
  const ids = projects.value
    .filter((project) => project.status === "Draft")
    .map((project) => project.id);
  selectedProjectIds.value = Boolean(value)
    ? [...new Set([...selectedProjectIds.value, ...ids])]
    : selectedProjectIds.value.filter((id) => !ids.includes(id));
}

function toggleProjectSelection(projectId: string, value: unknown) {
  selectedProjectIds.value = Boolean(value)
    ? [...new Set([...selectedProjectIds.value, projectId])]
    : selectedProjectIds.value.filter((id) => id !== projectId);
}

async function cancelSession(project: any, session: any) {
  try {
    await ElMessageBox.confirm(
      project.status === "Draft"
        ? t("experimentsScript.thisUnpublishedSessionWillBeDeleted")
        : t(
            "experimentsScript.thisSessionAndExistingBookingsWillBeCancelledAndStudentsNotified",
          ),
      t("experimentsScript.sessionTitle", {
        action:
          project.status === "Draft"
            ? t("experimentsScript.delete")
            : t("experimentsScript.cancel"),
        time: formatSessionTime(session),
      }),
      {
        confirmButtonText: t("experimentsScript.confirm"),
        cancelButtonText: t("experimentsScript.back"),
        type: "warning",
      },
    );
    await http.delete(`/experiments/sessions/${session.id}`);
    ElMessage.success(
      project.status === "Draft"
        ? t("experimentsScript.sessionDeleted")
        : t("experimentsScript.sessionCancelled"),
    );
    await load();
  } catch (error: any) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  }
}

async function book(project: any, session: any) {
  try {
    await ElMessageBox.confirm(
      `${formatSessionTime(session)} · ${session.campusName} ${session.buildingName} ${session.classroomName}`,
      t("experimentsScript.bookTitle", { name: project.name }),
      {
        confirmButtonText: t("experimentsScript.confirmBooking"),
        cancelButtonText: t("experimentsScript.notNow2"),
        type: "info",
      },
    );
    await http.post(`/experiments/sessions/${session.id}/book`);
    ElMessage.success(t("experimentsScript.labSessionBooked"));
    await load();
  } catch (error: any) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  }
}

async function cancelBooking(project: any) {
  if (!project.myBooking) return;
  try {
    await ElMessageBox.confirm(
      t(
        "experimentsScript.theSeatWillBeReleasedImmediatelyYouCanChooseAnotherSessionForThisProject",
      ),
      t("experimentsScript.cancelTitle", { name: project.name }),
      {
        confirmButtonText: t("experimentsScript.cancelBooking"),
        cancelButtonText: t("experimentsScript.keepBooking"),
        type: "warning",
      },
    );
    await http.delete(`/experiments/bookings/${project.myBooking.id}`);
    ElMessage.success(t("experimentsScript.bookingCancelled"));
    await load();
  } catch (error: any) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  }
}

function formatSessionTime(session: SessionTime) {
  return t("experimentsScript.sessionTime", {
    date: session.sessionDate,
    start: session.startPeriod,
    end: session.startPeriod + session.periodCount - 1,
  });
}

function selectedSession(project: any) {
  return project.sessions.find(
    (session: any) => session.id === project.myBooking?.experimentSessionId,
  );
}

function sessionTagType(session: any) {
  const remaining = session.capacity - session.reservedCount;
  if (remaining <= 0) return "danger";
  if (remaining <= Math.max(2, Math.floor(session.capacity * 0.2)))
    return "warning";
  return "success";
}

async function loadOptions() {
  if (isStudent.value) return;
  try {
    const { data } = await http.get("/experiments/options", {
      params: {
        academicTermId: termId.value || undefined,
        offeringCollegeId: offeringCollegeId.value || undefined,
        courseKeyword: courseKeyword.value.trim() || undefined,
      },
    });
    options.tasks = data.tasks;
    options.taskTotal = data.taskTotal;
    options.tasksTruncated = data.tasksTruncated;
    options.colleges = data.colleges;
    options.scheduleEntries = data.scheduleEntries;
    options.scheduleEntryTotal = data.scheduleEntryTotal;
    options.scheduleEntriesTruncated = data.scheduleEntriesTruncated;
    options.classrooms = data.classrooms;
    options.teachers = data.teachers;
    options.periods = data.periods;
  } catch (error) {
    options.tasks = [];
    options.colleges = [];
    options.classrooms = [];
    options.teachers = [];
    options.periods = [];
    ElMessage.error(apiErrorMessage(error));
  }
}

async function load() {
  loading.value = true;
  try {
    if (isStudent.value) {
      projects.value = (
        await http.get("/experiments/student", {
          params: { academicTermId: termId.value || undefined },
        })
      ).data;
      total.value = projects.value.length;
    } else {
      const { data } = await http.get("/experiments/management", {
        params: {
          academicTermId: termId.value || undefined,
          arrangementMode: modeFilter.value || undefined,
          status: statusFilter.value || undefined,
          offeringCollegeId: offeringCollegeId.value || undefined,
          courseKeyword: courseKeyword.value.trim() || undefined,
          classKeyword: classKeyword.value.trim() || undefined,
          teacherKeyword: teacherKeyword.value.trim() || undefined,
          taskKeyword: taskKeyword.value.trim() || undefined,
          page: page.value,
          pageSize: pageSize.value,
        },
      });
      projects.value = data.items;
      total.value = data.total;
    }
  } catch (error) {
    projects.value = [];
    total.value = 0;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    loading.value = false;
  }
}

async function changeTerm() {
  page.value = 1;
  selectedProjectIds.value = [];
  await loadOptions();
  await load();
}

async function searchTaskOptions() {
  page.value = 1;
  selectedProjectIds.value = [];
  await loadOptions();
  await load();
}

async function changePage(nextPage: number) {
  page.value = nextPage;
  selectedProjectIds.value = [];
  await load();
}

async function changePageSize(size: number) {
  pageSize.value = size;
  await changePage(1);
}

onMounted(async () => {
  try {
    terms.value = (await http.get("/base-data/terms")).data;
    termId.value = defaultAcademicTermId(terms.value) ?? "";
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
  await loadOptions();
  await load();
});
</script>

<template>
  <div class="page-stack experiment-page">
    <section class="page-intro experiment-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.laboratoryOperations') }}</span>
        <h2>
          {{
            isStudent
              ? t("experimentsDynamic.myLabs")
              : t("experimentsDynamic.manage")
          }}
        </h2>
        <p v-if="isStudent">
          {{
            t(
              "experimentsTemplate.viewScheduledLabClassesOrSelectAnAvailableTimeForYourAssignedLabProject",
            )
          }}
        </p>
        <p v-else>
          {{
            t(
              "experimentsTemplate.scheduledLabsUseThePublishedTimetableOnlySelfBookedLabsRequireSessionsHere",
            )
          }}
        </p>
      </div>
      <div class="intro-actions">
        <el-button v-if="!isStudent" :icon="Calendar" @click="batchSessions?.open()">
          {{ t("experimentsTemplate.openSessionsInBulk") }}
        </el-button>
        <el-button
          v-if="!isStudent"
          type="primary"
          :icon="Plus"
          @click="projectEditor?.openCreateProject()"
        >
          {{ t("experimentsTemplate.setUpLabTasksInBulk") }}
        </el-button>
        <el-button :icon="Refresh" @click="load">{{
          t("businessLabels.refresh")
        }}</el-button>
      </div>
    </section>

    <section
      v-if="!isStudent"
      class="lab-rail"
      :aria-label="t('experimentsTemplate.labArrangementModes')"
    >
      <article class="rail-lane centralized">
        <span class="rail-code">{{
          t("experimentsTemplate.fixedScheduled")
        }}</span>
        <b>{{ t("experimentsTemplate.scheduledClass") }}</b>
        <p>
          {{
            t(
              "experimentsTemplate.theEntireClassAttendsAtTheScheduledTimeAndLaboratory",
            )
          }}
        </p>
      </article>
      <div class="rail-switch" aria-hidden="true"><i /><i /></div>
      <article class="rail-lane flexible">
        <span class="rail-code">{{
          t("experimentsTemplate.openSelfBooked")
        }}</span>
        <b>{{ t("experimentsTemplate.openBooking") }}</b>
        <p>
          {{
            t(
              "experimentsTemplate.studentsChooseAnAvailableSessionForTheSameLabContentWithOneBookingPerProject",
            )
          }}
        </p>
      </article>
    </section>

    <section class="experiment-toolbar">
      <el-select
        v-model="termId"
        clearable
        :placeholder="t('businessLabels.allTerms')"
        @change="changeTerm"
      >
        <el-option
          v-for="term in terms"
          :key="term.id"
          :label="academicTermLabel(term)"
          :value="term.id"
          :class="academicTermOptionClass(term)"
        />
      </el-select>
      <template v-if="!isStudent">
        <el-select
          v-model="offeringCollegeId"
          clearable
          filterable
          :placeholder="t('courses.college')"
          @change="searchTaskOptions"
        >
          <el-option
            v-for="college in options.colleges"
            :key="college.collegeId"
            :label="college.collegeName"
            :value="college.collegeId"
          />
        </el-select>
        <el-input
          v-model="courseKeyword"
          clearable
          :placeholder="t('experimentsTemplate.courseNameOrCode')"
          @keyup.enter="searchTaskOptions"
          @clear="searchTaskOptions"
        />
        <el-input
          v-model="classKeyword"
          clearable
          :placeholder="t('batchBusiness.teachingClass')"
          @keyup.enter="searchTaskOptions"
          @clear="searchTaskOptions"
        />
        <el-input
          v-model="teacherKeyword"
          clearable
          :placeholder="t('batchBusiness.instructor')"
          @keyup.enter="searchTaskOptions"
          @clear="searchTaskOptions"
        />
        <el-input
          v-model="taskKeyword"
          clearable
          :placeholder="t('experimentsTemplate.teachingTaskNumber')"
          @keyup.enter="searchTaskOptions"
          @clear="searchTaskOptions"
        />
        <el-select
          v-model="modeFilter"
          clearable
          :placeholder="t('experimentsTemplate.allArrangementModes')"
          @change="load"
        >
          <el-option
            :label="t('experimentsTemplate.scheduled')"
            value="Centralized"
          />
          <el-option
            :label="t('experimentsTemplate.selfBooked')"
            value="SelfScheduled"
          />
        </el-select>
        <el-select
          v-model="statusFilter"
          clearable
          :placeholder="t('businessLabels.allStatus')"
          @change="load"
        >
          <el-option :label="t('businessLabels.draft')" value="Draft" />
          <el-option
            :label="t('evaluationBatch.inProgress')"
            value="Published"
          />
          <el-option :label="t('graduationClearance.closed')" value="Closed" />
        </el-select>
      </template>
      <span class="result-note">{{
        isStudent
          ? t("experimentsDynamic.studentCount", {
              courses: projectGroups.length,
              projects: total,
            })
          : t("experimentsDynamic.classCount", { count: total })
      }}</span>
    </section>

    <section v-if="!isStudent" class="experiment-batch-bar">
      <el-checkbox
        :model-value="allPageDraftSelected"
        :indeterminate="
          !!draftSelectedProjectIds.length && !allPageDraftSelected
        "
        @change="togglePageDraftSelection"
      >
        {{ t("experimentsTemplate.selectAllDraftsOnThisPage") }}
      </el-checkbox>
      <span>{{
        t("experimentsDynamic.selectedDrafts", {
          count: draftSelectedProjectIds.length,
        })
      }}</span>
      <el-button
        size="small"
        :disabled="!draftSelectedProjectIds.length"
        @click="renameDialog?.open(projects, draftSelectedProjectIds)"
        >{{ t("experimentsTemplate.renameInBulk") }}</el-button
      >
      <el-button
        size="small"
        type="primary"
        :disabled="!draftSelectedProjectIds.length"
        @click="publishSelectedProjects"
        >{{ t("experimentsTemplate.publishInBulk") }}</el-button
      >
      <el-button
        size="small"
        type="danger"
        plain
        :disabled="!draftSelectedProjectIds.length"
        @click="deleteSelectedProjects"
        >{{ t("experimentsTemplate.deleteInBulk") }}</el-button
      >
    </section>

    <section v-loading="loading" class="project-list">
      <section
        v-for="group in projectGroups"
        :key="group.key"
        class="project-group"
      >
        <header class="project-group-head">
          <div>
            <span>{{ group.termName }}</span>
            <h3>{{ group.courseCode }} · {{ group.courseName }}</h3>
          </div>
          <div class="project-group-task">
            <b>{{ group.taskNumbers.join("、") }}</b>
            <span>{{
              group.classNames?.join("、") || t("experimentsDynamic.students")
            }}</span>
          </div>
        </header>
        <div class="project-group-projects">
          <el-table
            v-if="!isStudent"
            :data="group.projects"
            class="project-table"
            size="small"
          >
            <el-table-column width="46" align="center">
              <template #default="{ row }">
                <el-checkbox
                  v-if="row.status === 'Draft'"
                  :model-value="selectedProjectIds.includes(row.id)"
                  @change="toggleProjectSelection(row.id, $event)"
                  :aria-label="t('experimentsTemplate.selectLabProjects')"
                />
              </template>
            </el-table-column>
            <el-table-column
              :label="t('batchBusiness.labProject')"
              min-width="220"
            >
              <template #default="{ row }">
                <div class="table-project-name">
                  <b>{{ row.code }} · {{ row.name }}</b>
                  <small v-if="row.description">{{ row.description }}</small>
                </div>
              </template>
            </el-table-column>
            <el-table-column
              :label="t('experimentsTemplate.labClassesSessions')"
              min-width="280"
            >
              <template #default="{ row }">
                <div
                  v-if="
                    row.arrangementMode === 'Centralized' && row.scheduleEntry
                  "
                  class="table-schedule"
                >
                  <b>{{
                    t("experimentsDynamic.schedule", {
                      week:
                        row.scheduleEntry.projectWeek ??
                        `${row.scheduleEntry.startWeek}–${row.scheduleEntry.endWeek}`,
                      day: row.scheduleEntry.dayOfWeek,
                      start: row.scheduleEntry.startPeriod,
                      end:
                        row.scheduleEntry.startPeriod +
                        row.scheduleEntry.periodCount -
                        1,
                    })
                  }}</b>
                  <small
                    >{{ row.scheduleEntry.campusName }} ·
                    {{ row.scheduleEntry.buildingName }}
                    {{ row.scheduleEntry.classroomName }}</small
                  >
                </div>
                <div v-else-if="row.sessions.length" class="table-schedule">
                  <b>{{
                    t("experimentsDynamic.openSessions", {
                      count: row.sessions.length,
                    })
                  }}</b>
                  <small>{{
                    row.sessions
                      .map((session: any) => formatSessionTime(session))
                      .join("；")
                  }}</small>
                  <el-popover placement="bottom" :width="520" trigger="click">
                    <template #reference
                      ><el-button size="small" text :icon="User">{{
                        t("experimentsTemplate.viewSessionsAndParticipants")
                      }}</el-button></template
                    >
                    <div class="student-session-menu">
                      <div
                        v-for="session in row.sessions"
                        :key="session.id"
                        class="student-session-option"
                      >
                        <div>
                          <b>{{ formatSessionTime(session) }}</b
                          ><span>{{
                            t("experimentsDynamic.instructor", {
                              campus: session.campusName,
                              building: session.buildingName,
                              room: session.classroomName,
                              teachers:
                                session.instructorNames?.join("、") ||
                                t("experimentsDynamic.unassigned"),
                            })
                          }}</span>
                        </div>
                        <el-button
                          v-if="session.canManage"
                          size="small"
                          text
                          @click="roster?.open({ arrangementMode: row.arrangementMode }, session)"
                          >{{ t("experimentsTemplate.bookingList") }}</el-button
                        >
                        <el-button
                          v-if="
                            session.canManage && session.status !== 'Cancelled'
                          "
                          size="small"
                          text
                          type="danger"
                          :disabled="row.teachingTaskStatus !== 'Published'"
                          @click="cancelSession(row, session)"
                          >{{
                            row.status === "Draft"
                              ? t("baseData.delete")
                              : t("classroomReservation.cancel")
                          }}</el-button
                        >
                      </div>
                    </div>
                  </el-popover>
                </div>
                <span v-else class="table-muted">{{
                  t("experimentsTemplate.notScheduled")
                }}</span>
              </template>
            </el-table-column>
            <el-table-column
              :label="t('experimentsTemplate.mode')"
              width="100"
              align="center"
            >
              <template #default="{ row }"
                ><el-tag
                  :type="
                    row.arrangementMode === 'Centralized'
                      ? 'primary'
                      : 'success'
                  "
                  effect="plain"
                  >{{ modeMeta[row.arrangementMode].label }}</el-tag
                ></template
              >
            </el-table-column>
            <el-table-column
              :label="t('businessLabels.status')"
              width="88"
              align="center"
            >
              <template #default="{ row }"
                ><el-tag
                  :type="
                    row.status === 'Published'
                      ? 'success'
                      : row.status === 'Closed'
                        ? 'info'
                        : 'warning'
                  "
                  >{{ statusLabels[row.status] }}</el-tag
                ></template
              >
            </el-table-column>
            <el-table-column
              :label="t('businessLabels.actions')"
              width="244"
              fixed="right"
              align="right"
            >
              <template #default="{ row }">
                <template v-if="row.status === 'Draft'">
                  <el-button
                    size="small"
                    text
                    :disabled="row.teachingTaskStatus !== 'Published'"
                    @click="runProjectAction(row.id, projectEditor?.openEditProject)"
                    >{{ t("businessLabels.edit") }}</el-button
                  >
                  <el-button
                    size="small"
                    text
                    type="danger"
                    :disabled="row.teachingTaskStatus !== 'Published'"
                    @click="runProjectAction(row.id, deleteProject)"
                    >{{ t("businessLabels.delete") }}</el-button
                  >
                  <el-button
                    size="small"
                    type="primary"
                    :disabled="
                      row.teachingTaskStatus !== 'Published' ||
                      (row.arrangementMode === 'Centralized'
                        ? !row.scheduleEntry
                        : !row.sessions.some(
                            (item: any) => item.status !== 'Cancelled',
                          ))
                    "
                    @click="runProjectAction(row.id, publishProject)"
                    >{{ t("businessLabels.publish") }}</el-button
                  >
                </template>
                <template v-else-if="row.status === 'Published'">
                  <el-button
                    size="small"
                    text
                    :disabled="row.teachingTaskStatus !== 'Published'"
                    @click="runProjectAction(row.id, projectEditor?.openCorrectPublishedProject)"
                    >{{ t("experimentsTemplate.correctContent") }}</el-button
                  >
                  <el-button
                    size="small"
                    text
                    :disabled="row.teachingTaskStatus !== 'Published'"
                    @click="runProjectAction(row.id, closeProject)"
                    >{{ t("experimentsTemplate.closeProject") }}</el-button
                  >
                </template>
                <el-button
                  v-if="
                    row.status !== 'Closed' &&
                    row.arrangementMode === 'SelfScheduled'
                  "
                  size="small"
                  text
                  type="primary"
                  @click="openSession(row)"
                  >{{ t("experimentsTemplate.scheduleSessions") }}</el-button
                >
              </template>
            </el-table-column>
          </el-table>
          <el-table
            v-else
            :data="group.projects"
            class="project-table student-project-table desktop-project-table"
            size="small"
          >
            <el-table-column type="expand" width="44">
              <template #default="{ row }">
                <div class="student-project-detail">
                  <p v-if="row.description">
                    <b>{{ t("campusRegistration.projectDescription") }}</b
                    >{{ row.description }}
                  </p>
                  <p v-if="row.requirements">
                    <b>{{ t("experimentsTemplate.labRequirements") }}</b
                    >{{ row.requirements }}
                  </p>
                  <p>
                    <b>{{ t("experimentsTemplate.openDates") }}</b
                    >{{ row.startDate }} — {{ row.endDate }}
                  </p>
                  <p>
                    <b>{{ t("batchBusiness.instructor") }}</b
                    >{{
                      row.teacherNames.join("、") ||
                      t("experimentsDynamic.pending")
                    }}
                  </p>
                </div>
              </template>
            </el-table-column>
            <el-table-column
              :label="t('batchBusiness.labProject')"
              min-width="210"
            >
              <template #default="{ row }">
                <div class="table-project-name">
                  <b>{{ row.code }} · {{ row.name }}</b>
                  <small>{{
                    row.description || modeMeta[row.arrangementMode].note
                  }}</small>
                </div>
              </template>
            </el-table-column>
            <el-table-column
              :label="t('attendanceBatch.labSchedule')"
              min-width="300"
            >
              <template #default="{ row }">
                <div
                  v-if="
                    row.arrangementMode === 'Centralized' && row.scheduleEntry
                  "
                  class="table-schedule"
                >
                  <b>{{
                    t("experimentsDynamic.schedule", {
                      week:
                        row.scheduleEntry.projectWeek ??
                        `${row.scheduleEntry.startWeek}–${row.scheduleEntry.endWeek}`,
                      day: row.scheduleEntry.dayOfWeek,
                      start: row.scheduleEntry.startPeriod,
                      end:
                        row.scheduleEntry.startPeriod +
                        row.scheduleEntry.periodCount -
                        1,
                    })
                  }}</b>
                  <small
                    >{{ row.scheduleEntry.campusName }} ·
                    {{ row.scheduleEntry.buildingName }}
                    {{ row.scheduleEntry.classroomName }}</small
                  >
                </div>
                <div
                  v-else-if="row.myBooking && selectedSession(row)"
                  class="table-schedule is-booked"
                >
                  <b>{{ formatSessionTime(selectedSession(row)) }}</b>
                  <small
                    >{{ selectedSession(row).campusName }} ·
                    {{ selectedSession(row).buildingName }}
                    {{ selectedSession(row).classroomName }}</small
                  >
                </div>
                <div v-else-if="row.sessions.length" class="table-schedule">
                  <b>{{
                    t("experimentsDynamic.availableSessions", {
                      count: row.sessions.length,
                    })
                  }}</b>
                  <small>{{
                    t("experimentsTemplate.notBookedSelectALabTimeOnTheRight")
                  }}</small>
                </div>
                <span v-else class="table-muted">{{
                  t("experimentsTemplate.noActiveLabArrangements")
                }}</span>
              </template>
            </el-table-column>
            <el-table-column
              :label="t('experimentsTemplate.mode')"
              width="100"
              align="center"
            >
              <template #default="{ row }"
                ><el-tag
                  :type="
                    row.arrangementMode === 'Centralized'
                      ? 'primary'
                      : 'success'
                  "
                  effect="plain"
                  size="small"
                  >{{ modeMeta[row.arrangementMode].label }}</el-tag
                ></template
              >
            </el-table-column>
            <el-table-column
              :label="t('businessLabels.status')"
              width="88"
              align="center"
            >
              <template #default="{ row }"
                ><el-tag
                  :type="row.status === 'Published' ? 'success' : 'info'"
                  size="small"
                  >{{ statusLabels[row.status] }}</el-tag
                ></template
              >
            </el-table-column>
            <el-table-column
              :label="t('experimentsTemplate.booking')"
              width="190"
              fixed="right"
              align="right"
            >
              <template #default="{ row }">
                <template v-if="row.arrangementMode === 'SelfScheduled'">
                  <el-popover
                    placement="bottom-end"
                    :width="540"
                    trigger="click"
                  >
                    <template #reference>
                      <el-button
                        size="small"
                        :type="row.myBooking ? 'success' : 'primary'"
                        plain
                      >
                        {{
                          row.myBooking
                            ? t("experimentsDynamic.viewSession")
                            : t("experimentsDynamic.selectSession")
                        }}
                      </el-button>
                    </template>
                    <div class="student-session-menu">
                      <header>
                        <b>{{ row.code }} · {{ row.name }}</b
                        ><span>{{
                          t("experimentsTemplate.oneBookingPerLabProject")
                        }}</span>
                      </header>
                      <div
                        v-for="session in row.sessions"
                        :key="session.id"
                        class="student-session-option"
                        :class="{
                          'is-selected':
                            row.myBooking?.experimentSessionId === session.id,
                        }"
                      >
                        <div>
                          <b>{{ formatSessionTime(session) }}</b>
                          <span>{{
                            t("experimentsDynamic.instructor", {
                              campus: session.campusName,
                              building: session.buildingName,
                              room: session.classroomName,
                              teachers:
                                session.instructorNames?.join("、") ||
                                t("experimentsDynamic.unassigned"),
                            })
                          }}</span>
                        </div>
                        <el-tag
                          :type="sessionTagType(session)"
                          size="small"
                          effect="plain"
                          >{{
                            t("experimentsDynamic.remaining", {
                              remaining: session.remainingCount,
                              capacity: session.capacity,
                            })
                          }}</el-tag
                        >
                        <el-button
                          v-if="
                            row.myBooking?.experimentSessionId === session.id
                          "
                          size="small"
                          type="success"
                          :icon="Check"
                          disabled
                          >{{ t("venueDisplay.reserved") }}</el-button
                        >
                        <el-button
                          v-else
                          size="small"
                          type="primary"
                          plain
                          :disabled="
                            row.status !== 'Published' ||
                            row.teachingTaskStatus !== 'Published' ||
                            !!row.myBooking ||
                            session.remainingCount <= 0
                          "
                          @click="book(row, session)"
                          >{{ t("experimentsTemplate.book") }}</el-button
                        >
                      </div>
                      <el-empty
                        v-if="!row.sessions.length"
                        :image-size="42"
                        :description="
                          t('experimentsTemplate.noActiveLabSessions')
                        "
                      />
                    </div>
                  </el-popover>
                  <el-button
                    v-if="
                      row.myBooking &&
                      row.status === 'Published' &&
                      row.teachingTaskStatus === 'Published'
                    "
                    size="small"
                    text
                    type="danger"
                    @click="cancelBooking(row)"
                    >{{ t("businessLabels.cancel") }}</el-button
                  >
                </template>
                <span v-else class="table-muted">{{
                  t("experimentsTemplate.noBookingRequired")
                }}</span>
              </template>
            </el-table-column>
          </el-table>
          <div v-if="isStudent" class="mobile-project-cards">
            <article
              v-for="row in group.projects"
              :key="row.id"
              class="mobile-project-card"
            >
              <header>
                <div>
                  <span>{{ row.code }}</span>
                  <h4>{{ row.name }}</h4>
                </div>
                <el-tag
                  :type="
                    row.arrangementMode === 'Centralized'
                      ? 'primary'
                      : 'success'
                  "
                  size="small"
                  effect="plain"
                >
                  {{ modeMeta[row.arrangementMode].label }}
                </el-tag>
              </header>
              <p>{{ row.description || modeMeta[row.arrangementMode].note }}</p>
              <div class="mobile-project-arrangement">
                <template
                  v-if="
                    row.arrangementMode === 'Centralized' && row.scheduleEntry
                  "
                >
                  <b>{{ t("experimentsTemplate.scheduled2") }}</b>
                  <span>{{
                    t("experimentsDynamic.schedule", {
                      week:
                        row.scheduleEntry.projectWeek ??
                        `${row.scheduleEntry.startWeek}–${row.scheduleEntry.endWeek}`,
                      day: row.scheduleEntry.dayOfWeek,
                      start: row.scheduleEntry.startPeriod,
                      end:
                        row.scheduleEntry.startPeriod +
                        row.scheduleEntry.periodCount -
                        1,
                    })
                  }}</span>
                  <small
                    >{{ row.scheduleEntry.campusName }} ·
                    {{ row.scheduleEntry.buildingName }}
                    {{ row.scheduleEntry.classroomName }}</small
                  >
                </template>
                <template v-else-if="row.arrangementMode === 'SelfScheduled'">
                  <b>{{
                    row.myBooking
                      ? t("experimentsDynamic.bookedSession")
                      : t("experimentsDynamic.selectLabSession")
                  }}</b>
                  <div v-if="row.sessions.length" class="mobile-session-list">
                    <article
                      v-for="session in row.sessions"
                      :key="session.id"
                      :class="{
                        'is-selected':
                          row.myBooking?.experimentSessionId === session.id,
                      }"
                    >
                      <div>
                        <strong>{{ formatSessionTime(session) }}</strong>
                        <small
                          >{{ session.campusName }} · {{ session.buildingName }}
                          {{ session.classroomName }}</small
                        >
                      </div>
                      <el-tag
                        :type="sessionTagType(session)"
                        size="small"
                        effect="plain"
                        >{{
                          t("experimentsDynamic.remaining", {
                            remaining: session.remainingCount,
                            capacity: session.capacity,
                          })
                        }}</el-tag
                      >
                      <el-button
                        v-if="row.myBooking?.experimentSessionId === session.id"
                        size="small"
                        type="success"
                        disabled
                        >{{ t("venueDisplay.reserved") }}</el-button
                      >
                      <el-button
                        v-else
                        size="small"
                        type="primary"
                        plain
                        :disabled="
                          row.status !== 'Published' ||
                          row.teachingTaskStatus !== 'Published' ||
                          !!row.myBooking ||
                          session.remainingCount <= 0
                        "
                        @click="book(row, session)"
                        >{{ t("experimentsTemplate.book") }}</el-button
                      >
                    </article>
                  </div>
                  <span v-else class="table-muted">{{
                    t("experimentsTemplate.noActiveLabSessions")
                  }}</span>
                  <el-button
                    v-if="
                      row.myBooking &&
                      row.status === 'Published' &&
                      row.teachingTaskStatus === 'Published'
                    "
                    class="mobile-cancel-booking"
                    size="small"
                    text
                    type="danger"
                    @click="cancelBooking(row)"
                    >{{
                      t("classroomReservation.cancelReservation")
                    }}</el-button
                  >
                </template>
              </div>
            </article>
          </div>
        </div>
      </section>

      <el-empty
        v-if="!loading && !projects.length"
        :description="
          isStudent
            ? t('experimentsDynamic.noPublished')
            : t('experimentsDynamic.noMatches')
        "
      >
        <el-button v-if="!isStudent" type="primary" @click="projectEditor?.openCreateProject()">
          {{ t("experimentsTemplate.createYourFirstLabProject") }}
        </el-button>
      </el-empty>
    </section>

    <el-pagination
      v-if="!isStudent && total > pageSize"
      class="experiment-pagination"
      background
      layout="total, sizes, prev, pager, next"
      :current-page="page"
      :page-size="pageSize"
      :page-sizes="[10, 20, 50, 100]"
      :total="total"
      @current-change="changePage"
      @size-change="changePageSize"
    />

    <ProjectDialog
      ref="projectEditor"
      v-model:offering-college-id="offeringCollegeId"
      v-model:course-keyword="courseKeyword"
      :options="options"
      @search="searchTaskOptions"
      @saved="load"
    />

    <BatchRenameDialog ref="renameDialog" @saved="load" />

    <el-dialog
      v-model="sessionDialog"
      :title="
        t('experimentsDynamic.sessionTitle', {
          name: selectedProject?.name ?? '',
        })
      "
      width="650px"
    >
      <el-form label-position="top" class="experiment-form">
        <el-alert
          :title="
            selectedProject?.arrangementMode === 'Centralized'
              ? t('experimentsDynamic.centralConflict')
              : t('experimentsDynamic.openConflict')
          "
          type="info"
          :closable="false"
          show-icon
        />
        <div class="form-grid two">
          <el-form-item :label="t('experimentsTemplate.labDate')" required>
            <el-date-picker
              v-model="sessionForm.sessionDate"
              type="date"
              value-format="YYYY-MM-DD"
              :placeholder="t('batchBusiness.selectDate')"
            />
          </el-form-item>
          <el-form-item :label="t('batchBusiness.startingPeriod')" required>
            <el-select
              v-model="sessionForm.startPeriod"
              :placeholder="t('adjustmentBatch.selectAPeriod2')"
            >
              <el-option
                v-for="period in activePeriods"
                :key="period.periodNumber"
                :label="
                  period.startsAt
                    ? `${period.name} · ${period.startsAt}–${period.endsAt}`
                    : period.name
                "
                :value="period.periodNumber"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('freeClassrooms.periodCount')" required>
            <el-input-number
              v-model="sessionForm.periodCount"
              :min="1"
              :max="12"
            />
          </el-form-item>
          <el-form-item
            :label="t('experimentsTemplate.sessionCapacity')"
            required
          >
            <el-input-number
              v-model="sessionForm.capacity"
              :min="1"
              :max="10000"
            />
          </el-form-item>
        </div>
        <el-form-item :label="t('experimentsTemplate.labVenue')" required>
          <el-select
            v-model="sessionForm.classroomId"
            filterable
            :placeholder="t('experimentsTemplate.selectATeachingVenue')"
          >
            <el-option
              v-for="room in experimentClassrooms"
              :key="room.id"
              :label="
                t('experimentsDynamic.room', {
                  campus: room.campusName,
                  building: room.buildingName,
                  name: room.name,
                  capacity: room.capacity,
                })
              "
              :value="room.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item
          :label="t('experimentsTemplate.instructorsMultipleSelection')"
          required
        >
          <el-select
            v-model="sessionForm.instructorTeacherIds"
            multiple
            filterable
            :placeholder="
              t('experimentsTemplate.selectInstructorsForThisTeachingTask')
            "
          >
            <el-option
              v-for="teacher in instructorsForSelectedProject()"
              :key="teacher.teacherId"
              :label="`${teacher.teacherNumber} · ${teacher.teacherName}`"
              :value="teacher.teacherId"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('experimentsTemplate.sessionNotes')">
          <el-input
            v-model="sessionForm.notes"
            maxlength="500"
            :placeholder="
              t('experimentsTemplate.eGGroupingEquipmentOrMaterials')
            "
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="sessionDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="primary" @click="saveSession">{{
          t("experimentsTemplate.saveSession")
        }}</el-button>
      </template>
    </el-dialog>

    <BatchSessionDialog
      ref="batchSessions"
      :projects="projects"
      :periods="options.periods"
      :experiment-classrooms="experimentClassrooms"
      :instructors-for-project="instructorsForProject"
      @saved="load"
    />
    <SessionParticipants ref="roster" :format-session-time="formatSessionTime" />
  </div>
</template>

<style scoped src="./experiments.css"></style>
