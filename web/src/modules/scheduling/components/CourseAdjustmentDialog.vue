<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed, reactive, ref } from "vue";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();
const props = defineProps<{ tasks: any[]; weekdayLabel: (day: number) => string }>();
const emit = defineEmits<{ created: [] }>();
const dialog = ref(false);
const sessionOptions = ref<any[]>([]);
const classrooms = ref<any[]>([]);
const periods = ref<any[]>([]);
const hasConfiguredPeriods = ref(false);
const sessionTask = ref<any>(null);
const sessionLoading = ref(false);
const creating = ref(false);
const substituteTeachers = ref<{ id: string; name: string; teacherNumber: string }[]>([]);
const substituteTeachersLoading = ref(false);
let sessionRequest = 0;
const form = reactive({
  teachingTaskId: undefined as string | undefined,
  sourceKey: undefined as string | undefined,
  type: "Reschedule" as string,
  reason: "",
  submit: true,
  targetDate: "" as string,
  startPeriod: undefined as number | undefined,
  classroomId: undefined as string | undefined,
  substituteTeacherId: undefined as string | undefined,
});

const sourceRequired = computed(() =>
  ["Reschedule", "Cancel", "Makeup"].includes(form.type),
);
const selectedSession = computed(() =>
  sessionOptions.value.find((item) => sessionKey(item) === form.sourceKey),
);

const periodOptions = computed(() => {
  const duration = selectedSession.value?.periodCount ?? 1;
  if (hasConfiguredPeriods.value) {
    const enabled = new Set(periods.value.map((item) => item.periodNumber));
    return periods.value.filter((item) =>
      Array.from({ length: duration }, (_, offset) => item.periodNumber + offset)
        .every((period) => enabled.has(period)),
    ).map((item) => ({
      value: item.periodNumber,
      label: t("adjustmentBatch.periodNumberNameStartEnd", {
        number: item.periodNumber,
        name: item.name,
        start: item.startsAt,
        end: item.endsAt,
      }),
    }));
  }
  return Array.from({ length: Math.max(0, 13 - duration) }, (_, i) => ({
    value: i + 1,
    label: t("adjustmentBatch.periodNumber", { number: i + 1 }),
  }));
});

function sessionKey(session: any) {
  return `${session.scheduleEntryId}:${session.week}`;
}

function sessionLabel(session: any) {
  const end = session.startPeriod + session.periodCount - 1;
  const room = session.classroomName
    ? ` · ${session.buildingName ?? ""}${session.classroomName}`
    : ` · ${t("adjustmentBatch.noFixedClassroom")}`;
  return t("adjustmentBatch.weekWeekDateDayPeriodsStartEndRoom", {
    week: session.week,
    date: session.date,
    day: props.weekdayLabel(session.dayOfWeek),
    start: session.startPeriod,
    end,
    room,
  });
}

function openCreate() {
  Object.assign(form, {
    teachingTaskId: undefined,
    sourceKey: undefined,
    type: "Reschedule",
    reason: "",
    submit: true,
    targetDate: "",
    startPeriod: undefined,
    classroomId: undefined,
    substituteTeacherId: undefined,
  });
  dialog.value = true;
  void loadSessionOptions();
}

async function loadSessionOptions() {
  const request = ++sessionRequest;
  sessionOptions.value = [];
  classrooms.value = [];
  periods.value = [];
  hasConfiguredPeriods.value = false;
  sessionTask.value = null;
  form.sourceKey = undefined;
  changeTarget();
  sessionLoading.value = false;
  if (!form.teachingTaskId || !sourceRequired.value) return;
  sessionLoading.value = true;
  try {
    const data = (
      await http.get(
        `/course-adjustments/tasks/${form.teachingTaskId}/session-options`,
      )
    ).data;
    if (request !== sessionRequest) return;
    sessionTask.value = data.task;
    sessionOptions.value = data.sessions;
    classrooms.value = data.classrooms;
    periods.value = data.periods;
    hasConfiguredPeriods.value = data.hasConfiguredPeriods;
  } catch (error) {
    if (request === sessionRequest) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (request === sessionRequest) sessionLoading.value = false;
  }
}

function selectSession() {
  if (!periodOptions.value.some((option) => option.value === form.startPeriod))
    form.startPeriod = undefined;
}

async function submit() {
  if (creating.value || sessionLoading.value) return;
  if (!form.teachingTaskId) {
    ElMessage.warning(t("adjustmentBatch.selectATeachingClass"));
    return;
  }
  if (sourceRequired.value && !selectedSession.value) {
    ElMessage.warning(t("adjustmentBatch.selectTheOriginalClassSession"));
    return;
  }
  if (selectedSession.value?.hasExistingAdjustment) {
    ElMessage.warning(
      t(
        "adjustmentBatch.thisSessionAlreadyHasAnAdjustmentSelectAnotherSession",
      ),
    );
    return;
  }
  if (showTarget(form.type) && !form.targetDate) {
    ElMessage.warning(t("adjustmentBatch.selectATargetDate"));
    return;
  }
  if (showTarget(form.type) && !form.startPeriod) {
    ElMessage.warning(t("adjustmentBatch.selectATargetPeriod"));
    return;
  }
  if (!form.reason.trim()) {
    ElMessage.warning(t("adjustmentBatch.enterAReasonForTheRequest"));
    return;
  }
  if (showSub(form.type) && !form.substituteTeacherId) {
    ElMessage.warning(t("adjustmentBatch.selectASubstituteTeacher"));
    return;
  }
  creating.value = true;
  const sendForReview = form.submit;
  try {
    await http.post("/course-adjustments", {
      teachingTaskId: form.teachingTaskId,
      type: form.type,
      reason: form.reason.trim(),
      submit: sendForReview,
      sourceScheduleEntryId: sourceRequired.value ? selectedSession.value?.scheduleEntryId : undefined,
      sourceWeek: sourceRequired.value ? selectedSession.value?.week : undefined,
      targetDate: showTarget(form.type) ? form.targetDate : undefined,
      startPeriod: showTarget(form.type) ? form.startPeriod : undefined,
      classroomId: showTarget(form.type) ? form.classroomId || undefined : undefined,
      substituteTeacherId: showSub(form.type) ? form.substituteTeacherId : undefined,
    });
    dialog.value = false;
    ElMessage.success(t(sendForReview ? "adjustmentBatch.requestSubmitted" : "adjustmentBatch.draftSaved"));
    emit("created");
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    creating.value = false;
  }
}

async function loadSubstituteTeachers() {
  if (substituteTeachersLoading.value) return;
  substituteTeachersLoading.value = true;
  try {
    substituteTeachers.value = (await http.get("/course-adjustments/substitute-teacher-options")).data;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    substituteTeachersLoading.value = false;
  }
}

function changeType() {
  changeTarget();
  form.substituteTeacherId = undefined;
  if (showSub(form.type)) {
    void loadSubstituteTeachers();
    void loadSessionOptions();
  } else if (form.teachingTaskId && !sessionTask.value && !sessionLoading.value)
    void loadSessionOptions();
}

function changeTarget() {
  form.targetDate = "";
  form.startPeriod = undefined;
  form.classroomId = undefined;
}
function showTarget(type: string) {
  return type === "Reschedule" || type === "Makeup";
}
function showSub(type: string) {
  return type === "Substitute";
}

defineExpose({ open: openCreate });
</script>

<template>
  <el-dialog
    v-model="dialog"
    :title="t('adjustmentBatch.requestASingleClassAdjustment')"
    width="760px"
    top="4vh"
    class="adjustment-dialog"
    :close-on-click-modal="!creating"
    :close-on-press-escape="!creating"
    :show-close="!creating"
  >
    <el-form label-position="top" class="adjustment-form">
      <section class="adjustment-step">
        <header>
          <b>1</b>
          <div>
            <h3>{{ t("adjustmentBatch.selectAdjustmentType") }}</h3>
            <p v-if="sourceRequired">
              {{
                t("adjustmentBatch.eachRequestAppliesToOneSpecificSession")
              }}
            </p>
          </div>
        </header>
        <el-form-item :label="t('statusChanges.type')" required>
          <el-segmented
            v-model="form.type"
            :options="[
              { label: t('adjustmentBatch.reschedule'), value: 'Reschedule' },
              { label: t('adjustmentBatch.cancelClass'), value: 'Cancel' },
              { label: t('adjustmentBatch.makeupClass'), value: 'Makeup' },
              {
                label: t('adjustmentBatch.substituteTeacher'),
                value: 'Substitute',
              },
            ]"
            @change="changeType"
          />
        </el-form-item>
        <el-alert
          :title="
            form.type === 'Reschedule'
              ? t(
                  'adjustmentBatch.moveTheOriginalSessionToADifferentDateAndPeriodTheOriginalTimeIsFreed',
                )
              : form.type === 'Cancel'
                ? t(
                    'adjustmentBatch.cancelOnlyTheSelectedSessionOtherWeeksAreUnaffected',
                  )
                : form.type === 'Makeup'
                  ? t(
                      'adjustmentBatch.keepTheOriginalSessionAndAddAMakeupClass',
                    )
                  : t(
                      'adjustmentBatch.addASubstituteTeacherToTheTeachingClass',
                    )
          "
          type="info"
          :closable="false"
        />
      </section>

      <section class="adjustment-step">
        <header>
          <b>2</b>
          <div>
            <h3>{{ t(sourceRequired ? "adjustmentBatch.selectTheOriginalSession" : "adjustmentBatch.selectATeachingClass") }}</h3>
            <p v-if="sourceRequired">
              {{
                t(
                  "adjustmentBatch.chooseFromThePublishedTimetableInsteadOfEnteringTheWeekAndDayManually",
                )
              }}
            </p>
          </div>
        </header>
        <el-form-item :label="t('adjustmentBatch.teachingClass')" required>
          <el-select
            v-model="form.teachingTaskId"
            filterable
            :placeholder="t('adjustmentBatch.selectATeachingClassYouTeach')"
            @change="loadSessionOptions"
          >
            <el-option
              v-for="t in tasks"
              :key="t.id"
              :label="`${t.taskNumber} · ${t.courseName}`"
              :value="t.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item
          v-if="sourceRequired"
          :label="t('adjustmentBatch.originalSession')"
          required
        >
          <el-select
            v-model="form.sourceKey"
            filterable
            :loading="sessionLoading"
            :placeholder="t('adjustmentBatch.selectAWeekDayAndPeriod')"
            @change="selectSession"
          >
            <el-option
              v-for="session in sessionOptions"
              :key="sessionKey(session)"
              :label="sessionLabel(session)"
              :value="sessionKey(session)"
              :disabled="session.hasExistingAdjustment"
            >
              <span>{{ sessionLabel(session) }}</span>
              <small
                v-if="session.hasExistingAdjustment"
                class="session-used"
                >{{ t("adjustmentBatch.requestExists") }}</small
              >
            </el-option>
          </el-select>
        </el-form-item>
        <el-empty
          v-if="
            form.teachingTaskId &&
            sourceRequired &&
            !sessionLoading &&
            !sessionOptions.length
          "
          :description="
            t(
              'adjustmentBatch.noPublishedSessionsAreAvailableForThisTeachingClass',
            )
          "
          :image-size="56"
        />
      </section>

      <section
        v-if="showTarget(form.type)"
        class="adjustment-step target-step"
      >
        <header>
          <b>3</b>
          <div>
            <h3>
              {{
                form.type === "Reschedule"
                  ? t("adjustmentBatch.scheduleTheRescheduledSession")
                  : t("adjustmentBatch.scheduleTheMakeupSession")
              }}
            </h3>
            <p>
              {{
                t(
                  "adjustmentBatch.theOriginalDurationIsRetainedTeacherClassAndClassroomConflictsAreCheckedDuringReview",
                )
              }}
            </p>
          </div>
        </header>
        <div class="source-target-strip" v-if="selectedSession">
          <div>
            <span>{{ t("adjustmentBatch.originalSession") }}</span
            ><strong>{{ sessionLabel(selectedSession) }}</strong>
          </div>
          <i>→</i>
          <div>
            <span>{{ t("adjustmentBatch.targetSession") }}</span
            ><strong
              >{{ form.targetDate || t("adjustmentBatch.selectADate") }} ·
              {{
                form.startPeriod
                  ? t("adjustmentBatch.fromPeriodNumber", {
                      number: form.startPeriod,
                    })
                  : t("adjustmentBatch.selectAPeriod")
              }}</strong
            >
          </div>
        </div>
        <div class="form-grid two">
          <el-form-item :label="t('adjustmentBatch.targetDate')" required>
            <el-date-picker
              v-model="form.targetDate"
              type="date"
              value-format="YYYY-MM-DD"
              :disabled-date="
                (date: Date) =>
                  sessionTask &&
                  (date < new Date(`${sessionTask.termStartDate}T00:00:00`) ||
                    date > new Date(`${sessionTask.termEndDate}T23:59:59`))
              "
              :placeholder="t('adjustmentBatch.selectADateWithinThisTerm')"
            />
          </el-form-item>
          <el-form-item
            :label="t('adjustmentBatch.targetStartingPeriod')"
            required
          >
            <el-select
              v-model="form.startPeriod"
              :placeholder="t('adjustmentBatch.selectAPeriod2')"
            >
              <el-option
                v-for="o in periodOptions"
                :key="o.value"
                :label="o.label"
                :value="o.value"
              />
            </el-select>
          </el-form-item>
        </div>
        <el-form-item :label="t('adjustmentBatch.targetClassroom')">
          <el-select
            v-model="form.classroomId"
            clearable
            filterable
            :placeholder="
              t('adjustmentBatch.leaveBlankToUseTheOriginalClassroom')
            "
          >
            <el-option
              v-for="room in classrooms"
              :key="room.id"
              :label="`${room.campusName} · ${room.buildingName} ${room.name} · ${t('adjustmentBatch.countPeople', { count: room.capacity })}`"
              :value="room.id"
            />
          </el-select>
        </el-form-item>
      </section>

      <template v-if="showSub(form.type)">
        <section class="adjustment-step">
          <header>
            <b>3</b>
            <div>
              <h3>{{ t("adjustmentBatch.selectASubstituteTeacher") }}</h3>
              <p>
                {{ t("adjustmentBatch.theSubstituteMustBeAnActiveTeacher") }}
              </p>
            </div>
          </header>
          <el-form-item
            :label="t('adjustmentBatch.substituteTeacher3')"
            required
          >
            <el-select
              v-model="form.substituteTeacherId"
              filterable
              :loading="substituteTeachersLoading"
              :placeholder="t('adjustmentBatch.selectASubstituteTeacher')"
              @visible-change="(open: boolean) => {
                if (open && !substituteTeachers.length) loadSubstituteTeachers();
              }"
            >
              <el-option
                v-for="teacher in substituteTeachers"
                :key="teacher.id"
                :label="`${teacher.name} · ${teacher.teacherNumber}`"
                :value="teacher.id"
              />
            </el-select>
          </el-form-item>
        </section>
      </template>

      <el-form-item
        :label="t('adjustmentBatch.reasonForRequest')"
        required
        class="reason-field"
      >
        <el-input
          v-model="form.reason"
          type="textarea"
          :rows="3"
          maxlength="500"
          show-word-limit
          :placeholder="t('adjustmentBatch.explainTheReasonForTheAdjustment')"
        />
      </el-form-item>
      <el-form-item>
        <el-checkbox v-model="form.submit">{{
          t("adjustmentBatch.sendForReviewImmediately")
        }}</el-checkbox>
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button :disabled="creating" @click="dialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" :loading="creating" :disabled="sessionLoading" @click="submit">{{
        t(form.submit ? "statusChanges.submit" : "workflowBatch.saveDraft")
      }}</el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.adjustment-form {
  display: grid;
  gap: 14px;
}
.adjustment-step {
  padding: 16px;
  border: 1px solid var(--line);
  background: var(--surface-muted);
}
.adjustment-step > header {
  display: flex;
  align-items: flex-start;
  gap: 11px;
  margin-bottom: 14px;
}
.adjustment-step > header > b {
  display: grid;
  place-items: center;
  width: 26px;
  height: 26px;
  flex: 0 0 26px;
  color: white;
  background: var(--indigo);
  font:
    700 12px/1 Consolas,
    monospace;
}
.adjustment-step > header h3 {
  margin: 1px 0 3px;
  font-size: 14px;
}
.adjustment-step > header p {
  margin: 0;
  color: var(--muted);
  font-size: 11px;
}
.adjustment-step .el-form-item:last-child {
  margin-bottom: 0;
}
.target-step {
  border-color: #b9d9d4;
  background: #f4faf8;
}
.source-target-strip {
  display: grid;
  grid-template-columns: 1fr 34px 1fr;
  align-items: stretch;
  gap: 8px;
  margin-bottom: 14px;
}
.source-target-strip > div {
  display: grid;
  gap: 5px;
  padding: 11px;
  background: white;
  border: 1px solid #d9e3e6;
}
.source-target-strip span {
  color: var(--muted);
  font-size: 10px;
}
.source-target-strip strong {
  font-size: 11px;
  line-height: 1.55;
}
.source-target-strip > i {
  align-self: center;
  color: var(--teal);
  font:
    700 20px/1 Consolas,
    monospace;
  text-align: center;
}
.session-used {
  float: right;
  color: #b34e48;
}
.reason-field {
  padding: 14px 16px 0;
  border-top: 1px solid var(--line);
}
@media (max-width: 680px) {
  .source-target-strip {
    grid-template-columns: 1fr;
  }
  .source-target-strip > i {
    transform: rotate(90deg);
    padding: 2px;
  }
  .adjustment-step {
    padding: 13px;
  }
}
</style>
