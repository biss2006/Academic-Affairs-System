<script setup lang="ts">
import OfferingRosterDrawer from "../components/OfferingRosterDrawer.vue";
import StudentSelection from "../components/StudentSelection.vue";
import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, reactive, ref } from "vue";
import {
  Clock,
  Plus,
  Refresh,
} from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";
import { useAuthStore } from "../../../stores/auth";
import {
  academicTermLabel,
  academicTermOptionClass,
  defaultAcademicTermId,
} from "../../../utils/academicTerms";

const auth = useAuthStore();
const managerRoles = ["SuperAdmin", "AcademicAdmin", "CollegeAdmin"];
const isManager = computed(
  () => auth.user?.roles.some((role) => managerRoles.includes(role)) ?? false,
);
const canManageRounds = computed(
  () =>
    auth.user?.roles.some((role) =>
      ["SuperAdmin", "AcademicAdmin"].includes(role),
    ) ?? false,
);
const isStudent = computed(
  () => auth.user?.roles.includes("Student") && !isManager.value,
);
const terms = ref<any[]>([]);
const gradeOptions = ref<number[]>([]);
const rounds = ref<any[]>([]);
const selectedRound = ref<any | null>(null);
const offerings = ref<any[]>([]);
const tasks = ref<any[]>([]);
const enrollments = ref<any[]>([]);
const loading = ref(false);
const detailLoading = ref(false);
const roundDialog = ref(false);
const offeringDialog = ref(false);
const rosterDrawer = ref<InstanceType<typeof OfferingRosterDrawer>>();
const editingRoundId = ref("");
const editingOfferingId = ref("");
const previewOfferingId = ref("");
const roundForm = reactive<Record<string, any>>({});
const offeringForm = reactive<Record<string, any>>({});

const statusLabels = computed<Record<string, string>>(() => ({
  Draft: t("courseSelectionScript.draft"),
  Open: t("courseSelectionScript.open"),
  Closed: t("courseSelectionScript.closed2"),
}));
const scopeLabels = computed<Record<string, string>>(() => ({
  All: t("courseSelectionScript.generalEnrollment"),
  RetakeOnly: t("courseSelectionScript.retakesOnly"),
}));
const selectedCredits = computed(() =>
  offerings.value
    .filter((item) => item.enrollmentStatus === "Enrolled")
    .reduce((sum, item) => sum + Number(item.credits), 0),
);
const creditPercent = computed(() => {
  const maximum = Number(selectedRound.value?.maxCredits || 1);
  return Math.min(100, Math.round((selectedCredits.value / maximum) * 100));
});
const selectedCount = computed(
  () =>
    offerings.value.filter((item) => item.enrollmentStatus === "Enrolled")
      .length,
);
const selectableTasks = computed(() => {
  const usedTaskIds = new Set(
    offerings.value
      .filter((item) => item.id !== editingOfferingId.value)
      .map((item) => item.teachingTaskId),
  );
  return tasks.value.filter((item) => !usedTaskIds.has(item.id));
});

function formatDateTime(value: string) {
  if (!value) return "—";
  return new Intl.DateTimeFormat(getDisplayLocale(), {
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  }).format(new Date(value));
}

function roundGradeLabel(round: any) {
  const grades = (round?.eligibleGrades ?? []).map(Number);
  return grades.length
    ? grades
        .map((grade: number) =>
          t("courseSelectionScript.year", { year: grade }),
        )
        .join("、")
    : t("courseSelectionScript.allYears");
}

function roundLimitLabel(round: any) {
  const courseLimit = round?.maxCourseCount
    ? t("courseSelectionScript.courseLimit", { count: round.maxCourseCount })
    : t("courseSelectionScript.noCourseCountLimit");
  return t("courseSelectionScript.round", {
    grades: roundGradeLabel(round),
    limit: courseLimit,
    credits: round.maxCredits,
  });
}

function toPickerValue(value: string) {
  if (!value) return "";
  const date = new Date(value);
  const pad = (number: number) => String(number).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}:00`;
}

function toIso(value: string) {
  return new Date(value.replace(" ", "T")).toISOString();
}

async function loadRounds(keepSelection = true) {
  loading.value = true;
  try {
    rounds.value = (await http.get("/course-selections/rounds")).data;
    const previousId = keepSelection ? selectedRound.value?.id : undefined;
    const preferred =
      rounds.value.find((item) => item.id === previousId) ??
      rounds.value.find((item) => item.isAvailableNow && item.termIsCurrent) ??
      rounds.value.find((item) => item.termIsCurrent) ??
      rounds.value.find((item) => item.isAvailableNow) ??
      rounds.value[0];
    if (preferred) await selectRound(preferred);
    else {
      selectedRound.value = null;
      offerings.value = [];
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    loading.value = false;
  }
}

async function selectRound(round: any) {
  selectedRound.value = round;
  offerings.value = [];
  enrollments.value = [];
  previewOfferingId.value = "";
  detailLoading.value = true;
  try {
    if (isStudent.value) {
      const [optionResponse, enrollmentResponse] = await Promise.all([
        http.get("/course-selections/student/options", {
          params: { roundId: round.id },
        }),
        http.get("/course-selections/student/enrollments", {
          params: { academicTermId: round.academicTermId },
        }),
      ]);
      offerings.value = optionResponse.data.offerings;
      enrollments.value = enrollmentResponse.data;
    } else {
      offerings.value = (
        await http.get(`/course-selections/rounds/${round.id}/offerings`)
      ).data;
      if (round.status === "Draft") await loadTasks(round.academicTermId);
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    detailLoading.value = false;
  }
}

async function loadTasks(academicTermId: string) {
  const { data } = await http.get("/teaching-tasks/options", {
    params: {
      academicTermId,
      status: "Published",
    },
  });
  tasks.value = data;
}

function openRound(round?: any) {
  editingRoundId.value = round?.id ?? "";
  const now = new Date();
  const ends = new Date(now.getTime() + 7 * 86400000);
  const withdrawal = new Date(now.getTime() + 14 * 86400000);
  Object.assign(roundForm, {
    academicTermId: round?.academicTermId ?? defaultAcademicTermId(terms.value),
    name: round?.name ?? "",
    startsAt: round
      ? toPickerValue(round.startsAt)
      : toPickerValue(now.toISOString()),
    endsAt: round
      ? toPickerValue(round.endsAt)
      : toPickerValue(ends.toISOString()),
    withdrawalEndsAt: round
      ? toPickerValue(round.withdrawalEndsAt)
      : toPickerValue(withdrawal.toISOString()),
    maxCredits: round?.maxCredits ?? 30,
    maxCourseCount: round?.maxCourseCount ?? undefined,
    scope: round?.scope ?? "All",
    eligibleGrades: [...(round?.eligibleGrades ?? [])],
    notes: round?.notes ?? "",
  });
  roundDialog.value = true;
}

async function saveRound() {
  if (!roundForm.academicTermId || !roundForm.name?.trim()) {
    ElMessage.warning(
      t("courseSelectionScript.selectATermAndEnterTheRoundName"),
    );
    return;
  }
  try {
    const payload = {
      ...roundForm,
      maxCourseCount: roundForm.maxCourseCount || null,
      eligibleGrades: roundForm.eligibleGrades ?? [],
      startsAt: toIso(roundForm.startsAt),
      endsAt: toIso(roundForm.endsAt),
      withdrawalEndsAt: toIso(roundForm.withdrawalEndsAt),
    };
    if (editingRoundId.value) {
      await http.put(
        `/course-selections/rounds/${editingRoundId.value}`,
        payload,
      );
    } else {
      await http.post("/course-selections/rounds", payload);
    }
    roundDialog.value = false;
    ElMessage.success(
      editingRoundId.value
        ? t("courseSelectionScript.enrollmentRoundUpdated")
        : t("courseSelectionScript.enrollmentRoundDraftCreated"),
    );
    await loadRounds(false);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function deleteRound(round: any) {
  try {
    await ElMessageBox.confirm(
      t("courseSelectionScript.delete", { name: round.name }),
      t("courseSelectionScript.deleteDraft"),
      {
        type: "warning",
      },
    );
    await http.delete(`/course-selections/rounds/${round.id}`);
    await loadRounds(false);
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function openSelection(round: any) {
  try {
    await ElMessageBox.confirm(
      t(
        "courseSelectionScript.openingLocksTheRoundAndClassSettingsStudentsCanEnrollDuringTheConfiguredWindow",
      ),
      t("courseSelectionScript.openEnrollment"),
      {
        type: "warning",
        confirmButtonText: t("courseSelectionScript.confirmOpening"),
        cancelButtonText: t("courseSelectionScript.cancel"),
      },
    );
    await http.post(`/course-selections/rounds/${round.id}/open`);
    ElMessage.success(t("courseSelectionScript.enrollmentRoundOpened"));
    await loadRounds();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function closeSelection(round: any) {
  try {
    await ElMessageBox.confirm(
      t(
        "courseSelectionScript.afterClosingStudentsCannotEnrollOrWithdrawParticipantsWillReceiveTheirFinalResults",
      ),
      t("courseSelectionScript.closeEnrollment"),
      {
        type: "warning",
        confirmButtonText: t("courseSelectionScript.confirmClosing"),
        cancelButtonText: t("courseSelectionScript.cancel"),
      },
    );
    const { data } = await http.post(
      `/course-selections/rounds/${round.id}/close`,
    );
    ElMessage.success(
      t("courseSelectionScript.closed", { count: data.notifiedStudentCount }),
    );
    await loadRounds();
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

function openOffering(offering?: any) {
  editingOfferingId.value = offering?.id ?? "";
  Object.assign(offeringForm, {
    teachingTaskId: offering?.teachingTaskId,
    capacity: offering?.capacity ?? 60,
    isOpenToAll: offering?.isOpenToAll ?? false,
    notes: offering?.notes ?? "",
  });
  offeringDialog.value = true;
}

function onTaskChanged(taskId: string) {
  const task = tasks.value.find((item) => item.id === taskId);
  if (task) offeringForm.capacity = task.capacity;
}

async function saveOffering() {
  if (!offeringForm.teachingTaskId) {
    ElMessage.warning(
      t("courseSelectionScript.selectATeachingClassToAddToEnrollment"),
    );
    return;
  }
  try {
    const base = `/course-selections/rounds/${selectedRound.value.id}/offerings`;
    if (editingOfferingId.value) {
      await http.put(`${base}/${editingOfferingId.value}`, offeringForm);
    } else {
      await http.post(base, offeringForm);
    }
    offeringDialog.value = false;
    ElMessage.success(
      editingOfferingId.value
        ? t("courseSelectionScript.teachingClassSettingsUpdated")
        : t("courseSelectionScript.teachingClassAddedToThisRound"),
    );
    await selectRound(selectedRound.value);
    await loadRounds();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function deleteOffering(offering: any) {
  try {
    await ElMessageBox.confirm(
      t("courseSelectionScript.removeOffering", { name: offering.taskName }),
      t("courseSelectionScript.removeTeachingClass"),
      {
        type: "warning",
      },
    );
    await http.delete(
      `/course-selections/rounds/${selectedRound.value.id}/offerings/${offering.id}`,
    );
    await selectRound(selectedRound.value);
  } catch (error: any) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function refreshRound() {
  if (selectedRound.value) await selectRound(selectedRound.value);
}

onMounted(async () => {
  try {
    if (isManager.value) {
      const [termResponse, optionResponse] = await Promise.all([
        http.get("/base-data/terms"),
        canManageRounds.value
          ? http.get("/course-selections/configuration-options")
          : Promise.resolve({ data: { grades: [] } }),
      ]);
      terms.value = termResponse.data;
      gradeOptions.value = optionResponse.data.grades;
    }
    await loadRounds(false);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
});
</script>

<template>
  <div class="page-stack selection-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.courseRegistration') }}</span>
        <h2>
          {{
            isStudent
              ? t("selectionTemplate.courseSelection")
              : t("dashboard.admin.actions.selections.label")
          }}
        </h2>
        <p v-if="isStudent">
          {{
            t(
              "selectionTemplate.selectCoursesDuringTheOpenWindowCapacityCreditsAndScheduleConflictsAreCheckedInRealTime",
            )
          }}
        </p>
        <p v-else>
          {{
            t(
              "selectionTemplate.setSelectionWindowsOfferTeachingClassesAndMonitorCapacityUsingLiveRosters",
            )
          }}
        </p>
      </div>
      <el-button
        v-if="canManageRounds"
        type="primary"
        :icon="Plus"
        @click="openRound()"
      >
        {{ t("selectionTemplate.newSelectionRound") }}
      </el-button>
      <el-button v-else :icon="Refresh" @click="loadRounds()">{{
        t("selectionTemplate.refreshAvailability")
      }}</el-button>
    </section>

    <section
      v-if="rounds.length"
      class="selection-round-strip"
      v-loading="loading"
    >
      <button
        v-for="round in rounds"
        :key="round.id"
        type="button"
        :class="{
          active: selectedRound?.id === round.id,
          'historical-record': !round.termIsCurrent && !round.termIsArchived,
          'archived-record': round.termIsArchived,
        }"
        @click="selectRound(round)"
      >
        <span>{{ round.termName }}</span>
        <b>{{ round.name }}</b>
        <small
          >{{ formatDateTime(round.startsAt) }} —
          {{ formatDateTime(round.endsAt) }}</small
        >
        <small>{{ roundLimitLabel(round) }}</small>
        <small>{{
          scopeLabels[round.scope] ?? t("selectionTemplate.regularSelection")
        }}</small>
        <i :class="round.status.toLowerCase()">{{
          statusLabels[round.status]
        }}</i>
      </button>
    </section>

    <template v-if="selectedRound">
      <section class="selection-window">
        <div class="window-seal">
          <el-icon><Clock /></el-icon>
          <span>{{
            selectedRound.isAvailableNow
              ? t("selectionTemplate.openNow")
              : statusLabels[selectedRound.status]
          }}</span>
        </div>
        <div class="window-copy">
          <span>{{ t('displayLabels.selectionWindow') }} {{ selectedRound.termName }}</span>
          <h3>{{ selectedRound.name }}</h3>
          <p>
            {{ t("calendar.kinds.course") }}
            {{ formatDateTime(selectedRound.startsAt) }}—{{
              formatDateTime(selectedRound.endsAt)
            }}
            <em>{{
              t("selectionTemplate.withdrawalDeadlineTime", {
                time: formatDateTime(selectedRound.withdrawalEndsAt),
              })
            }}</em>
            <em>{{ roundLimitLabel(selectedRound) }}</em>
            <em>{{
              scopeLabels[selectedRound.scope] ??
              t("selectionTemplate.regularSelection")
            }}</em>
          </p>
        </div>
        <div v-if="isStudent" class="credit-meter">
          <div>
            <span>{{ t("selectionTemplate.selectedCredits") }}</span>
            <b>{{ selectedCredits }}</b>
            <small>/ {{ selectedRound.maxCredits }}</small>
          </div>
          <div class="credit-track">
            <i :style="{ width: `${creditPercent}%` }" />
          </div>
          <p>
            {{
              t("selectionTemplate.selectedMaxCoursesCreditsCreditsRemaining", {
                selected: selectedCount,
                max: selectedRound.maxCourseCount
                  ? ` / ${selectedRound.maxCourseCount}`
                  : "",
                credits: Math.max(
                  0,
                  selectedRound.maxCredits - selectedCredits,
                ),
              })
            }}
          </p>
        </div>
        <div v-else class="round-actions">
          <el-button
            v-if="canManageRounds && selectedRound.status === 'Draft'"
            @click="openRound(selectedRound)"
            >{{ t("selectionTemplate.editRound") }}</el-button
          >
          <el-button
            v-if="canManageRounds && selectedRound.status === 'Draft'"
            type="success"
            @click="openSelection(selectedRound)"
            >{{ t("selectionTemplate.openSelection") }}</el-button
          >
          <el-button
            v-if="canManageRounds && selectedRound.status === 'Open'"
            type="warning"
            @click="closeSelection(selectedRound)"
            >{{ t("selectionTemplate.closeSelection") }}</el-button
          >
          <el-button
            v-if="canManageRounds && selectedRound.status === 'Draft'"
            type="danger"
            plain
            @click="deleteRound(selectedRound)"
            >{{ t("workflowBatch.deleteDraft") }}</el-button
          >
        </div>
      </section>

      <section v-if="isManager" class="data-card" v-loading="detailLoading">
        <div class="selection-ledger-head">
          <div>
            <span>{{ t('displayLabels.offeringLedger') }}</span>
            <h3>{{ t("selectionTemplate.teachingClassesInThisRound") }}</h3>
            <p>
              {{
                t(
                  "selectionTemplate.countTeachingClassesConfigurationLocksAfterOpeningRostersUpdateAsStudentsAddOrDropCourses",
                  { count: offerings.length },
                )
              }}
            </p>
          </div>
          <el-button
            v-if="selectedRound.status === 'Draft'"
            type="primary"
            :icon="Plus"
            @click="openOffering()"
            >{{ t("selectionTemplate.addTeachingClass") }}</el-button
          >
        </div>
        <el-table :data="offerings" class="data-table">
          <el-table-column
            :label="t('batchBusiness.teachingClassCourse')"
            min-width="260"
          >
            <template #default="{ row }">
              <div class="course-name">
                <b>{{ row.taskName }}</b>
                <span
                  >{{ row.taskNumber }} · {{ row.courseCode }}
                  {{ row.courseName }}</span
                >
              </div>
            </template>
          </el-table-column>
          <el-table-column
            :label="t('selectionTemplate.instructorAdministrativeClass')"
            min-width="200"
          >
            <template #default="{ row }">
              <div class="course-name">
                <b>{{
                  row.teacherNames.join(t("academicPlanning.separator")) ||
                  t("selectionTemplate.notAssigned")
                }}</b>
                <span>
                  {{
                    row.isOpenToAll
                      ? t("courseStats.universityStudents")
                      : row.classNames.join(t("academicPlanning.separator"))
                  }}
                  · {{ roundGradeLabel(selectedRound) }}
                </span>
              </div>
            </template>
          </el-table-column>
          <el-table-column
            :label="t('businessLabels.credits')"
            width="75"
            prop="credits"
          />
          <el-table-column
            :label="t('batchBusiness.rosterCapacity')"
            width="145"
          >
            <template #default="{ row }">
              <b class="capacity-number"
                >{{ row.enrolledCount }} / {{ row.capacity }}</b
              >
              <small v-if="row.waitlistedCount" class="waitlist-count">
                {{
                  t("selectionTemplate.countWaitlisted", {
                    count: row.waitlistedCount,
                  })
                }}
              </small>
            </template>
          </el-table-column>
          <el-table-column
            :label="t('businessLabels.actions')"
            width="190"
            fixed="right"
          >
            <template #default="{ row }">
              <el-button link type="primary" @click="rosterDrawer?.showRoster(row.id)">{{
                t("selectionTemplate.manageRoster")
              }}</el-button>
              <el-button
                v-if="selectedRound.status === 'Draft'"
                link
                type="primary"
                @click="openOffering(row)"
                >{{ t("businessLabels.edit") }}</el-button
              >
              <el-button
                v-if="selectedRound.status === 'Draft'"
                link
                type="danger"
                @click="deleteOffering(row)"
                >{{ t("businessLabels.remove") }}</el-button
              >
            </template>
          </el-table-column>
          <template #empty
            ><el-empty
              :description="
                t('batchBusiness.noTeachingClassesAddedToThisRound')
              "
          /></template>
        </el-table>
      </section>

      <StudentSelection
        v-else
        v-model="previewOfferingId"
        :selected-round="selectedRound"
        :offerings="offerings"
        :enrollments="enrollments"
        :selected-credits="selectedCredits"
        :selected-count="selectedCount"
        :detail-loading="detailLoading"
        :refresh-round="refreshRound"
      />
    </template>

    <el-empty
      v-else-if="!loading"
      :description="t('batchBusiness.noCourseSelectionRounds')"
    />

    <el-dialog
      v-model="roundDialog"
      :title="
        editingRoundId
          ? t('selectionTemplate.editSelectionRound')
          : t('selectionTemplate.newSelectionRound')
      "
      width="720px"
    >
      <el-form label-position="top">
        <div class="form-grid">
          <el-form-item :label="t('batchBusiness.offeringTerm')" required>
            <el-select v-model="roundForm.academicTermId">
              <el-option
                v-for="term in terms"
                :key="term.id"
                :label="academicTermLabel(term)"
                :value="term.id"
                :class="academicTermOptionClass(term)"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('businessLabels.batchName')" required>
            <el-input
              v-model="roundForm.name"
              :placeholder="
                t('selectionTemplate.forExampleFirstSelectionRound')
              "
            />
          </el-form-item>
        </div>
        <el-form-item :label="t('batchBusiness.selectionType')" required>
          <el-radio-group v-model="roundForm.scope">
            <el-radio value="All">{{
              t("selectionTemplate.regularSelection")
            }}</el-radio>
            <el-radio value="RetakeOnly">{{
              t("selectionTemplate.retakeOnly")
            }}</el-radio>
          </el-radio-group>
          <div class="form-hint">
            {{
              t(
                "selectionTemplate.retakeOnlyRoundsOpenAndCloseOnTheirOwnScheduleAndAreVisibleOnlyToStudentsWhoPreviouslyFailedAndHaveNotYetPassed",
              )
            }}
          </div>
        </el-form-item>
        <div class="form-grid">
          <el-form-item :label="t('batchBusiness.selectionStartTime')" required>
            <el-date-picker
              v-model="roundForm.startsAt"
              type="datetime"
              value-format="YYYY-MM-DD HH:mm:ss"
            />
          </el-form-item>
          <el-form-item :label="t('batchBusiness.selectionEndTime')" required>
            <el-date-picker
              v-model="roundForm.endsAt"
              type="datetime"
              value-format="YYYY-MM-DD HH:mm:ss"
            />
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item
            :label="t('batchBusiness.courseWithdrawalDeadline')"
            required
          >
            <el-date-picker
              v-model="roundForm.withdrawalEndsAt"
              type="datetime"
              value-format="YYYY-MM-DD HH:mm:ss"
            />
          </el-form-item>
          <el-form-item :label="t('batchBusiness.creditLimitForThisRound')">
            <el-input-number
              v-model="roundForm.maxCredits"
              :min="0.5"
              :max="99"
              :step="0.5"
            />
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item :label="t('equivalency.grade')">
            <el-select
              v-model="roundForm.eligibleGrades"
              multiple
              collapse-tags
              collapse-tags-tooltip
              clearable
              :placeholder="t('batchBusiness.leaveEmptyForAllEnrollmentYears')"
            >
              <el-option
                v-for="grade in gradeOptions"
                :key="grade"
                :label="t('selectionTemplate.enrolledYear', { year: grade })"
                :value="grade"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('batchBusiness.maximumCourses')">
            <el-input-number
              v-model="roundForm.maxCourseCount"
              :min="1"
              :max="100"
              :placeholder="t('batchBusiness.noLimit')"
            />
          </el-form-item>
        </div>
        <el-alert
          type="info"
          :closable="false"
          :title="
            t(
              'selectionTemplate.eligibleEnrollmentYearsRestrictRoundVisibilitySelfSelectionWaitlistsAdministrativeEnrollmentAndAutomaticPromotionLeaveEmptyForAllYears',
            )
          "
        />
        <el-form-item :label="t('businessLabels.description')">
          <el-input v-model="roundForm.notes" type="textarea" :rows="3" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="roundDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="primary" @click="saveRound">{{
          t("workflowBatch.saveDraft")
        }}</el-button>
      </template>
    </el-dialog>

    <el-dialog
      v-model="offeringDialog"
      :title="
        editingOfferingId
          ? t('selectionTemplate.editTeachingClassConfiguration')
          : t('selectionTemplate.addTeachingClass')
      "
      width="620px"
    >
      <el-form label-position="top">
        <el-form-item
          :label="t('batchBusiness.publishedTeachingClasses')"
          required
        >
          <el-select
            v-model="offeringForm.teachingTaskId"
            filterable
            @change="onTaskChanged"
          >
            <el-option
              v-for="task in selectableTasks"
              :key="task.id"
              :label="`${task.taskNumber} · ${task.courseCode} ${task.courseName}${task.schedulingMode === 'Flexible' ? t('selectionTemplate.flexible') : ''}`"
              :value="task.id"
            />
          </el-select>
        </el-form-item>
        <div class="form-grid compact">
          <el-form-item :label="t('batchBusiness.selectionCapacity')">
            <el-input-number v-model="offeringForm.capacity" :min="1" />
          </el-form-item>
          <el-form-item :label="t('batchBusiness.eligibleStudents')">
            <el-switch
              v-model="offeringForm.isOpenToAll"
              :active-text="t('courseStats.universityStudents')"
              :inactive-text="
                t('selectionTemplate.classesAssociatedWithTheTeachingTask')
              "
            />
          </el-form-item>
        </div>
        <el-form-item :label="t('businessLabels.description')">
          <el-input v-model="offeringForm.notes" type="textarea" :rows="2" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="offeringDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="primary" @click="saveOffering">{{
          t("businessLabels.save")
        }}</el-button>
      </template>
    </el-dialog>

    <OfferingRosterDrawer
      v-if="isManager"
      ref="rosterDrawer"
      :format-date-time="formatDateTime"
      :refresh-round="refreshRound"
    />
  </div>
</template>

<style scoped>
.waitlist-count {
  display: block;
  margin-top: 3px;
  color: #b7791f;
}
</style>
