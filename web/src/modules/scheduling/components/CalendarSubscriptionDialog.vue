<script setup lang="ts">
import { ref } from "vue";
import { useI18n } from "vue-i18n";
import { Calendar, CopyDocument, Download, RefreshRight, SwitchButton } from "@element-plus/icons-vue";
import { downloadApiFile } from "../../../api/excel";
import http, { apiErrorMessage } from "../../../api/http";

interface CalendarSubscription {
  isEnabled: boolean;
  feedPath?: string;
  feedUrl?: string;
  webcalUrl?: string;
}

const { t } = useI18n();
const calendarDialogVisible = ref(false);
const calendarLoading = ref(false);
const calendarActionLoading = ref(false);
const calendarSubscription = ref<CalendarSubscription | null>(null);

async function openCalendarSubscription() {
  calendarDialogVisible.value = true;
  calendarLoading.value = true;
  try {
    calendarSubscription.value = normalizeCalendarSubscription(
      (await http.get("/timetables/mine/calendar-subscription")).data,
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    calendarLoading.value = false;
  }
}

async function enableCalendarSubscription() {
  calendarActionLoading.value = true;
  try {
    calendarSubscription.value = normalizeCalendarSubscription(
      (await http.post("/timetables/mine/calendar-subscription")).data,
    );
    ElMessage.success(
      t("attendanceBatch.personalTeachingCalendarSubscriptionEnabled"),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    calendarActionLoading.value = false;
  }
}

async function rotateCalendarSubscription() {
  try {
    await ElMessageBox.confirm(
      t(
        "timetableScript.resettingImmediatelyInvalidatesTheOldCalendarURLResubscribeWithTheNewURL",
      ),
      t("timetableScript.resetSubscriptionURL"),
      {
        type: "warning",
        confirmButtonText: t("timetableScript.confirmReset"),
        cancelButtonText: t("timetableScript.cancel"),
      },
    );
  } catch {
    return;
  }
  calendarActionLoading.value = true;
  try {
    calendarSubscription.value = normalizeCalendarSubscription(
      (await http.post("/timetables/mine/calendar-subscription/rotate")).data,
    );
    ElMessage.success(t("attendanceBatch.subscriptionURLReset"));
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    calendarActionLoading.value = false;
  }
}

async function disableCalendarSubscription() {
  try {
    await ElMessageBox.confirm(
      t(
        "timetableScript.afterDeactivationCalendarClientsCanNoLongerRetrieveTeachingSchedulesFromThisURL",
      ),
      t("timetableScript.deactivateCalendarSubscription"),
      {
        type: "warning",
        confirmButtonText: t("timetableScript.confirmDeactivation"),
        cancelButtonText: t("timetableScript.cancel"),
      },
    );
  } catch {
    return;
  }
  calendarActionLoading.value = true;
  try {
    await http.delete("/timetables/mine/calendar-subscription");
    calendarSubscription.value = { isEnabled: false };
    ElMessage.success(
      t("attendanceBatch.personalTeachingCalendarSubscriptionDisabled"),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    calendarActionLoading.value = false;
  }
}

async function copyCalendarUrl() {
  const value = calendarSubscription.value?.feedUrl;
  if (!value) return;
  try {
    if (navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(value);
    } else {
      const input = document.createElement("textarea");
      input.value = value;
      input.style.position = "fixed";
      input.style.opacity = "0";
      document.body.appendChild(input);
      input.select();
      document.execCommand("copy");
      input.remove();
    }
    ElMessage.success(t("attendanceBatch.subscriptionURLCopied"));
  } catch {
    ElMessage.error(
      t("attendanceBatch.copyFailedSelectTheSubscriptionURLManually"),
    );
  }
}

function openCalendarClient() {
  const value = calendarSubscription.value?.webcalUrl;
  if (value) window.location.href = value;
}

function normalizeCalendarSubscription(value: CalendarSubscription) {
  if (!value?.feedPath) return value;
  const configuredBase = String(http.defaults.baseURL ?? "/api");
  const publicBase =
    import.meta.env.VITE_PUBLIC_BASE_URL ?? window.location.origin;
  const apiBase = new URL(
    configuredBase.endsWith("/") ? configuredBase : `${configuredBase}/`,
    publicBase,
  );
  const feedUrl = new URL(value.feedPath, apiBase).toString();
  return {
    ...value,
    feedUrl,
    webcalUrl: feedUrl.replace(/^https?:\/\//i, "webcal://"),
  };
}

async function downloadCalendarSnapshot() {
  try {
    await downloadApiFile(
      "/timetables/mine/calendar.ics",
      t("timetableScript.calendar"),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

defineExpose({ openCalendarSubscription });
</script>

<template>
  <el-dialog
    v-model="calendarDialogVisible"
    :title="t('attendanceBatch.personalTeachingCalendarSubscription')"
    width="640px"
    class="calendar-subscription-dialog"
  >
    <div v-loading="calendarLoading" class="calendar-subscription">
      <template v-if="calendarSubscription?.isEnabled">
        <div class="calendar-status active">
          <span>{{ t("attendanceBatch.liveChanges") }}</span>
          <div>
            <strong>{{ t("attendanceBatch.subscriptionEnabled") }}</strong>
            <small>{{
              t(
                "attendanceBatch.calendarClientsUpdateTimetableExamAndLabChangesAtTheNextSync",
              )
            }}</small>
          </div>
        </div>

        <div class="calendar-url-field">
          <label>{{ t("attendanceBatch.subscriptionURL") }}</label>
          <el-input :model-value="calendarSubscription.feedUrl" readonly>
            <template #append>
              <el-button
                :icon="CopyDocument"
                :aria-label="t('attendanceBatch.copySubscriptionURL')"
                @click="copyCalendarUrl"
              />
            </template>
          </el-input>
          <small>{{
            t("attendanceBatch.thisURLActsAsAnAccessKeyDoNotShareItPublicly")
          }}</small>
        </div>

        <div class="calendar-actions">
          <el-button
            type="primary"
            :icon="Calendar"
            @click="openCalendarClient"
          >
            {{ t("attendanceBatch.subscribeInACalendarApp") }}
          </el-button>
          <el-button :icon="Download" @click="downloadCalendarSnapshot">
            {{ t("attendanceBatch.downloadOneTimeICS") }}
          </el-button>
        </div>

        <div class="calendar-security-actions">
          <el-button
            :icon="RefreshRight"
            :loading="calendarActionLoading"
            @click="rotateCalendarSubscription"
            >{{ t("attendanceBatch.resetURL") }}</el-button
          >
          <el-button
            type="danger"
            plain
            :icon="SwitchButton"
            :loading="calendarActionLoading"
            @click="disableCalendarSubscription"
            >{{ t("attendanceBatch.disableSubscription") }}</el-button
          >
        </div>
      </template>

      <template v-else-if="calendarSubscription">
        <div class="calendar-status">
          <span>{{ t("attendanceBatch.personalCalendar") }}</span>
          <div>
            <strong>{{
              t("attendanceBatch.syncTeachingSchedulesToYourCalendar")
            }}</strong>
            <small>{{
              t(
                "attendanceBatch.enablingCreatesAPersonalSubscriptionURLThatCanBeResetOrDisabledAtAnyTime",
              )
            }}</small>
          </div>
        </div>
        <el-button
          type="primary"
          :icon="Calendar"
          :loading="calendarActionLoading"
          @click="enableCalendarSubscription"
          >{{
            t("attendanceBatch.enablePersonalCalendarSubscription")
          }}</el-button
        >
        <el-button :icon="Download" @click="downloadCalendarSnapshot">
          {{ t("attendanceBatch.downloadOneTimeICSOnly") }}
        </el-button>
      </template>

      <div class="calendar-coverage">
        <strong>{{ t("attendanceBatch.automaticallySynchronized") }}</strong>
        <ul>
          <li>
            {{
              t(
                "attendanceBatch.publishedRegularClassesAndTheLatestAdjustments",
              )
            }}
          </li>
          <li>
            {{
              t(
                "attendanceBatch.studentExamsAndMakeupExamsTeacherClassesAndInvigilation",
              )
            }}
          </li>
          <li>
            {{
              t(
                "attendanceBatch.centralizedLabsAndTheStudentSBookedSelfScheduledLabs",
              )
            }}
          </li>
          <li>
            {{
              t(
                "attendanceBatch.flexibleCoursesGenerateAnAllDayReminderOnTheFirstDayOfTerm",
              )
            }}
          </li>
        </ul>
        <p>
          {{
            t(
              "timetableTemplate.subscribeDirectlyInAppleCalendarOrCopyTheURLAndAddItInGoogleCalendarOrOutlookCrossDeviceSyncRequiresAPubliclyAccessibleHTTPSService",
            )
          }}
        </p>
      </div>
    </div>
  </el-dialog>
</template>

<style scoped>
.calendar-subscription {
  min-height: 180px;
  display: grid;
  gap: 18px;
}
:global(.calendar-subscription-dialog) {
  max-width: calc(100vw - 24px);
}
.calendar-status {
  padding: 17px 18px;
  display: grid;
  grid-template-columns: 105px 1fr;
  gap: 18px;
  border: 1px solid var(--line);
  border-left: 4px solid #7890a4;
  background: var(--surface-muted);
}
.calendar-status.active {
  border-left-color: #27806e;
  background: #f3faf7;
}
.calendar-status > span {
  color: #637d92;
  font:
    700 10px/1.4 Consolas,
    monospace;
  letter-spacing: 0.08em;
}
.calendar-status.active > span {
  color: #277866;
}
.calendar-status > div {
  display: grid;
  gap: 5px;
}
.calendar-status strong {
  color:var(--ink);
}
.calendar-status small {
  color:var(--muted);
  line-height: 1.6;
}
.calendar-url-field {
  display: grid;
  gap: 8px;
}
.calendar-url-field label,
.calendar-coverage > strong {
  color: #314c62;
  font-size: 13px;
  font-weight: 700;
}
.calendar-url-field small {
  color: #a36922;
}
.calendar-actions,
.calendar-security-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
}
.calendar-security-actions {
  padding-top: 16px;
  border-top: 1px solid #e2e8ed;
}
.calendar-coverage {
  padding: 16px 18px;
  border: 1px solid var(--line);
  background: var(--surface-muted);
}
.calendar-coverage ul {
  margin: 10px 0;
  padding-left: 20px;
  color: #526b7d;
  line-height: 1.8;
  font-size: 13px;
}
.calendar-coverage p {
  margin: 0;
  color: #788895;
  font-size: 12px;
  line-height: 1.7;
}
@media (max-width: 760px) {
  :global(.calendar-subscription-dialog) {
    margin-top: 4vh;
  }
  .calendar-status {
    grid-template-columns: 1fr;
    gap: 7px;
  }
  .calendar-actions,
  .calendar-security-actions {
    display: grid;
    grid-template-columns: 1fr;
  }
  .calendar-actions .el-button,
  .calendar-security-actions .el-button {
    width: 100%;
    margin-left: 0;
  }
}
</style>
