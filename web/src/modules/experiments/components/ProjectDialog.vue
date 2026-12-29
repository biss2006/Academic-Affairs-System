<script setup lang="ts">
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { computed, reactive, ref } from "vue";
import { newProjectForm, projectSubmission } from "../projectForm";
import ProjectNamingFields from "./ProjectNamingFields.vue";
import ProjectBriefFields from "./ProjectBriefFields.vue";
import type { LabProject, LabEntry, ProjectOptions } from "../types/projects";
import ProjectTaskPicker from "./ProjectTaskPicker.vue";
import ProjectScheduleFields from "./ProjectScheduleFields.vue";

const props = defineProps<{ options: ProjectOptions }>();
const courseKeyword = defineModel<string>("courseKeyword", { required: true });
const offeringCollegeId = defineModel<string>("offeringCollegeId", { required: true });
const emit = defineEmits<{ saved: []; search: [] }>();
const saving = ref(false);
const projectDialog = ref(false);
const editingProjectId = ref("");
const correctingPublishedProject = ref(false);
const projectForm = reactive(newProjectForm());

const selectedTask = computed(() =>
  props.options.tasks.find((task) => task.id === projectForm.teachingTaskIds[0]),
);
const selectedScheduleEntry = computed(() =>
  props.options.scheduleEntries.find(
    (entry) => entry.id === projectForm.scheduleEntryId,
  ),
);
function resetProjectForm() {
  editingProjectId.value = "";
  correctingPublishedProject.value = false;
  Object.assign(projectForm, newProjectForm());
}

function onTaskChange() {
  const task = selectedTask.value;
  if (!task) return;
  projectForm.dates = [task.termStartDate, task.termEndDate];
}

function onScheduleEntryChange() {
  const entry = selectedScheduleEntry.value;
  if (!entry) return;
  projectForm.teachingTaskIds = [entry.teachingTaskId];
  onTaskChange();
}

function formatScheduleEntry(entry: LabEntry) {
  const classes =
    entry.classNames?.join("、") || t("experimentsScript.enrolledStudents");
  return t("experimentsScript.entry", {
    code: entry.courseCode,
    course: entry.courseName,
    task: entry.taskNumber,
    classes,
    day: entry.dayOfWeek,
    start: entry.startPeriod,
    end: entry.startPeriod + entry.periodCount - 1,
    campus: entry.campusName,
    building: entry.buildingName,
    room: entry.classroomName,
  });
}

function openCreateProject() {
  if (saving.value) return;
  resetProjectForm();
  projectDialog.value = true;
}

function openEditProject(project: LabProject) {
  if (saving.value) return;
  resetProjectForm();
  editingProjectId.value = project.id;
  correctingPublishedProject.value = false;
  Object.assign(projectForm, {
    teachingTaskIds: [project.teachingTaskId],
    scheduleEntryId: project.scheduleEntryId ?? "",
    code: project.code,
    name: project.name,
    projectNames: "",
    nameMode: "Sequence",
    arrangementMode: project.arrangementMode,
    description: project.description ?? "",
    requirements: project.requirements ?? "",
    dates: [project.startDate, project.endDate],
    selectionTimes:
      project.selectionStartsAt && project.selectionEndsAt
        ? [project.selectionStartsAt, project.selectionEndsAt]
        : [],
  });
  projectDialog.value = true;
}

function openCorrectPublishedProject(project: LabProject) {
  if (saving.value) return;
  openEditProject(project);
  correctingPublishedProject.value = true;
}

async function saveProject() {
  if (saving.value) return;
  const submission = projectSubmission(projectForm, !!editingProjectId.value, correctingPublishedProject.value);
  if (!submission) {
    ElMessage.warning(
      projectForm.arrangementMode === "Centralized" && editingProjectId.value
        ? t(
            "experimentsScript.selectAScheduledLabAndEnterTheProjectCodeNameAndOpenDates",
          )
        : t(
            "experimentsScript.enterTheTeachingTaskProjectCodeNameOpenDatesAndBookingPeriod",
          ),
    );
    return;
  }
  const { payload, names } = submission;
  saving.value = true;
  try {
    if (correctingPublishedProject.value) {
      await http.put(
        `/experiments/${editingProjectId.value}/published-details`,
        {
          name: projectForm.name,
          description: projectForm.description || null,
          requirements: projectForm.requirements || null,
        },
      );
      ElMessage.success(
        t(
          "experimentsScript.publishedProjectContentCorrectedAndStudentsNotified",
        ),
      );
    } else if (editingProjectId.value) {
      await http.put(`/experiments/${editingProjectId.value}`, payload);
      ElMessage.success(t("experimentsScript.labProjectUpdated"));
    } else {
      await http.post("/experiments/batch", {
        ...payload,
        teachingTaskId: undefined,
        teachingTaskIds: projectForm.teachingTaskIds,
        names: projectForm.nameMode === "InputNames" ? names : undefined,
        generateSequentialNames: projectForm.nameMode === "Sequence",
      });
      ElMessage.success(
        projectForm.arrangementMode === "Centralized"
          ? t("experimentsScript.createdCentral", {
              count: projectForm.teachingTaskIds.length,
            })
          : t("experimentsScript.createdOpen", {
              tasks: projectForm.teachingTaskIds.length,
              projects:
                projectForm.teachingTaskIds.length * payload.projectCount,
            }),
      );
    }
    projectDialog.value = false;
    emit("saved");
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ openCreateProject, openEditProject, openCorrectPublishedProject });
</script>

<template>
  <el-dialog
    v-model="projectDialog"
    :title="
      correctingPublishedProject
        ? t('experimentsDynamic.correctProject')
        : editingProjectId
          ? t('experimentsDynamic.editProject')
          : t('experimentsDynamic.bulkTasks')
    "
    width="720px"
    top="5vh"
  >
    <el-form label-position="top" class="experiment-form">
      <el-alert
        v-if="correctingPublishedProject"
        :title="
          t(
            'experimentsTemplate.forPublishedProjectsOnlyTheNameLabContentAndAttendanceRequirementsCanBeCorrectedTheCodeArrangementModeTimetableAndOpenDatesStayUnchangedStudentsWillBeNotifiedAfterSaving',
          )
        "
        type="info"
        :closable="false"
      />
      <div class="form-section">
        <header>
          <span>{{ t('displayLabels.project') }}</span
          ><b>{{ t("experimentsTemplate.requiredLabProject") }}</b>
        </header>
        <el-alert
          v-if="options.tasksTruncated || options.scheduleEntriesTruncated"
          type="warning"
          :closable="false"
          show-icon
          :title="
            t(
              'experimentsTemplate.tooManyMatchesNarrowTheResultsBySchoolAndCourseNameOrCodeBeforeSelectingTruncatedResultsAreNotTreatedAsComplete',
            )
          "
        />
        <el-form-item
          v-if="
            editingProjectId && projectForm.arrangementMode === 'Centralized'
          "
          :label="t('experimentsTemplate.labClassInPublishedTimetable')"
          required
        >
          <el-select
            v-model="projectForm.scheduleEntryId"
            filterable
            :disabled="!!editingProjectId"
            :placeholder="
              t('experimentsTemplate.selectALabClassWithAnAssignedLaboratory')
            "
            @change="onScheduleEntryChange"
          >
            <el-option
              v-for="entry in options.scheduleEntries"
              :key="entry.id"
              :label="formatScheduleEntry(entry)"
              :value="entry.id"
            />
          </el-select>
          <small class="form-help">{{
            t(
              "experimentsTemplate.showsPublishedLabClassesWithAssignedLaboratoriesInYourManagementScopeScheduledLabsReuseTheirTimeAndLaboratoryWithoutCreatingSeparateSessions",
            )
          }}</small>
        </el-form-item>
        <el-form-item
          v-else
          :label="
            editingProjectId
              ? t('experimentsDynamic.task')
              : t('experimentsDynamic.classes')
          "
          required
        >
          <el-select
            v-if="editingProjectId"
            v-model="projectForm.teachingTaskIds"
            filterable
            disabled
            :placeholder="t('experimentsTemplate.teachingTask')"
            @change="onTaskChange"
          >
            <el-option
              v-for="task in options.tasks"
              :key="task.id"
              :label="`${task.courseCode} · ${task.courseName} · ${task.taskNumber}`"
              :value="task.id"
            />
          </el-select>
          <ProjectTaskPicker
            v-else
            v-model="projectForm.teachingTaskIds"
            v-model:course-keyword="courseKeyword"
            v-model:offering-college-id="offeringCollegeId"
            :options="options"
            :selected-task="selectedTask"
            :arrangement-mode="projectForm.arrangementMode"
            @change="onTaskChange"
            @search="emit('search')"
          />
          <small v-if="!editingProjectId" class="form-help">
            <template v-if="projectForm.arrangementMode === 'Centralized'">{{
              t("experimentsDynamic.selectedClasses", {
                count: projectForm.teachingTaskIds.length,
              })
            }}</template>
            <template v-else>{{
              t(
                "experimentsTemplate.selfBookedLabsAreNotAddedToTheTimetableSelectClassesFromTheSameTermAndCourseOnlyEachProjectMayHaveMultipleBookableSessions",
              )
            }}</template>
          </small>
        </el-form-item>
        <div class="form-grid two">
          <el-form-item :label="t('campusRegistration.projectCode')" required>
            <el-input
              v-model="projectForm.code"
              :disabled="correctingPublishedProject"
              maxlength="40"
              :placeholder="t('experimentsTemplate.eGLAB01')"
            />
          </el-form-item>
          <el-form-item
            v-if="editingProjectId"
            :label="t('batchBusiness.itemName')"
            required
          >
            <el-input
              v-model="projectForm.name"
              maxlength="120"
              :placeholder="
                t(
                  'experimentsTemplate.eGDatabaseTransactionsAndConcurrencyLab',
                )
              "
            />
          </el-form-item>
        </div>
        <ProjectNamingFields
          v-if="!editingProjectId"
          :arrangement-mode="projectForm.arrangementMode"
          v-model:name-mode="projectForm.nameMode"
          v-model:name="projectForm.name"
          v-model:project-count="projectForm.projectCount"
          v-model:project-names="projectForm.projectNames"
        />
      </div>

      <ProjectScheduleFields
        v-model:arrangement-mode="projectForm.arrangementMode"
        v-model:dates="projectForm.dates"
        v-model:selection-times="projectForm.selectionTimes"
        :editing="!!editingProjectId"
        :correcting-published-project="correctingPublishedProject"
      />

      <ProjectBriefFields
        v-model:description="projectForm.description"
        v-model:requirements="projectForm.requirements"
      />
    </el-form>
    <template #footer>
      <el-button @click="projectDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" :loading="saving" @click="saveProject">
        {{
          correctingPublishedProject
            ? t("experimentsDynamic.saveCorrection")
            : editingProjectId
              ? t("experimentsDynamic.saveProject")
              : projectForm.teachingTaskIds.length
                ? t("experimentsDynamic.createProjects", {
                    count: projectForm.teachingTaskIds.length,
                  })
                : t("experimentsDynamic.createProject")
        }}
      </el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.experiment-form {
  display: grid;
  gap: 13px;
}
</style>
<style scoped src="../projectForm.css"></style>
