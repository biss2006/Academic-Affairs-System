<script setup lang="ts">
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { computed, reactive, ref } from "vue";
import { projectNameLines } from "../projectNames";
import type { LabProject, LabEntry, LabTask, ProjectOptions } from "../types/projects";

const props = defineProps<{ options: ProjectOptions }>();
const courseKeyword = defineModel<string>("courseKeyword", { required: true });
const offeringCollegeId = defineModel<string>("offeringCollegeId", { required: true });
const emit = defineEmits<{ saved: []; search: [] }>();
const saving = ref(false);
const projectDialog = ref(false);
const editingProjectId = ref("");
const correctingPublishedProject = ref(false);
const projectForm = reactive({
  teachingTaskIds: [] as string[],
  scheduleEntryId: "",
  code: "",
  name: "",
  projectNames: "",
  nameMode: "Sequence",
  projectCount: 1,
  arrangementMode: "Centralized",
  description: "",
  requirements: "",
  dates: [] as string[],
  selectionTimes: [] as string[],
});

const selectedTask = computed(() =>
  props.options.tasks.find((task) => task.id === projectForm.teachingTaskIds[0]),
);
const selectedScheduleEntry = computed(() =>
  props.options.scheduleEntries.find(
    (entry) => entry.id === projectForm.scheduleEntryId,
  ),
);
const taskGroups = computed(() => {
  const groups = new Map<string, { key: string; termName: string; courseCode: string; courseName: string; tasks: LabTask[] }>();
  props.options.tasks.forEach((task) => {
    const key = `${task.academicTermId}-${task.courseId}`;
    const group = groups.get(key) ?? {
      key,
      termName: task.termName,
      courseCode: task.courseCode,
      courseName: task.courseName,
      tasks: [] as LabTask[],
    };
    group.tasks.push(task);
    groups.set(key, group);
  });
  return [...groups.values()];
});
function resetProjectForm() {
  editingProjectId.value = "";
  correctingPublishedProject.value = false;
  Object.assign(projectForm, {
    teachingTaskIds: [],
    scheduleEntryId: "",
    code: "",
    name: "",
    projectNames: "",
    nameMode: "Sequence",
    projectCount: 1,
    arrangementMode: "Centralized",
    description: "",
    requirements: "",
    dates: [],
    selectionTimes: [],
  });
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
  const names = projectNameLines(projectForm.projectNames);
  const hasValidName =
    correctingPublishedProject.value || editingProjectId.value
      ? !!projectForm.name.trim()
      : projectForm.nameMode === "InputNames"
        ? names.length > 0
        : !!projectForm.name.trim();
  if (
    (!correctingPublishedProject.value &&
      !projectForm.teachingTaskIds.length) ||
    (editingProjectId.value &&
      projectForm.arrangementMode === "Centralized" &&
      !projectForm.scheduleEntryId) ||
    !projectForm.code.trim() ||
    !hasValidName ||
    projectForm.dates?.length !== 2 ||
    (projectForm.arrangementMode === "SelfScheduled" &&
      projectForm.selectionTimes?.length !== 2)
  ) {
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
  const payload = {
    teachingTaskId: projectForm.teachingTaskIds[0],
    scheduleEntryId: projectForm.scheduleEntryId || null,
    code: projectForm.code,
    name:
      projectForm.nameMode === "InputNames" && !editingProjectId.value
        ? names[0]
        : projectForm.name,
    projectCount:
      projectForm.arrangementMode === "SelfScheduled"
        ? projectForm.nameMode === "InputNames"
          ? names.length
          : projectForm.projectCount
        : 1,
    arrangementMode: projectForm.arrangementMode,
    description: projectForm.description || null,
    requirements: projectForm.requirements || null,
    startDate: projectForm.dates[0],
    endDate: projectForm.dates[1],
    selectionStartsAt:
      projectForm.arrangementMode === "SelfScheduled"
        ? projectForm.selectionTimes[0] || null
        : null,
    selectionEndsAt:
      projectForm.arrangementMode === "SelfScheduled"
        ? projectForm.selectionTimes[1] || null
        : null,
  };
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
          <el-checkbox-group
            v-else
            v-model="projectForm.teachingTaskIds"
            class="grouped-task-picker"
            @change="onTaskChange"
          >
            <div class="task-option-filters">
              <el-select
                v-model="offeringCollegeId"
                clearable
                filterable
                :placeholder="t('courses.college')"
                @change="emit('search')"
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
                :placeholder="t('experimentsTemplate.courseNameOrCode2')"
                @keyup.enter="emit('search')"
              />
              <el-button @click="emit('search')">{{
                t("businessLabels.search")
              }}</el-button>
            </div>
            <section
              v-for="group in taskGroups"
              :key="group.key"
              class="task-picker-course"
            >
              <header>
                <span>{{ group.termName }}</span>
                <b>{{ group.courseCode }} · {{ group.courseName }}</b>
              </header>
              <div>
                <el-checkbox
                  v-for="task in group.tasks"
                  :key="task.id"
                  :value="task.id"
                  :disabled="
                    projectForm.arrangementMode === 'SelfScheduled' &&
                    !!selectedTask &&
                    (task.academicTermId !== selectedTask.academicTermId ||
                      task.courseId !== selectedTask.courseId)
                  "
                >
                  <b>{{ task.taskNumber }}</b>
                  <span>{{ task.classNames.join("、") || task.name }}</span>
                </el-checkbox>
              </div>
            </section>
            <el-empty
              v-if="!taskGroups.length"
              :image-size="46"
              :description="
                t(
                  'experimentsTemplate.noMatchingPublishedClassesAdjustTheFilters',
                )
              "
            />
          </el-checkbox-group>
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
        <template v-if="!editingProjectId">
          <el-form-item
            :label="t('experimentsTemplate.projectNamingMethod')"
            required
          >
            <el-radio-group v-model="projectForm.nameMode">
              <el-radio-button value="Sequence">{{
                t("experimentsTemplate.generateSequenceNumbers")
              }}</el-radio-button>
              <el-radio-button value="InputNames">{{
                t("experimentsTemplate.pasteNamesOnePerLine")
              }}</el-radio-button>
            </el-radio-group>
          </el-form-item>
          <el-form-item
            v-if="projectForm.nameMode === 'Sequence'"
            :label="t('experimentsTemplate.projectNamePrefix')"
            required
          >
            <el-input
              v-model="projectForm.name"
              maxlength="116"
              :placeholder="
                t(
                  'experimentsTemplate.eGDatabaseLabGeneratesDatabaseLab01DatabaseLab02',
                )
              "
            />
          </el-form-item>
          <el-form-item
            v-if="
              projectForm.arrangementMode === 'SelfScheduled' &&
              projectForm.nameMode === 'Sequence'
            "
            :label="t('experimentsTemplate.numberOfProjects')"
            required
          >
            <el-input-number
              v-model="projectForm.projectCount"
              :min="1"
              :max="100"
            />
            <small class="form-help">{{
              t("experimentsDynamic.projectCount", {
                count: projectForm.projectCount,
              })
            }}</small>
          </el-form-item>
          <el-form-item
            v-else
            :label="t('experimentsTemplate.labProjectNames')"
            required
          >
            <el-input
              v-model="projectForm.projectNames"
              type="textarea"
              :rows="6"
              maxlength="120000"
              :placeholder="
                t(
                  'experimentsTemplate.oneNamePerLinePasteDirectlyFromExcelNamesCorrespondToTheGeneratedOrder',
                )
              "
            />
            <small class="form-help">{{
              t("experimentsDynamic.nameCount", {
                count: projectNameLines(projectForm.projectNames).length,
              })
            }}</small>
          </el-form-item>
        </template>
      </div>

      <div class="form-section">
        <header>
          <span>{{ t('displayLabels.route') }}</span
          ><b>{{ t("experimentsTemplate.chooseArrangementMode") }}</b>
        </header>
        <el-radio-group
          v-model="projectForm.arrangementMode"
          class="mode-choice"
          :disabled="!!editingProjectId || correctingPublishedProject"
        >
          <el-radio-button value="Centralized">
            <b>{{ t("experimentsTemplate.scheduled") }}</b><small>{{
              t("experimentsTemplate.useThePublishedTimetableLabClass")
            }}</small>
          </el-radio-button>
          <el-radio-button value="SelfScheduled">
            <b>{{ t("experimentsTemplate.selfBooked") }}</b><small>{{
              t("experimentsTemplate.openMultipleSessionsForStudentsToBook")
            }}</small>
          </el-radio-button>
        </el-radio-group>
        <el-form-item
          :label="t('experimentsTemplate.projectOpenDates')"
          required
        >
          <el-date-picker
            v-model="projectForm.dates"
            :disabled="correctingPublishedProject"
            type="daterange"
            value-format="YYYY-MM-DD"
            :range-separator="t('experimentsTemplate.to')"
            :start-placeholder="t('businessLabels.startDate')"
            :end-placeholder="t('businessLabels.endDate')"
          />
        </el-form-item>
        <el-form-item
          v-if="projectForm.arrangementMode === 'SelfScheduled'"
          :label="t('experimentsTemplate.studentBookingPeriod')"
          required
        >
          <el-date-picker
            v-model="projectForm.selectionTimes"
            :disabled="correctingPublishedProject"
            type="datetimerange"
            value-format="YYYY-MM-DDTHH:mm:ss"
            :range-separator="t('experimentsTemplate.to')"
            :start-placeholder="t('experimentsTemplate.bookingStarts')"
            :end-placeholder="t('experimentsTemplate.bookingEnds')"
          />
          <small class="form-help">{{
            t(
              "experimentsTemplate.studentsCanBookOneActiveSessionDuringThisPeriodAndMayBookAgainIfTheyWithdrawOrTheSessionIsCancelled",
            )
          }}</small>
        </el-form-item>
      </div>

      <div class="form-section">
        <header>
          <span>{{ t('displayLabels.brief') }}</span
          ><b>{{
            t("experimentsTemplate.describeWhatStudentsShouldComplete")
          }}</b>
        </header>
        <el-form-item :label="t('experimentsTemplate.labContent')">
          <el-input
            v-model="projectForm.description"
            type="textarea"
            :rows="3"
            maxlength="1000"
            show-word-limit
            :placeholder="
              t(
                'experimentsTemplate.describeLabObjectivesTasksAndDeliverables',
              )
            "
          />
        </el-form-item>
        <el-form-item
          :label="
            t('experimentsTemplate.attendanceAndPreparationRequirements')
          "
        >
          <el-input
            v-model="projectForm.requirements"
            type="textarea"
            :rows="2"
            maxlength="1000"
            show-word-limit
            :placeholder="
              t(
                'experimentsTemplate.eGMaterialsSoftwareInstallationOrGroupingRequirements',
              )
            "
          />
        </el-form-item>
      </div>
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
.grouped-task-picker {
  display: grid;
  gap: 10px;
  max-height: 310px;
  overflow: auto;
  padding: 10px;
  border: 1px solid #d8e3e8;
  background: var(--surface);
}
.task-option-filters {
  display: grid;
  grid-template-columns: minmax(150px, 1fr) minmax(180px, 1.2fr) auto;
  gap: 8px;
}
.task-picker-course {
  overflow: hidden;
  border: 1px solid #e0e8eb;
}
.task-picker-course header {
  display: flex;
  align-items: baseline;
  gap: 8px;
  padding: 8px 10px;
  background: #f3f7f8;
}
.task-picker-course header span {
  color: #738994;
  font:
    700 10px/1 Consolas,
    monospace;
}
.task-picker-course header b {
  color: #314f60;
  font-size: 12px;
}
.task-picker-course > div {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(210px, 1fr));
  gap: 2px 12px;
  padding: 8px 10px;
}
.task-picker-course :deep(.el-checkbox) {
  height: auto;
  margin-right: 0;
  white-space: normal;
}
.task-picker-course :deep(.el-checkbox__label) {
  display: inline-flex;
  gap: 6px;
  min-width: 0;
  color: #536b78;
  font-size: 12px;
}
.task-picker-course :deep(.el-checkbox__label b) {
  flex: 0 0 auto;
  color: #284757;
}
.form-help {
  display: block;
  margin-top: 7px;
  color: var(--muted);
  line-height: 1.5;
}
.form-section {
  padding: 14px 15px 1px;
  border: 1px solid var(--line);
  background: var(--surface-muted);
}
.form-section > header {
  display: flex;
  align-items: baseline;
  gap: 9px;
  margin-bottom: 13px;
}
.form-section > header span {
  color: var(--lab-teal);
  font:
    700 10px/1 Consolas,
    monospace;
  letter-spacing: 0.08em;
}
.form-section > header b {
  color: var(--lab-ink);
  font-size: 14px;
}
.mode-choice {
  display: grid;
  grid-template-columns: 1fr 1fr;
  margin-bottom: 16px;
}
.mode-choice :deep(.el-radio-button__inner) {
  display: grid;
  gap: 5px;
  width: 100%;
  padding: 13px;
}
.mode-choice b {
  font-size: 13px;
}
.mode-choice small {
  font-size: 10px;
  font-weight: 400;
}
.mobile-project-cards {
  display: none;
}
@media (max-width: 760px) {
  .mode-choice {
    grid-template-columns: 1fr;
  }
}
</style>
