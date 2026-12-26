<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { computed, reactive, ref } from "vue";
import type { SessionProject } from "../types/sessions";

const props = defineProps<{
  projects: SessionProject[];
  periods: { academicTermId: string; periodNumber: number; name: string; startsAt: string; endsAt: string }[];
  experimentClassrooms: { id: string; campusName: string; buildingName: string; name: string; capacity: number }[];
  instructorsForProject: (id: string) => { teacherId: string; teacherNumber: string; teacherName: string }[];
}>();
const emit = defineEmits<{ saved: [] }>();
const { t } = useI18n();
const saving = ref(false);
const sessionDialog = ref(false);
const selectedProject = ref<SessionProject | null>(null);
const sessionForm = reactive({
  classroomId: "",
  sessionDate: "",
  startPeriod: undefined as number | undefined,
  periodCount: 2,
  capacity: 30,
  notes: "",
  instructorTeacherIds: [] as string[],
});

const activePeriods = computed(() =>
  props.periods.filter(
    (period) =>
      !selectedProject.value ||
      period.academicTermId === selectedProject.value.academicTermId,
  ),
);
function instructorsForSelectedProject() {
  return selectedProject.value
    ? props.instructorsForProject(selectedProject.value.id)
    : [];
}

function openSession(id: string) {
  const project = props.projects.find(item => item.id === id);
  if (!project || saving.value) return;
  selectedProject.value = project;
  const firstPeriod = props.periods.find(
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
  if (saving.value) return;
  saving.value = true;
  try {
    await http.post(
      `/experiments/${selectedProject.value.id}/sessions`,
      sessionForm,
    );
    sessionDialog.value = false;
    ElMessage.success(t("experimentsScript.labSessionScheduled"));
    emit("saved");
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}


defineExpose({ openSession });
</script>

<template>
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
      <el-button type="primary" :loading="saving" @click="saveSession">{{
        t("experimentsTemplate.saveSession")
      }}</el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.experiment-form {
  display: grid;
  gap: 13px;
}
</style>
