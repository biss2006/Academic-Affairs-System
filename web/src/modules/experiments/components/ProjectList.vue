<script setup lang="ts">
import { computed, ref } from "vue";
import { ElTableColumn } from "element-plus";
import { User } from "@element-plus/icons-vue";
import { useI18n } from "vue-i18n";
import type { ProjectGroup, ProjectRow } from "../types/projects";
import BatchRenameDialog from "./BatchRenameDialog.vue";
import SessionParticipants from "./SessionParticipants.vue";
import StudentBookings from "./StudentBookings.vue";
import { useLabSessions } from "../composables/useLabSessions";
import { useProjectActions } from "../composables/useProjectActions";

const { t } = useI18n();
const ProjectColumn = ElTableColumn<ProjectRow>;
const props = defineProps<{
  projects: ProjectRow[];
  projectGroups: ProjectGroup[];
  isStudent: boolean;
  loading: boolean;
  load: () => Promise<void>;
}>();
const emit = defineEmits<{
  create: [];
  edit: [row: ProjectRow];
  correct: [row: ProjectRow];
  schedule: [id: string];
}>();
const selectedProjectIds = defineModel<string[]>({ required: true });
const renameDialog = ref<InstanceType<typeof BatchRenameDialog>>();
const roster = ref<InstanceType<typeof SessionParticipants>>();
const { formatSessionTime, cancelSession } = useLabSessions(props.load);
const draftSelectedProjectIds = computed(() =>
  selectedProjectIds.value.filter((id) =>
    props.projects.some(
      (project) => project.id === id && project.status === "Draft",
    ),
  ),
);
const allPageDraftSelected = computed(() => {
  const ids = props.projects
    .filter((project) => project.status === "Draft")
    .map((project) => project.id);
  return (
    ids.length > 0 && ids.every((id) => selectedProjectIds.value.includes(id))
  );
});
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

const { publishProject, closeProject, deleteProject, publishSelectedProjects, deleteSelectedProjects } =
  useProjectActions(draftSelectedProjectIds, selectedProjectIds, props.load);
function togglePageDraftSelection(value: unknown) {
  const ids = props.projects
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
</script>

<template>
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
          <ProjectColumn width="46" align="center">
            <template #default="{ row }">
              <el-checkbox
                v-if="row.status === 'Draft'"
                :model-value="selectedProjectIds.includes(row.id)"
                @change="toggleProjectSelection(row.id, $event)"
                :aria-label="t('experimentsTemplate.selectLabProjects')"
              />
            </template>
          </ProjectColumn>
          <ProjectColumn
            :label="t('batchBusiness.labProject')"
            min-width="220"
          >
            <template #default="{ row }">
              <div class="table-project-name">
                <b>{{ row.code }} · {{ row.name }}</b>
                <small v-if="row.description">{{ row.description }}</small>
              </div>
            </template>
          </ProjectColumn>
          <ProjectColumn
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
                    .map((session) => formatSessionTime(session))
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
                        @click="cancelSession(row.status, session)"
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
          </ProjectColumn>
          <ProjectColumn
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
          </ProjectColumn>
          <ProjectColumn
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
          </ProjectColumn>
          <ProjectColumn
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
                  @click="emit('edit', row)"
                  >{{ t("businessLabels.edit") }}</el-button
                >
                <el-button
                  size="small"
                  text
                  type="danger"
                  :disabled="row.teachingTaskStatus !== 'Published'"
                  @click="deleteProject(row)"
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
                          (item) => item.status !== 'Cancelled',
                        ))
                  "
                  @click="publishProject(row)"
                  >{{ t("businessLabels.publish") }}</el-button
                >
              </template>
              <template v-else-if="row.status === 'Published'">
                <el-button
                  size="small"
                  text
                  :disabled="row.teachingTaskStatus !== 'Published'"
                  @click="emit('correct', row)"
                  >{{ t("experimentsTemplate.correctContent") }}</el-button
                >
                <el-button
                  size="small"
                  text
                  :disabled="row.teachingTaskStatus !== 'Published'"
                  @click="closeProject(row)"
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
                @click="emit('schedule', row.id)"
                >{{ t("experimentsTemplate.scheduleSessions") }}</el-button
              >
            </template>
          </ProjectColumn>
        </el-table>
        <StudentBookings
          v-else
          :projects="group.projects"
          :mode-meta="modeMeta"
          :status-labels="statusLabels"
          :format-session-time="formatSessionTime"
          :reload="load"
        />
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
      <el-button v-if="!isStudent" type="primary" @click="emit('create')">
        {{ t("experimentsTemplate.createYourFirstLabProject") }}
      </el-button>
    </el-empty>
  </section>
  <BatchRenameDialog ref="renameDialog" @saved="load" />
  <SessionParticipants ref="roster" :format-session-time="formatSessionTime" />
</template>

<style scoped>
.experiment-batch-bar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10px;
  min-height: 46px;
  margin: -6px 0 16px;
  padding: 8px 12px;
  border: 1px solid #cddce3;
  background: var(--surface-muted);
}
.experiment-batch-bar > span {
  margin-right: auto;
  color: #5c7481;
  font-size: 12px;
}
.project-list {
  display: grid;
  gap: 14px;
  min-height: 160px;
}
.project-group {
  overflow: hidden;
  border: 1px solid #cddce3;
  background: #f6fafb;
}
.project-group-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  padding: 13px 17px;
  border-left: 5px solid var(--lab-blue);
  background: #edf4f6;
}
.project-group-head > div:first-child {
  display: grid;
  gap: 3px;
}
.project-group-head h3 {
  margin: 0;
  color: var(--lab-ink);
  font-size: 15px;
}
.project-group-head > div:first-child span {
  color: #68808d;
  font:
    700 10px/1 Consolas,
    monospace;
  letter-spacing: 0.06em;
}
.project-group-task {
  display: grid;
  justify-items: end;
  gap: 3px;
  color: #5c7481;
  font-size: 11px;
  text-align: right;
}
.project-group-task b {
  color:var(--ink);
  font-size: 12px;
}
.project-group-projects {
  display: grid;
  gap: 0;
  padding: 0;
}
</style>
<style scoped src="../projectTable.css"></style>
