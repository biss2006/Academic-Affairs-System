<script setup lang="ts">
import { ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import { apiErrorMessage } from "../../../api/http";
import { bookForStudents, eligibleStudents, listParticipants } from "../api/sessions";
import type { SessionTime, StudentRow } from "../types/sessions";

const { t } = useI18n();
defineProps<{ formatSessionTime: (session: SessionTime) => string }>();
type Project = { arrangementMode: string };
type Session = SessionTime & { id: string };
const saving = ref(false);
let rosterRequest = 0;
let searchRequest = 0;
const participantsDialog = ref(false);
const participantSession = ref<(Session & { project: Project }) | null>(null);
const participants = ref<StudentRow[]>([]);
const participantsLoading = ref(false);
const proxyBookingDialog = ref(false);
const proxyBookingStudents = ref<StudentRow[]>([]);
const proxyBookingLoading = ref(false);
const proxyBookingKeyword = ref("");
const proxyBookingStudentIds = ref<string[]>([]);
const proxyBookingPage = ref(1);
const proxyBookingPageSize = 20;
const proxyBookingTotal = ref(0);

async function showParticipants(project: Project, session: Session) {
  const request = ++rosterRequest;
  ++searchRequest;
  participantSession.value = { ...session, project };
  participants.value = [];
  participantsDialog.value = true;
  participantsLoading.value = true;
  try {
    const { data } = await listParticipants(session.id);
    if (request === rosterRequest) participants.value = data;
  } catch (error) {
    if (request === rosterRequest) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (request === rosterRequest) participantsLoading.value = false;
  }
}

async function loadProxyBookingStudents(page = proxyBookingPage.value) {
  const session = participantSession.value;
  if (!session) return;
  const request = ++searchRequest;
  proxyBookingPage.value = page;
  proxyBookingStudentIds.value = [];
  proxyBookingStudents.value = [];
  proxyBookingLoading.value = true;
  try {
    const { data } = await eligibleStudents(session.id, proxyBookingKeyword.value, page, proxyBookingPageSize);
    if (request !== searchRequest) return;
    proxyBookingStudents.value = data.items;
    proxyBookingTotal.value = data.total;
  } catch (error) {
    if (request !== searchRequest) return;
    proxyBookingTotal.value = 0;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    if (request === searchRequest) proxyBookingLoading.value = false;
  }
}

async function openProxyBooking() {
  proxyBookingStudentIds.value = [];
  proxyBookingKeyword.value = "";
  proxyBookingPage.value = 1;
  proxyBookingDialog.value = true;
  await loadProxyBookingStudents();
}

async function saveProxyBooking() {
  if (saving.value) return;
  const session = participantSession.value;
  if (!session || !proxyBookingStudentIds.value.length) {
    ElMessage.warning(t("experimentsScript.selectStudentsToBookSessionsFor"));
    return;
  }
  saving.value = true;
  try {
    const { data } = await bookForStudents(session.id, proxyBookingStudentIds.value);
    ElMessage.success(t("experimentsScript.proxy", { count: data.bookedCount }));
    if (participantSession.value !== session) return;
    proxyBookingDialog.value = false;
    if (participantsDialog.value) await showParticipants(session.project, session);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ open: showParticipants });
</script>

<template>
  <el-dialog
    v-model="participantsDialog"
    :title="
      t('experimentsDynamic.participants', {
        label:
          participantSession?.project?.arrangementMode === 'Centralized'
            ? t('experimentsDynamic.expected')
            : t('experimentsDynamic.bookings'),
        time: participantSession ? formatSessionTime(participantSession) : '',
      })
    "
    width="680px"
  >
    <el-table
      v-loading="participantsLoading"
      :data="participants"
      max-height="480"
    >
      <el-table-column
        prop="studentNumber"
        :label="t('businessLabels.studentNumber')"
        min-width="130"
      />
      <el-table-column
        prop="name"
        :label="t('businessLabels.name')"
        min-width="100"
      />
      <el-table-column
        prop="className"
        :label="t('businessLabels.administrativeClass')"
        min-width="160"
      />
      <el-table-column
        :label="t('experimentsTemplate.participationMode')"
        width="110"
      >
        <template #default="{ row }">
          <el-tag
            :type="
              row.participationType === 'Centralized' ? 'primary' : 'success'
            "
            size="small"
            effect="plain"
          >
            {{
              row.participationType === "Centralized"
                ? t("experimentsDynamic.scheduled")
                : t("experimentsDynamic.studentBooking")
            }}
          </el-tag>
        </template>
      </el-table-column>
    </el-table>
    <el-empty
      v-if="!participantsLoading && !participants.length"
      :description="t('experimentsTemplate.noStudentsListed')"
    />
    <template #footer>
      <el-button
        v-if="
          participantSession?.project?.arrangementMode === 'SelfScheduled'
        "
        type="primary"
        @click="openProxyBooking"
        >{{ t("experimentsTemplate.bookOnBehalfOfStudents") }}</el-button
      >
      <el-button @click="participantsDialog = false">{{
        t("businessLabels.close")
      }}</el-button>
    </template>
  </el-dialog>

  <el-dialog
    v-model="proxyBookingDialog"
    :title="t('experimentsTemplate.bookLabSessionsForStudents')"
    width="620px"
  >
    <el-alert
      :title="
        t(
          'experimentsTemplate.teacherBookingsAreNotLimitedByTheStudentBookingWindowButClassMembershipCapacityAndStudentTimetableAndLabConflictsAreStillChecked',
        )
      "
      type="info"
      :closable="false"
      show-icon
    />
    <div class="proxy-booking-search">
      <el-input
        v-model="proxyBookingKeyword"
        clearable
        :placeholder="
          t('batchBusiness.enterStudentNumberNameOrAdministrativeClass')
        "
        @keyup.enter="loadProxyBookingStudents(1)"
      />
      <el-button @click="loadProxyBookingStudents(1)">{{
        t("businessLabels.search")
      }}</el-button>
    </div>
    <el-table
      v-loading="proxyBookingLoading"
      :data="proxyBookingStudents"
      max-height="400"
      @selection-change="
        (rows) => (proxyBookingStudentIds = rows.map((row) => row.studentId))
      "
    >
      <el-table-column type="selection" width="54" />
      <el-table-column
        prop="studentNumber"
        :label="t('businessLabels.studentNumber')"
        min-width="130"
      />
      <el-table-column
        prop="name"
        :label="t('businessLabels.name')"
        min-width="100"
      />
      <el-table-column
        prop="className"
        :label="t('businessLabels.administrativeClass')"
        min-width="180"
      />
    </el-table>
    <el-pagination
      v-if="proxyBookingTotal > proxyBookingPageSize"
      background
      :current-page="proxyBookingPage"
      :page-size="proxyBookingPageSize"
      :total="proxyBookingTotal"
      layout="total, prev, pager, next"
      @current-change="loadProxyBookingStudents"
    />
    <el-empty
      v-if="!proxyBookingLoading && !proxyBookingStudents.length"
      :description="t('experimentsTemplate.noStudentsAvailableForBooking')"
    />
    <template #footer>
      <el-button @click="proxyBookingDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        :loading="saving"
        :disabled="!proxyBookingStudentIds.length || proxyBookingLoading"
        @click="saveProxyBooking"
      >
        {{
          t("experimentsDynamic.confirmProxy", {
            count: proxyBookingStudentIds.length,
          })
        }}
      </el-button>
    </template>
  </el-dialog>
</template>
