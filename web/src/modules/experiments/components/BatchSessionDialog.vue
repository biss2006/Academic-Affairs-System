<script setup lang="ts">
import { computed, ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import { apiErrorMessage } from "../../../api/http";
import { scheduleSessions } from "../api/sessions";
import type { BatchSession, SessionProject } from "../types/sessions";

const props = defineProps<{
  projects: SessionProject[];
  periods: { academicTermId: string; periodNumber: number; name: string }[];
  experimentClassrooms: { id: string; campusName: string; buildingName: string; name: string; capacity: number }[];
  instructorsForProject: (id: string) => { teacherId: string; teacherName: string }[];
}>();
const emit = defineEmits<{ saved: [] }>();
const { t } = useI18n();
const saving = ref(false);
const batchSessionDialog = ref(false);
const batchSessionProjectIds = ref<string[]>([]);
const batchSessionRows = ref<BatchSession[]>([]);
const batchProjectOptions = computed(() =>
  props.projects.filter(
    (project) =>
      project.status !== "Closed" &&
      project.arrangementMode === "SelfScheduled",
  ),
);
function openBatchSession() {
  batchSessionProjectIds.value = [];
  batchSessionRows.value = [];
  batchSessionDialog.value = true;
}

function syncBatchSessionRows() {
  const existing = new Map<string, BatchSession[]>();
  batchSessionRows.value.forEach((row) => {
    const rows = existing.get(row.projectId) ?? [];
    rows.push(row);
    existing.set(row.projectId, rows);
  });
  batchSessionRows.value = batchSessionProjectIds.value.flatMap((projectId) => {
    const current = existing.get(projectId);
    if (current?.length) return current;
    return [newBatchSessionRow(projectId)];
  });
}

function newBatchSessionRow(projectId: string, source?: BatchSession) {
  const project = props.projects.find((item) => item.id === projectId);
  const firstPeriod = props.periods.find(
    (item) => item.academicTermId === project?.academicTermId,
  );
  return {
    rowKey: crypto.randomUUID(),
    projectId,
    classroomId: source?.classroomId ?? "",
    sessionDate: source?.sessionDate ?? project?.startDate ?? "",
    startPeriod: source?.startPeriod ?? firstPeriod?.periodNumber,
    periodCount: source?.periodCount ?? 2,
    capacity: source?.capacity ?? 30,
    notes: "",
    instructorTeacherIds: source?.instructorTeacherIds
      ? [...source.instructorTeacherIds]
      : [],
  };
}

function addBatchSessionRow(projectId: string, source: BatchSession) {
  batchSessionRows.value.push(newBatchSessionRow(projectId, source));
}

function removeBatchSessionRow(row: BatchSession) {
  const sameProjectRows = batchSessionRows.value.filter(
    (item) => item.projectId === row.projectId,
  );
  if (sameProjectRows.length === 1) {
    batchSessionProjectIds.value = batchSessionProjectIds.value.filter(
      (id) => id !== row.projectId,
    );
  }
  batchSessionRows.value = batchSessionRows.value.filter(
    (item) => item.rowKey !== row.rowKey,
  );
}

function applyFirstBatchTime() {
  const first = batchSessionRows.value[0];
  if (!first) return;
  batchSessionRows.value.slice(1).forEach((row) => {
    row.sessionDate = first.sessionDate;
    row.startPeriod = first.startPeriod;
    row.periodCount = first.periodCount;
  });
  ElMessage.success(
    t(
      "experimentsScript.firstRowDateAndPeriodsAppliedSelectAvailableLaboratoriesForEachRow",
    ),
  );
}

function batchProject(projectId: string) {
  return props.projects.find((project) => project.id === projectId);
}

function periodsForProject(projectId: string) {
  const project = batchProject(projectId);
  return props.periods.filter(
    (period) => period.academicTermId === project?.academicTermId,
  );
}

async function saveBatchSessions() {
  if (!batchSessionRows.value.length) {
    ElMessage.warning(t("experimentsScript.selectAtLeastOneLabProject"));
    return;
  }
  if (
    batchSessionRows.value.some(
      (row) =>
        !row.classroomId ||
        !row.sessionDate ||
        !row.startPeriod ||
        !row.periodCount ||
        !row.instructorTeacherIds?.length,
    )
  ) {
    ElMessage.warning(
      t(
        "experimentsScript.enterTheDatePeriodsLaboratoryInstructorAndCapacityForEveryProject",
      ),
    );
    return;
  }
  if (saving.value) return;
  saving.value = true;
  try {
    await scheduleSessions(batchSessionRows.value);
    batchSessionDialog.value = false;
    ElMessage.success(
      t("experimentsScript.scheduled", {
        count: batchSessionRows.value.length,
      }),
    );
    emit("saved");
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ open: openBatchSession });
</script>

<template>
  <el-dialog
    v-model="batchSessionDialog"
    :title="t('experimentsTemplate.scheduleLabSessionsInBulk')"
    width="min(1180px, 94vw)"
    top="4vh"
  >
    <el-alert
      :title="
        t(
          'experimentsTemplate.submitTheEntireBatchAtOnceEachEntryIsCheckedForManagementScopeOpenDatesLaboratoryTimetableInstructorAndClassConflictsIfAnyEntryFailsNoneAreSaved',
        )
      "
      type="info"
      :closable="false"
      show-icon
    />
    <el-form label-position="top" class="batch-session-form">
      <el-form-item
        :label="t('experimentsTemplate.selectLabProjects')"
        required
      >
        <el-select
          v-model="batchSessionProjectIds"
          multiple
          filterable
          collapse-tags
          collapse-tags-tooltip
          :placeholder="
            t('experimentsTemplate.selectLabProjectsToScheduleTogether')
          "
          @change="syncBatchSessionRows"
        >
          <el-option
            v-for="project in batchProjectOptions"
            :key="project.id"
            :label="`${project.courseCode} · ${project.name} · ${project.taskNumber}`"
            :value="project.id"
          />
        </el-select>
      </el-form-item>
      <div v-if="batchSessionRows.length" class="batch-session-tools">
        <span>{{
          t("experimentsDynamic.candidate", {
            count: batchSessionRows.length,
          })
        }}</span>
        <el-button size="small" @click="applyFirstBatchTime">{{
          t("experimentsTemplate.applyFirstRowDateAndPeriods")
        }}</el-button>
      </div>
      <div class="batch-session-table">
        <article
          v-for="(row, index) in batchSessionRows"
          :key="row.rowKey"
          class="batch-session-row"
        >
          <div class="batch-project-cell">
            <span>{{ index + 1 }}</span>
            <div>
              <b>{{ batchProject(row.projectId)?.name }}</b>
              <small
                >{{ batchProject(row.projectId)?.taskNumber }} ·
                {{
                  batchProject(row.projectId)?.classNames.join("、") ||
                  t("experimentsDynamic.students")
                }}</small
              >
            </div>
          </div>
          <el-date-picker
            v-model="row.sessionDate"
            type="date"
            value-format="YYYY-MM-DD"
            :placeholder="t('experimentsTemplate.labDate')"
          />
          <el-select
            v-model="row.startPeriod"
            :placeholder="t('batchBusiness.startingPeriod')"
          >
            <el-option
              v-for="period in periodsForProject(row.projectId)"
              :key="period.periodNumber"
              :label="period.name"
              :value="period.periodNumber"
            />
          </el-select>
          <el-input-number
            v-model="row.periodCount"
            :min="1"
            :max="12"
            controls-position="right"
          />
          <el-select
            v-model="row.classroomId"
            filterable
            :placeholder="t('experimentsTemplate.labVenue')"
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
          <el-select
            v-model="row.instructorTeacherIds"
            multiple
            filterable
            collapse-tags
            :placeholder="t('experimentsTemplate.instructor')"
          >
            <el-option
              v-for="teacher in instructorsForProject(row.projectId)"
              :key="teacher.teacherId"
              :label="teacher.teacherName"
              :value="teacher.teacherId"
            />
          </el-select>
          <el-input-number
            v-model="row.capacity"
            :min="1"
            :max="10000"
            controls-position="right"
          />
          <span class="batch-session-actions">
            <el-button
              size="small"
              text
              type="primary"
              @click="addBatchSessionRow(row.projectId, row)"
              >{{ t("experimentsTemplate.addTimeSlot") }}</el-button
            >
            <el-button
              size="small"
              text
              type="danger"
              @click="removeBatchSessionRow(row)"
              >{{ t("businessLabels.remove") }}</el-button
            >
          </span>
        </article>
      </div>
      <el-empty
        v-if="!batchSessionRows.length"
        :image-size="60"
        :description="
          t('experimentsTemplate.selectLabProjectsThenScheduleThemInOneTable')
        "
      />
    </el-form>
    <template #footer>
      <el-button @click="batchSessionDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        :disabled="!batchSessionRows.length"
        :loading="saving"
        @click="saveBatchSessions"
      >
        {{ t("experimentsTemplate.submitBatchSchedule") }}
      </el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.batch-session-form {
  display: grid;
  gap: 12px;
  margin-top: 16px;
}
.batch-session-tools {
  display: flex;
  align-items: center;
  justify-content: space-between;
  color: var(--muted);
  font-size: 12px;
}
.batch-session-table {
  display: grid;
  gap: 8px;
  overflow-x: auto;
  padding-bottom: 4px;
}
.batch-session-row {
  display: grid;
  grid-template-columns: minmax(210px, 1.2fr) 145px 110px 100px minmax(
      200px,
      1.1fr
    ) minmax(150px, 0.8fr) 100px auto;
  gap: 8px;
  align-items: center;
  min-width: 1000px;
  padding: 10px;
  border: 1px solid var(--line);
  background: #f9fbfc;
}
.batch-session-row :deep(.el-input-number),
.batch-session-row :deep(.el-date-editor) {
  width: 100%;
  min-width: 0;
}
.batch-session-actions {
  display: flex;
  align-items: center;
  gap: 2px;
  white-space: nowrap;
}
.batch-project-cell {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 0;
}
.batch-project-cell > span {
  display: grid;
  width: 25px;
  height: 25px;
  place-items: center;
  border-radius: 50%;
  background: #e5f0f5;
  color: var(--lab-blue);
  font:
    700 11px/1 Consolas,
    monospace;
}
.batch-project-cell > div {
  display: grid;
  gap: 3px;
  min-width: 0;
}
.batch-project-cell b,
.batch-project-cell small {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.batch-project-cell b {
  color: var(--lab-ink);
  font-size: 12px;
}
.batch-project-cell small {
  color: var(--muted);
  font-size: 10px;
}
</style>
