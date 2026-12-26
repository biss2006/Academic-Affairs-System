<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { computed, ref } from "vue";
import { ElTableColumn } from "element-plus";
import { Check } from "@element-plus/icons-vue";
import type { LabSession, StudentProject, SessionTime } from "../types/sessions";

const StudentColumn = ElTableColumn<StudentProject>;
const { t } = useI18n();
const props = defineProps<{
  projects: StudentProject[];
  reload: () => Promise<void>;
  formatSessionTime: (session: SessionTime) => string;
  modeMeta: Record<string, { label: string; note: string }>;
  statusLabels: Record<string, string>;
}>();
const busy = ref(false);
const bookedSessions = computed(() => new Map(props.projects.map(project => [
  project.id, project.sessions.find(session => session.id === project.myBooking?.experimentSessionId),
])));

function canBook(project: StudentProject, session: LabSession) {
  return !busy.value && project.status === "Published" &&
    project.teachingTaskStatus === "Published" && !project.myBooking && session.remainingCount > 0;
}

async function book(project: StudentProject, session: LabSession) {
  if (!canBook(project, session)) return;
  busy.value = true;
  try {
    await ElMessageBox.confirm(
      `${props.formatSessionTime(session)} · ${session.campusName} ${session.buildingName} ${session.classroomName}`,
      t("experimentsScript.bookTitle", { name: project.name }),
      {
        confirmButtonText: t("experimentsScript.confirmBooking"),
        cancelButtonText: t("experimentsScript.notNow2"),
        type: "info",
      },
    );
    await http.post(`/experiments/sessions/${session.id}/book`);
    ElMessage.success(t("experimentsScript.labSessionBooked"));
    await props.reload();
  } catch (error) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    busy.value = false;
  }
}

async function cancelBooking(project: StudentProject) {
  if (!project.myBooking || busy.value) return;
  busy.value = true;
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
    await props.reload();
  } catch (error) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    busy.value = false;
  }
}

function sessionTagType(session: LabSession) {
  const remaining = session.capacity - session.reservedCount;
  if (remaining <= 0) return "danger";
  if (remaining <= Math.max(2, Math.floor(session.capacity * 0.2)))
    return "warning";
  return "success";
}
function bookedTime(projectId: string) {
  const session = bookedSessions.value.get(projectId);
  return session ? props.formatSessionTime(session) : "";
}
</script>

<template>
  <el-table
    :data="projects"
    class="project-table student-project-table desktop-project-table"
    size="small"
  >
    <StudentColumn type="expand" width="44">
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
    </StudentColumn>
    <StudentColumn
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
    </StudentColumn>
    <StudentColumn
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
          v-else-if="row.myBooking && bookedSessions.get(row.id)"
          class="table-schedule is-booked"
        >
          <b>{{ bookedTime(row.id) }}</b>
          <small
            >{{ bookedSessions.get(row.id)?.campusName }} ·
            {{ bookedSessions.get(row.id)?.buildingName }}
            {{ bookedSessions.get(row.id)?.classroomName }}</small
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
    </StudentColumn>
    <StudentColumn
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
    </StudentColumn>
    <StudentColumn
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
    </StudentColumn>
    <StudentColumn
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
                  :disabled="!canBook(row, session)"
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
            :disabled="busy" @click="cancelBooking(row)"
            >{{ t("businessLabels.cancel") }}</el-button
          >
        </template>
        <span v-else class="table-muted">{{
          t("experimentsTemplate.noBookingRequired")
        }}</span>
      </template>
    </StudentColumn>
  </el-table>
  <div class="mobile-project-cards">
    <article
      v-for="row in projects"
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
                :disabled="!canBook(row, session)"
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
            :disabled="busy" @click="cancelBooking(row)"
            >{{
              t("classroomReservation.cancelReservation")
            }}</el-button
          >
        </template>
      </div>
    </article>
  </div>
</template>

<style scoped src="../projectTable.css"></style>
<style scoped>
.student-project-table :deep(td.el-table__cell) {
  vertical-align: middle;
}
.student-project-detail {
  display: grid;
  grid-template-columns: repeat(2, minmax(220px, 1fr));
  gap: 7px 20px;
  padding: 11px 18px 13px;
  background: var(--surface-muted);
}
.student-project-detail p {
  margin: 0;
  display: grid;
  grid-template-columns: 70px 1fr;
  gap: 8px;
  color: #5f7682;
  font-size: 11px;
  line-height: 1.55;
}
.student-project-detail b {
  color:var(--ink);
}
.student-session-menu {
  display: grid;
  gap: 7px;
}
.student-session-menu > header {
  display: flex;
  justify-content: space-between;
  gap: 12px;
  padding-bottom: 8px;
  border-bottom: 1px solid #dfe7ea;
}
.student-session-menu > header b {
  color: var(--lab-ink);
  font-size: 12px;
}
.student-session-menu > header span {
  color: #71858e;
  font-size: 10px;
}
.student-session-option {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto auto;
  align-items: center;
  gap: 9px;
  padding: 8px 9px;
  border: 1px solid #e0e7ea;
  background: var(--surface);
}
.student-session-option.is-selected {
  border-color: #79afa5;
  box-shadow: inset 3px 0 0 var(--lab-teal);
  background: #f3faf8;
}
.student-session-option > div {
  display: grid;
  gap: 2px;
  min-width: 0;
}
.student-session-option > div b {
  color:var(--ink);
  font-size: 11px;
}
.student-session-option > div span {
  overflow: hidden;
  color:var(--muted);
  font-size: 10px;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.mobile-project-cards {
  display: none;
}
@media (max-width: 760px) {
  .student-project-detail {
    grid-template-columns: 1fr;
  }
  .desktop-project-table {
    display: none;
  }
  .mobile-project-cards {
    display: grid;
    gap: 1px;
    background: #dce5ea;
  }
  .mobile-project-card {
    padding: 15px 14px;
    background: var(--surface);
  }
  .mobile-project-card > header {
    display: flex;
    align-items: flex-start;
    justify-content: space-between;
    gap: 12px;
  }
  .mobile-project-card > header > div {
    min-width: 0;
  }
  .mobile-project-card > header span {
    color: #68808d;
    font:
      700 10px/1.2 Consolas,
      monospace;
    letter-spacing: 0.06em;
  }
  .mobile-project-card h4 {
    margin: 4px 0 0;
    color: var(--lab-ink);
    font-size: 15px;
    line-height: 1.45;
  }
  .mobile-project-card > p {
    margin: 9px 0 0;
    color:var(--muted);
    font-size: 12px;
    line-height: 1.6;
  }
  .mobile-project-arrangement {
    display: grid;
    gap: 5px;
    margin-top: 13px;
    padding: 11px 12px;
    border-left: 3px solid #a6bbc6;
    background: #f6fafb;
  }
  .mobile-project-arrangement > b {
    color:var(--ink);
    font-size: 12px;
  }
  .mobile-project-arrangement > span {
    color: #405d6c;
    font-size: 12px;
    line-height: 1.5;
  }
  .mobile-project-arrangement > small {
    color: #718792;
    font-size: 11px;
    line-height: 1.45;
  }
  .mobile-session-list {
    display: grid;
    gap: 7px;
    margin-top: 3px;
  }
  .mobile-session-list > article {
    display: grid;
    grid-template-columns: minmax(0, 1fr) auto;
    gap: 8px;
    padding: 9px;
    border: 1px solid #dce6e9;
    background: var(--surface);
  }
  .mobile-session-list > article.is-selected {
    border-color: #69a99d;
    box-shadow: inset 3px 0 0 var(--lab-teal);
  }
  .mobile-session-list > article > div {
    display: grid;
    gap: 3px;
    min-width: 0;
  }
  .mobile-session-list strong {
    color:var(--ink);
    font-size: 12px;
  }
  .mobile-session-list small {
    overflow: hidden;
    color: #718792;
    font-size: 10px;
    line-height: 1.4;
    text-overflow: ellipsis;
    white-space: nowrap;
  }
  .mobile-session-list .el-button {
    grid-column: 2;
    grid-row: 1 / span 2;
    align-self: center;
    min-height: 34px;
  }
  .mobile-session-list .el-tag {
    grid-column: 1;
    width: fit-content;
  }
  .mobile-cancel-booking {
    justify-self: start;
    margin-top: 2px;
  }
}
</style>
