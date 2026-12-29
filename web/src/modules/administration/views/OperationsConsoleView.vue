<script setup lang="ts">
import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, reactive, ref } from "vue";
import {
  CircleCheckFilled,
  Refresh,
  WarningFilled,
} from "@element-plus/icons-vue";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import AppUpdateManagementPanel from "../../../components/AppUpdateManagementPanel.vue";
import PerformanceReportPanel from "../../../components/PerformanceReportPanel.vue";
import { useAuthStore } from "../../../stores/auth";

type HealthStatus = "healthy" | "warning" | "unhealthy";

interface HealthComponent {
  key: string;
  label: string;
  status: HealthStatus;
  backend: string;
  latencyMilliseconds?: number;
  detail: string;
}

interface OperationalAlert {
  id: string;
  severity: "critical" | "warning";
  source: string;
  title: string;
  detail: string;
  occurredAt: string;
}

interface BackupArtifact {
  id: string;
  fileName: string;
  provider: string;
  createdAt: string;
  sizeBytes: number;
  sha256: string;
  note?: string;
  lastDrillAt?: string;
  lastDrillSucceeded?: boolean;
  lastDrillDetail?: string;
  lastDrillDurationMilliseconds?: number;
}

interface Summary {
  generatedAt: string;
  health: {
    checkedAt: string;
    overallStatus: HealthStatus;
    components: HealthComponent[];
    backlog?: {
      pending: number;
      publishing: number;
      published: number;
      processing: number;
      expiredLeases: number;
      deferredPending?: number;
      nextRetryAt?: string;
      oldestUnfinishedAgeSeconds?: number;
    };
  };
  counters: {
    auditEvents24Hours: number;
    serverErrors24Hours: number;
    failedJobs7Days: number;
    criticalAlerts: number;
  };
  alerts: OperationalAlert[];
  latestBackup?: BackupArtifact;
}

interface AuditLog {
  id: string;
  userName?: string;
  method: string;
  path: string;
  statusCode: number;
  ipAddress?: string;
  requestId?: string;
  durationMilliseconds: number;
  userAgent?: string;
  errorType?: string;
  createdAt: string;
}

interface FailedJob {
  id: string;
  kind: string;
  kindLabel: string;
  context: string;
  errorMessage: string;
  createdAt: string;
  startedAt?: string;
  completedAt?: string;
  processingAttempts: number;
}

interface PageResult<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
}

interface SwaggerDocumentationSettings {
  isEnabled: boolean;
}

const loading = ref(true);
const auth = useAuthStore();
const canManageOperations = computed(() =>
  auth.hasPermission("system.operations.manage"),
);
const refreshing = ref(false);
const backupBusy = ref(false);
const recoveryBusy = ref(false);
const backlog = computed(() => summary.value?.health.backlog);
const summary = ref<Summary>();
const backups = ref<BackupArtifact[]>([]);
const activeLedger = ref<"audit" | "jobs">("audit");
const swaggerEnabled = ref(false);
const swaggerBusy = ref(false);

const auditLoading = ref(false);
const auditRows = ref<AuditLog[]>([]);
const auditTotal = ref(0);
const auditFilter = reactive({
  page: 1,
  pageSize: 20,
  method: "",
  statusCode: "",
  userName: "",
  path: "",
  requestId: "",
  range: [] as Date[],
});

const jobsLoading = ref(false);
const jobRows = ref<FailedJob[]>([]);
const jobTotal = ref(0);
const jobFilter = reactive({
  page: 1,
  pageSize: 20,
  kind: "",
  range: [] as Date[],
});

const healthTrack = computed(() => {
  const components = summary.value?.health.components ?? [];
  const backup = summary.value?.latestBackup;
  return [
    ...components,
    {
      key: "backup",
      label: t("operationsBatch.recoverableBackup"),
      backend: backup?.provider?.toLowerCase() ?? "none",
      status: !backup
        ? "unhealthy"
        : backup.lastDrillSucceeded === true
          ? "healthy"
          : backup.lastDrillSucceeded === false
            ? "unhealthy"
            : "warning",
      detail: !backup
        ? t("operationsBatch.noBackupHasBeenCreated")
        : backup.lastDrillSucceeded === true
          ? t("operationsBatch.theLatestBackupPassedAnIsolatedRestoreDrill")
          : backup.lastDrillSucceeded === false
            ? (backup.lastDrillDetail ??
              t("operationsBatch.restoreDrillFailed"))
            : t("operationsBatch.aBackupExistsButNoRestoreDrillHasBeenRun"),
    } as HealthComponent,
  ];
});

const overallStatus = computed<HealthStatus>(() => {
  if (!summary.value) return "warning";
  if (
    summary.value.health.overallStatus === "unhealthy" ||
    summary.value.alerts.some((alert) => alert.severity === "critical")
  )
    return "unhealthy";
  if (
    summary.value.health.overallStatus === "warning" ||
    summary.value.alerts.length > 0
  )
    return "warning";
  return "healthy";
});

function formatTime(value?: string) {
  if (!value) return "—";
  return new Date(value).toLocaleString(getDisplayLocale(), {
    hour12: false,
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
  });
}

function formatBytes(value: number) {
  if (value < 1024) return `${value} B`;
  if (value < 1024 ** 2) return `${(value / 1024).toFixed(1)} KB`;
  if (value < 1024 ** 3) return `${(value / 1024 ** 2).toFixed(1)} MB`;
  return `${(value / 1024 ** 3).toFixed(2)} GB`;
}

function healthLabel(status: HealthStatus) {
  return status === "healthy"
    ? t("operationsBatch.healthy")
    : status === "warning"
      ? t("operationsBatch.warning")
      : t("operationsBatch.unhealthy");
}

function statusClass(status: HealthStatus) {
  return `is-${status}`;
}

function httpStatusType(status: number) {
  if (status >= 500) return "danger";
  if (status >= 400) return "warning";
  if (status >= 300) return "info";
  return "success";
}

async function loadSummary() {
  const [{ data: summaryData }, { data: backupData }, { data: swaggerData }] =
    await Promise.all([
      http.get<Summary>("/operations/summary"),
      http.get<BackupArtifact[]>("/operations/backups"),
      http.get<SwaggerDocumentationSettings>("/operations/swagger"),
    ]);
  summary.value = summaryData;
  backups.value = backupData;
  swaggerEnabled.value = swaggerData.isEnabled;
}

async function updateSwaggerDocumentation(value: string | number | boolean) {
  if (typeof value !== "boolean") return;
  const isEnabled = value;
  swaggerBusy.value = true;
  try {
    const { data } = await http.put<SwaggerDocumentationSettings>(
      "/operations/swagger",
      { isEnabled },
    );
    swaggerEnabled.value = data.isEnabled;
    ElMessage.success(
      data.isEnabled
        ? t("operationsBatch.swaggerDocumentationEnabled")
        : t("operationsBatch.swaggerDocumentationDisabled"),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    swaggerBusy.value = false;
  }
}

function openSwaggerDocumentation() {
  window.open("/swagger", "_blank", "noopener");
}

async function loadAudit() {
  auditLoading.value = true;
  try {
    const params: Record<string, string | number> = {
      page: auditFilter.page,
      pageSize: auditFilter.pageSize,
    };
    if (auditFilter.method) params.method = auditFilter.method;
    if (auditFilter.statusCode)
      params.statusCode = Number(auditFilter.statusCode);
    if (auditFilter.userName.trim())
      params.userName = auditFilter.userName.trim();
    if (auditFilter.path.trim()) params.path = auditFilter.path.trim();
    if (auditFilter.requestId.trim())
      params.requestId = auditFilter.requestId.trim();
    if (auditFilter.range.length === 2) {
      params.from = auditFilter.range[0].toISOString();
      params.to = auditFilter.range[1].toISOString();
    }
    const { data } = await http.get<PageResult<AuditLog>>(
      "/operations/audit-logs",
      { params },
    );
    auditRows.value = data.items;
    auditTotal.value = data.total;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    auditLoading.value = false;
  }
}

async function loadJobs() {
  jobsLoading.value = true;
  try {
    const params: Record<string, string | number> = {
      page: jobFilter.page,
      pageSize: jobFilter.pageSize,
    };
    if (jobFilter.kind) params.kind = jobFilter.kind;
    if (jobFilter.range.length === 2) {
      params.from = jobFilter.range[0].toISOString();
      params.to = jobFilter.range[1].toISOString();
    }
    const { data } = await http.get<PageResult<FailedJob>>(
      "/operations/failed-jobs",
      { params },
    );
    jobRows.value = data.items;
    jobTotal.value = data.total;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    jobsLoading.value = false;
  }
}

async function refreshAll() {
  refreshing.value = true;
  try {
    await Promise.all([loadSummary(), loadAudit(), loadJobs()]);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    refreshing.value = false;
    loading.value = false;
  }
}

function searchAudit() {
  auditFilter.page = 1;
  loadAudit();
}

function resetAudit() {
  Object.assign(auditFilter, {
    page: 1,
    method: "",
    statusCode: "",
    userName: "",
    path: "",
    requestId: "",
    range: [],
  });
  loadAudit();
}

function searchJobs() {
  jobFilter.page = 1;
  loadJobs();
}

async function createBackup() {
  try {
    const { value } = await ElMessageBox.prompt(
      t(
        "operationsBatch.optionallyDescribeTheChangeWindowReleaseVersionOrShiftNotesForThisBackup",
      ),
      t("operationsBatch.createDatabaseBackup"),
      {
        confirmButtonText: t("operationsBatch.startBackup"),
        cancelButtonText: t("businessLabels.cancel"),
        inputPlaceholder: t("operationsBatch.optionalUpTo200Characters"),
        inputValidator: (text) =>
          text.length <= 200 ||
          t("operationsBatch.theNoteCannotExceed200Characters"),
      },
    );
    backupBusy.value = true;
    await http.post(
      "/operations/backups",
      { note: value?.trim() || null },
      { timeout: 30 * 60 * 1000 },
    );
    ElMessage.success(t("operationsBatch.databaseBackupCreated"));
    await loadSummary();
  } catch (error) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    backupBusy.value = false;
  }
}

async function recoverExpired() {
  if (recoveryBusy.value || !canManageOperations.value || !backlog.value?.expiredLeases) return;
  recoveryBusy.value = true;
  try {
    await ElMessageBox.confirm(
      t("operationsBatch.recoverConfirm"),
      t("operationsBatch.recoverExpired"),
      {
        type: "warning",
        confirmButtonText: t("operationsBatch.confirmRecovery"),
        cancelButtonText: t("businessLabels.cancel"),
      },
    );
    const { data: count } = await http.post<number>("/operations/jobs/recover-expired");
    ElMessage.success(t("operationsBatch.recovered", { count }));
    await loadSummary();
  } catch (error) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    recoveryBusy.value = false;
  }
}

async function runDrill(backup: BackupArtifact) {
  try {
    await ElMessageBox.confirm(
      t(
        "operationsBatch.nameWillBeRestoredToAnIsolatedDatabaseForIntegrityChecksTheOperationalDatabaseWillNotBeOverwritten",
        { name: backup.fileName },
      ),
      t("operationsBatch.runRestoreDrill"),
      {
        type: "warning",
        confirmButtonText: t("operationsBatch.startIsolatedDrill"),
        cancelButtonText: t("businessLabels.cancel"),
      },
    );
    backupBusy.value = true;
    const { data } = await http.post(
      `/operations/backups/${backup.id}/restore-drill`,
      { confirmation: "RESTORE_DRILL" },
      { timeout: 30 * 60 * 1000 },
    );
    if (data.succeeded) ElMessage.success(data.detail);
    else ElMessage.error(data.detail);
    await loadSummary();
  } catch (error) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    backupBusy.value = false;
  }
}

onMounted(refreshAll);
</script>

<template>
  <main v-loading="loading" class="operations-console">
    <header class="console-heading page-heading">
      <div>
        <span class="eyebrow"
          >{{ t('displayLabels.systemWatch') }} {{ formatTime(summary?.generatedAt) }}</span
        >
        <h2>{{ t("operationsBatch.operationsAndAuditConsole") }}</h2>
        <p>
          {{
            t(
              "operationsBatch.checkSystemAvailabilityFailedJobsAndBackupRecoverability",
            )
          }}
        </p>
      </div>
      <el-button :icon="Refresh" :loading="refreshing" @click="refreshAll">
        {{ t("operationsBatch.refreshStatus") }}
      </el-button>
    </header>

    <section class="swagger-panel">
      <div>
        <span>{{ t('displayLabels.apiDocumentation') }}</span>
        <h3>{{ t("operationsBatch.swaggerDocumentation") }}</h3>
        <p>
          {{
            swaggerEnabled
              ? t(
                  "operationsBatch.documentationAndOpenAPIDefinitionsAreCurrentlyAccessible",
                )
              : t("operationsBatch.documentationIsDisabledSwaggerReturns404")
          }}
        </p>
      </div>
      <div class="swagger-actions">
        <el-switch
          v-if="canManageOperations"
          :model-value="swaggerEnabled"
          :loading="swaggerBusy"
          :active-text="t('operationsBatch.open')"
          :inactive-text="t('graduationClearance.closed')"
          @change="updateSwaggerDocumentation"
        />
        <el-button
          v-if="swaggerEnabled"
          type="primary"
          plain
          @click="openSwaggerDocumentation"
        >
          {{ t("operationsBatch.openDocumentation") }}
        </el-button>
      </div>
    </section>

    <section
      class="signal-board"
      :aria-label="t('operationsBatch.systemHealth')"
    >
      <div class="signal-summary">
        <span>{{ t("operationsBatch.currentOperationalStatus") }}</span>
        <strong :class="statusClass(overallStatus)">
          {{ healthLabel(overallStatus) }}
        </strong>
        <p>
          {{
            t("operationsBatch.alertsCriticalAlertsEventsAuditEvents24h", {
              alerts: summary?.counters.criticalAlerts ?? 0,
              events: summary?.counters.auditEvents24Hours ?? 0,
            })
          }}
        </p>
      </div>
      <div class="signal-track">
        <article
          v-for="(component, index) in healthTrack"
          :key="component.key"
          :class="statusClass(component.status)"
          class="signal-node"
        >
          <div class="signal-mark">
            <span>{{ index + 1 }}</span>
          </div>
          <div>
            <small>{{ component.backend }}</small>
            <h3>{{ component.label }}</h3>
            <p>{{ component.detail }}</p>
          </div>
          <b>
            {{ healthLabel(component.status) }}
            <template v-if="component.latencyMilliseconds != null">
              · {{ component.latencyMilliseconds }} {{ t('displayLabels.milliseconds') }}
            </template>
          </b>
        </article>
      </div>
    </section>

    <section v-if="backlog" class="queue-status">
      <div>
        <h3>{{ t("operationsBatch.queueTitle") }}</h3>
        <p>{{ t("operationsBatch.queueCounts", {
          pending: backlog.pending,
          deferred: backlog.deferredPending ?? 0,
          publishing: backlog.publishing,
          published: backlog.published,
          processing: backlog.processing,
          expired: backlog.expiredLeases,
        }) }}</p>
        <p v-if="backlog.nextRetryAt">
          {{ t("operationsBatch.nextRetry", { time: formatTime(backlog.nextRetryAt) }) }}
        </p>
      </div>
      <el-button
        v-if="canManageOperations && backlog.expiredLeases > 0"
        type="warning"
        plain
        :loading="recoveryBusy"
        @click="recoverExpired"
      >{{ t("operationsBatch.recoverExpired") }}</el-button>
    </section>

    <PerformanceReportPanel />

    <section class="console-split">
      <article class="alerts-panel">
        <div class="panel-heading">
          <div>
            <span>{{ t('displayLabels.exceptionQueue') }}</span>
            <h3>{{ t("operationsBatch.alerts") }}</h3>
          </div>
          <em>{{ summary?.alerts.length ?? 0 }}</em>
        </div>
        <div v-if="summary?.alerts.length" class="alert-list">
          <div
            v-for="alert in summary.alerts"
            :key="alert.id"
            :class="`is-${alert.severity}`"
            class="alert-row"
          >
            <el-icon>
              <WarningFilled v-if="alert.severity === 'critical'" />
              <CircleCheckFilled v-else />
            </el-icon>
            <div>
              <strong>{{ alert.title }}</strong>
              <p>{{ alert.detail }}</p>
              <small
                >{{ alert.source.toUpperCase() }} ·
                {{ formatTime(alert.occurredAt) }}</small
              >
            </div>
          </div>
        </div>
        <div v-else class="clear-state">
          <el-icon><CircleCheckFilled /></el-icon>
          <div>
            <strong>{{ t("operationsBatch.noActiveAlerts") }}</strong>
            <p>
              {{
                t(
                  "operationsBatch.healthChecksFailedJobsAndBackupFreshnessAreWithinAcceptableLimits",
                )
              }}
            </p>
          </div>
        </div>
      </article>

      <article class="backup-panel">
        <div class="panel-heading">
          <div>
            <span>{{ t('displayLabels.recoveryReadiness') }}</span>
            <h3>{{ t("operationsBatch.backupsAndRestoreDrills") }}</h3>
          </div>
          <el-button
            v-if="canManageOperations"
            type="primary"
            :loading="backupBusy"
            @click="createBackup"
          >
            {{ t("operationsBatch.createBackup") }}
          </el-button>
        </div>
        <p class="backup-rule">
          {{
            t(
              "operationsBatch.restoreDrillsUseAnIsolatedDatabaseBackupsThatFailValidationAreNotAppliedToTheOperationalDatabase",
            )
          }}
        </p>
        <div v-if="backups.length" class="backup-list">
          <div
            v-for="backup in backups.slice(0, 5)"
            :key="backup.id"
            class="backup-row"
          >
            <div class="backup-stamp">
              <span>{{ backup.provider }}</span>
              <b>{{ formatBytes(backup.sizeBytes) }}</b>
            </div>
            <div class="backup-copy">
              <strong>{{ backup.fileName }}</strong>
              <p>{{ backup.note || t("operationsBatch.noBackupNote") }}</p>
              <small>
                {{ formatTime(backup.createdAt) }} {{ t('displayLabels.sha256WithSeparator') }}
                {{ backup.sha256.slice(0, 10) }}…
              </small>
            </div>
            <div class="drill-state">
              <span
                :class="
                  backup.lastDrillSucceeded === true
                    ? 'passed'
                    : backup.lastDrillSucceeded === false
                      ? 'failed'
                      : 'pending'
                "
              >
                {{
                  backup.lastDrillSucceeded === true
                    ? t("operationsBatch.drillPassed")
                    : backup.lastDrillSucceeded === false
                      ? t("operationsBatch.drillFailed")
                      : t("operationsBatch.drillPending")
                }}
              </span>
              <el-button
                v-if="canManageOperations"
                link
                type="primary"
                :disabled="backupBusy"
                @click="runDrill(backup)"
              >
                {{ t("operationsBatch.runRestoreDrill") }}
              </el-button>
            </div>
          </div>
        </div>
        <div v-else class="empty-backup">
          {{
            t(
              "operationsBatch.noBackupsYetRunARestoreDrillAfterCreatingTheFirstBackup",
            )
          }}
        </div>
      </article>
    </section>

    <AppUpdateManagementPanel v-if="canManageOperations" />

    <section class="ledger-panel">
      <div
        class="ledger-tabs"
        role="tablist"
        :aria-label="t('operationsBatch.auditQueryType')"
      >
        <button
          type="button"
          :class="{ active: activeLedger === 'audit' }"
          @click="activeLedger = 'audit'"
        >
          {{ t("operationsBatch.operationLog") }}
          <span>{{ auditTotal }}</span>
        </button>
        <button
          type="button"
          :class="{ active: activeLedger === 'jobs' }"
          @click="activeLedger = 'jobs'"
        >
          {{ t("operationsBatch.failedBackgroundJobs") }}
          <span>{{ jobTotal }}</span>
        </button>
      </div>

      <div v-if="activeLedger === 'audit'" class="ledger-content">
        <div class="query-strip">
          <el-select
            v-model="auditFilter.method"
            clearable
            :placeholder="t('operationsBatch.requestMethod')"
          >
            <el-option
              v-for="method in ['POST', 'PUT', 'PATCH', 'DELETE']"
              :key="method"
              :value="method"
            />
          </el-select>
          <el-input
            v-model="auditFilter.statusCode"
            clearable
            :placeholder="t('operationsBatch.statusCodeEG500')"
          />
          <el-input
            v-model="auditFilter.userName"
            clearable
            :placeholder="t('operationsBatch.account')"
          />
          <el-input
            v-model="auditFilter.path"
            clearable
            :placeholder="t('operationsBatch.apiPath')"
          />
          <el-input
            v-model="auditFilter.requestId"
            clearable
            :placeholder="t('operationsBatch.requestID')"
          />
          <el-date-picker
            v-model="auditFilter.range"
            type="datetimerange"
            :start-placeholder="t('businessLabels.startTime')"
            :end-placeholder="t('businessLabels.endTime')"
            :range-separator="t('operationsBatch.to')"
          />
          <el-button type="primary" @click="searchAudit">{{
            t("businessLabels.search")
          }}</el-button>
          <el-button @click="resetAudit">{{
            t("businessLabels.reset")
          }}</el-button>
        </div>
        <el-table v-loading="auditLoading" :data="auditRows" stripe>
          <el-table-column :label="t('appUpdates.time')" width="172">
            <template #default="{ row }">{{
              formatTime(row.createdAt)
            }}</template>
          </el-table-column>
          <el-table-column
            prop="userName"
            :label="t('auth.login.username')"
            min-width="120"
          >
            <template #default="{ row }">{{
              row.userName || t("operationsBatch.unauthenticated")
            }}</template>
          </el-table-column>
          <el-table-column :label="t('businessLabels.actions')" width="96">
            <template #default="{ row }">
              <span class="method-pill">{{ row.method }}</span>
            </template>
          </el-table-column>
          <el-table-column
            prop="path"
            :label="t('operationsBatch.apiPath')"
            min-width="260"
            show-overflow-tooltip
          />
          <el-table-column :label="t('businessLabels.result')" width="90">
            <template #default="{ row }">
              <el-tag :type="httpStatusType(row.statusCode)" effect="plain">
                {{ row.statusCode }}
              </el-tag>
            </template>
          </el-table-column>
          <el-table-column :label="t('operationsBatch.duration')" width="96">
            <template #default="{ row }"
              >{{ row.durationMilliseconds }} {{ t('displayLabels.milliseconds') }}</template
            >
          </el-table-column>
          <el-table-column
            prop="ipAddress"
            :label="t('operationsBatch.sourceIP')"
            width="142"
          >
            <template #default="{ row }">{{ row.ipAddress || "—" }}</template>
          </el-table-column>
          <el-table-column
            :label="t('operationsBatch.requestID')"
            min-width="160"
            show-overflow-tooltip
          >
            <template #default="{ row }">{{ row.requestId || "—" }}</template>
          </el-table-column>
          <el-table-column
            :label="t('operationsBatch.client')"
            min-width="180"
            show-overflow-tooltip
          >
            <template #default="{ row }">{{ row.userAgent || "—" }}</template>
          </el-table-column>
          <el-table-column
            :label="t('operationsBatch.exceptionType')"
            min-width="150"
            show-overflow-tooltip
          >
            <template #default="{ row }">{{ row.errorType || "—" }}</template>
          </el-table-column>
          <template #empty>
            <span>{{
              t(
                "operationsBatch.noMatchingWriteOperationsOrFailedRequestsInThisTimeRange",
              )
            }}</span>
          </template>
        </el-table>
        <el-pagination
          v-model:current-page="auditFilter.page"
          v-model:page-size="auditFilter.pageSize"
          background
          layout="total, prev, pager, next"
          :total="auditTotal"
          @current-change="loadAudit"
        />
      </div>

      <div v-else class="ledger-content">
        <div class="query-strip jobs-query">
          <el-select
            v-model="jobFilter.kind"
            clearable
            :placeholder="t('operationsBatch.jobType')"
          >
            <el-option
              :label="t('operationsBatch.automaticScheduling')"
              value="AutomaticSchedule"
            />
            <el-option
              :label="t('operationsBatch.timetablePublication')"
              value="SchedulePublish"
            />
            <el-option
              :label="t('operationsBatch.automaticMakeupExamScheduling')"
              value="MakeupExamAuto"
            />
            <el-option
              :label="t('operationsBatch.examAndMakeupExamScheduling')"
              value="ExamArrangement"
            />
            <el-option
              :label="t('operationsBatch.examSignInExport')"
              value="ExamSignInExport"
            />
            <el-option
              :label="t('operationsBatch.examAndMakeupExamPublication')"
              value="ExamPublish"
            />
            <el-option
              :label="t('operationsBatch.courseGradeStatisticsRefresh')"
              value="CourseGradeStatisticsRefresh"
            />
            <el-option
              :label="t('operationsBatch.graduationAuditCalculation')"
              value="GraduationAuditCalculation"
            />
            <el-option
              :label="t('operationsBatch.degreeAwardAuditCalculation')"
              value="DegreeAwardCalculation"
            />
            <el-option
              :label="t('operationsBatch.automaticDormitoryAllocation')"
              value="DormitoryAutomaticAllocation"
            />
            <el-option
              :label="t('operationsBatch.dormitoryHygieneCalculation')"
              value="DormitoryHygieneCalculation"
            />
            <el-option
              :label="t('operationsBatch.comprehensiveAssessmentCalculation')"
              value="ComprehensiveAssessmentCalculation"
            />
          </el-select>
          <el-date-picker
            v-model="jobFilter.range"
            type="datetimerange"
            :start-placeholder="t('businessLabels.startTime')"
            :end-placeholder="t('businessLabels.endTime')"
            :range-separator="t('operationsBatch.to')"
          />
          <el-button type="primary" @click="searchJobs">{{
            t("businessLabels.search")
          }}</el-button>
        </div>
        <div v-loading="jobsLoading" class="job-list">
          <article v-for="job in jobRows" :key="job.id" class="job-row">
            <div>
              <span>{{ job.kindLabel }}</span>
              <strong>{{ job.context }}</strong>
              <small>{{
                t("operationsBatch.jobIdCountAttempts", {
                  id: job.id,
                  count: job.processingAttempts,
                })
              }}</small>
            </div>
            <p>{{ job.errorMessage }}</p>
            <time>{{ formatTime(job.completedAt || job.createdAt) }}</time>
          </article>
          <div v-if="!jobsLoading && !jobRows.length" class="jobs-empty">
            {{ t("operationsBatch.noFailedBackgroundJobsInThisTimeRange") }}
          </div>
        </div>
        <el-pagination
          v-model:current-page="jobFilter.page"
          v-model:page-size="jobFilter.pageSize"
          background
          layout="total, prev, pager, next"
          :total="jobTotal"
          @current-change="loadJobs"
        />
      </div>
    </section>
  </main>
</template>

<style scoped>
.queue-status {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 16px 20px;
  border: 1px solid var(--el-border-color-light);
  border-radius: 12px;
  background: var(--el-bg-color);
}
.queue-status h3 { margin: 0; font-size: 16px; }
.queue-status p { margin: 6px 0 0; line-height: 1.6; color: var(--el-text-color-regular); }

.operations-console {
  --paper: #f6f8f8;
  --panel: #ffffff;
  --signal: #1f7468;
  --warning: #b47722;
  --danger: #b1463e;
  color: var(--ink);
  display: grid;
  gap: 18px;
  grid-template-columns: minmax(0, 1fr);
  min-width: 0;
  padding-bottom: 28px;
}

.operations-console > * {
  box-sizing: border-box;
  min-width: 0;
  width: 100%;
}

.panel-heading,
.signal-board,
.console-split,
.backup-row,
.job-row {
  display: flex;
}

.swagger-panel {
  align-items: center;
  background: var(--surface);
  border: 1px solid var(--line);
  border-left: 4px solid var(--signal);
  display: flex;
  justify-content: space-between;
  gap: 18px;
  padding: 18px 20px;
}

.swagger-panel span {
  color: var(--signal);
  font-size: 11px;
  font-weight: 700;
  letter-spacing: 0.08em;
}

.swagger-panel h3 {
  margin: 4px 0;
}
.swagger-panel p {
  color: var(--muted);
  margin: 0;
}
.swagger-actions {
  align-items: center;
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
}

.console-kicker,
.panel-heading span,
.signal-summary > span,
.signal-node small,
.alert-row small,
.backup-row small,
.job-row small {
  color: #74818a;
  font-family: "Cascadia Mono", "SFMono-Regular", Consolas, monospace;
  font-size: 10px;
  letter-spacing: 0.09em;
  text-transform: uppercase;
}

.signal-summary p,
.signal-node p,
.alert-row p,
.backup-rule,
.backup-copy p,
.job-row p,
.clear-state p {
  color: var(--muted);
  margin: 0;
}

.signal-board {
  background:
    linear-gradient(90deg, rgba(31, 116, 104, 0.06) 1px, transparent 1px) 0 0 /
      42px 100%,
    var(--panel);
  border: 1px solid #cfd8d8;
  border-radius: var(--radius-card);
  box-shadow: var(--shadow-card);
  min-height: 184px;
}

.signal-summary {
  background: #25323a;
  color: white;
  flex: 0 0 210px;
  padding: 25px;
}

.signal-summary > span {
  color: #aebdc2;
}

.signal-summary strong {
  display: block;
  font-size: 34px;
  letter-spacing: -0.05em;
  margin: 28px 0 9px;
}

.signal-summary p {
  color: #c2cdd0;
  font-size: 12px;
  line-height: 1.55;
}

.signal-track {
  display: grid;
  flex: 1;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  padding: 22px 18px;
}

.signal-node {
  min-width: 0;
  padding: 4px 16px 2px;
  position: relative;
}

.signal-node:not(:last-child)::after {
  background: var(--line);
  content: "";
  height: 1px;
  left: 43px;
  position: absolute;
  right: -16px;
  top: 16px;
}

.signal-mark {
  align-items: center;
  background: var(--panel);
  display: flex;
  height: 28px;
  margin-bottom: 19px;
  position: relative;
  width: 28px;
  z-index: 1;
}

.signal-mark span {
  align-items: center;
  background: #e7eeed;
  border: 1px solid #b8c8c5;
  border-radius: 50%;
  color: var(--signal);
  display: flex;
  font-family: "Cascadia Mono", Consolas, monospace;
  font-size: 10px;
  height: 24px;
  justify-content: center;
  width: 24px;
}

.signal-node.is-warning .signal-mark span {
  background: #fbf0dd;
  border-color: #dfc092;
  color: var(--warning);
}
.signal-node.is-unhealthy .signal-mark span {
  background: #fae7e5;
  border-color: #d7aaa6;
  color: var(--danger);
}

.signal-node h3 {
  font-size: 15px;
  margin: 4px 0 8px;
}

.signal-node p {
  font-size: 11px;
  line-height: 1.5;
  min-height: 48px;
}

.signal-node > b {
  color: var(--signal);
  display: block;
  font-size: 11px;
  margin-top: 10px;
}

.is-warning {
  color: var(--warning) !important;
}
.is-unhealthy {
  color: var(--danger) !important;
}
.is-healthy {
  color: var(--signal) !important;
}

.console-split {
  align-items: stretch;
  gap: 18px;
}

.alerts-panel,
.backup-panel,
.ledger-panel {
  background: var(--panel);
  border: 1px solid var(--line);
}

.alerts-panel {
  flex: 0 0 min(38%, 460px);
}
.backup-panel {
  flex: 1;
  min-width: 0;
}

.panel-heading {
  align-items: center;
  border-bottom: 1px solid var(--line);
  justify-content: space-between;
  min-height: 72px;
  padding: 14px 18px;
}

.panel-heading h3 {
  font-size: 17px;
  margin: 3px 0 0;
}

.panel-heading em {
  align-items: center;
  background: #f3e3e1;
  border-radius: 50%;
  color: var(--danger);
  display: flex;
  font-size: 12px;
  font-style: normal;
  height: 30px;
  justify-content: center;
  width: 30px;
}

.alert-list {
  max-height: 365px;
  overflow: auto;
}

.alert-row {
  align-items: flex-start;
  border-bottom: 1px solid #e7ebed;
  gap: 12px;
  padding: 15px 18px;
}

.alert-row:last-child {
  border-bottom: 0;
}
.alert-row > .el-icon {
  color: var(--warning);
  font-size: 17px;
  margin-top: 2px;
}
.alert-row.is-critical > .el-icon {
  color: var(--danger);
}
.alert-row strong {
  display: block;
  font-size: 13px;
  line-height: 1.45;
}
.alert-row p {
  font-size: 11px;
  line-height: 1.55;
  margin: 4px 0 7px;
}

.clear-state {
  align-items: flex-start;
  display: flex;
  gap: 13px;
  padding: 30px 20px;
}

.clear-state .el-icon {
  color: var(--signal);
  font-size: 22px;
}
.clear-state strong {
  font-size: 14px;
}
.clear-state p {
  font-size: 12px;
  margin-top: 5px;
}

.backup-rule {
  background: #f5f8f7;
  border-bottom: 1px solid #e0e6e5;
  font-size: 11px;
  padding: 10px 18px;
}

.backup-list {
  max-height: 324px;
  overflow: auto;
}

.backup-row {
  align-items: center;
  border-bottom: 1px solid #e7ebed;
  gap: 14px;
  padding: 13px 18px;
}

.backup-row:last-child {
  border-bottom: 0;
}

.backup-stamp {
  border-right: 1px solid var(--line);
  flex: 0 0 78px;
  padding-right: 13px;
}

.backup-stamp span {
  color: var(--signal);
  display: block;
  font-size: 10px;
  font-weight: 700;
  text-transform: uppercase;
}

.backup-stamp b {
  display: block;
  font-size: 12px;
  margin-top: 5px;
}
.backup-copy {
  flex: 1;
  min-width: 0;
}
.backup-copy strong {
  display: block;
  font-family: "Cascadia Mono", Consolas, monospace;
  font-size: 11px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.backup-copy p {
  font-size: 11px;
  margin: 5px 0;
}
.backup-copy small {
  font-size: 9px;
}
.drill-state {
  flex: 0 0 112px;
  text-align: right;
}
.drill-state > span {
  display: block;
  font-size: 10px;
  font-weight: 700;
  margin-bottom: 3px;
}
.drill-state .passed {
  color: var(--signal);
}
.drill-state .failed {
  color: var(--danger);
}
.drill-state .pending {
  color: var(--warning);
}
.empty-backup {
  color: var(--muted);
  font-size: 12px;
  padding: 30px 18px;
}

.ledger-tabs {
  border-bottom: 1px solid var(--line);
  display: flex;
  gap: 26px;
  padding: 0 20px;
}

.ledger-tabs button {
  background: transparent;
  border: 0;
  color: var(--muted);
  cursor: pointer;
  font-size: 14px;
  font-weight: 650;
  padding: 18px 0 14px;
  position: relative;
}

.ledger-tabs button::after {
  background: var(--selection-border);
  bottom: -1px;
  content: "";
  height: 2px;
  left: 0;
  position: absolute;
  transform: scaleX(0);
  transform-origin: left;
  transition: transform 0.18s ease;
  width: 100%;
}

.ledger-tabs button.active {
  color: var(--indigo);
}
.ledger-tabs button.active::after {
  transform: scaleX(1);
}
.ledger-tabs span {
  background: #edf1f1;
  border-radius: var(--radius-card);
  font-size: 10px;
  margin-left: 6px;
  padding: 2px 6px;
}
.ledger-content {
  padding: 16px 18px 18px;
}

.query-strip {
  display: grid;
  gap: 9px;
  grid-template-columns: 110px 120px 140px minmax(150px, 1fr) minmax(
      150px,
      1fr
    ) 320px auto auto;
  margin-bottom: 14px;
}

.jobs-query {
  grid-template-columns: 180px 360px auto;
}
.method-pill {
  color: #355b65;
  font-family: "Cascadia Mono", Consolas, monospace;
  font-size: 11px;
  font-weight: 700;
}
.el-pagination {
  justify-content: flex-end;
  margin-top: 16px;
}

.job-list {
  min-height: 180px;
}

.job-row {
  align-items: flex-start;
  border-bottom: 1px solid #e3e8e9;
  gap: 22px;
  padding: 15px 4px;
}

.job-row > div {
  flex: 0 0 260px;
}
.job-row span {
  color: var(--danger);
  display: block;
  font-size: 10px;
  font-weight: 750;
  letter-spacing: 0.06em;
}
.job-row strong {
  display: block;
  font-size: 13px;
  margin: 5px 0;
}
.job-row small {
  display: block;
  font-size: 9px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.job-row p {
  flex: 1;
  font-size: 12px;
  line-height: 1.6;
}
.job-row time {
  color: var(--muted);
  flex: 0 0 150px;
  font-family: "Cascadia Mono", Consolas, monospace;
  font-size: 10px;
  text-align: right;
}
.jobs-empty {
  color: var(--muted);
  font-size: 12px;
  padding: 34px 4px;
  text-align: center;
}

@media (prefers-reduced-motion: reduce) {
  .ledger-tabs button::after {
    transition: none;
  }
}

@media (max-width: 1180px) {
  .signal-track {
    grid-template-columns: repeat(2, minmax(0, 1fr));
    row-gap: 18px;
  }
  .signal-node:nth-child(2)::after {
    display: none;
  }
  .query-strip {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }
  .query-strip .el-date-editor {
    grid-column: span 2;
    width: 100%;
  }
  .jobs-query {
    grid-template-columns: 180px minmax(300px, 1fr) auto;
  }
}

@media (max-width: 820px) {
  .signal-board,
  .console-split {
    display: block;
  }
  .signal-summary {
    padding: 20px;
  }
  .signal-summary strong {
    margin-top: 16px;
  }
  .signal-track {
    padding: 18px 8px;
  }
  .alerts-panel {
    margin-bottom: 18px;
  }
  .job-row {
    display: grid;
    gap: 8px;
    grid-template-columns: 1fr auto;
  }
  .job-row > div,
  .job-row p,
  .job-row time {
    grid-column: 1 / -1;
    text-align: left;
  }
}

@media (max-width: 560px) {
  .operations-console {
    gap: 12px;
  }
  .console-heading {
    align-items: flex-start;
    gap: 14px;
  }
  .swagger-panel {
    align-items: flex-start;
    flex-direction: column;
  }
  .console-heading p {
    font-size: 12px;
    line-height: 1.5;
  }
  .signal-track {
    display: block;
  }
  .signal-node {
    border-bottom: 1px solid #e4e9ea;
    padding: 13px 12px;
  }
  .signal-node:last-child {
    border-bottom: 0;
  }
  .signal-node::after {
    display: none !important;
  }
  .signal-mark {
    float: left;
    margin: 0 12px 26px 0;
  }
  .signal-node p {
    min-height: 0;
  }
  .panel-heading {
    align-items: flex-start;
    gap: 12px;
  }
  .backup-row {
    align-items: flex-start;
    flex-wrap: wrap;
  }
  .backup-copy {
    min-width: calc(100% - 100px);
  }
  .drill-state {
    display: flex;
    flex: 1 0 100%;
    justify-content: space-between;
    text-align: left;
  }
  .query-strip,
  .jobs-query {
    display: flex;
    flex-wrap: wrap;
  }
  .query-strip > * {
    flex: 1 1 140px;
  }
  .query-strip .el-date-editor {
    flex-basis: 100%;
    max-width: 100%;
    width: 100%;
  }
  .ledger-panel,
  .ledger-content {
    min-width: 0;
    overflow: hidden;
  }
  .ledger-content {
    padding: 12px;
  }
  .el-pagination {
    justify-content: center;
    overflow: auto;
  }
}
</style>
