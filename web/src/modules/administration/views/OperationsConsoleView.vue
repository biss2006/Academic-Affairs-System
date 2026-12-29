<script setup lang="ts">
import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { computed, onMounted, ref } from "vue";
import OperationsLedger from "../components/OperationsLedger.vue";
import {
  CircleCheckFilled,
  Refresh,
  WarningFilled,
} from "@element-plus/icons-vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import AppUpdateManagementPanel from "../../../components/AppUpdateManagementPanel.vue";
import PerformanceReportPanel from "../../../components/PerformanceReportPanel.vue";
import { useAuthStore } from "../../../stores/auth";
import OperationsBackupPanel from "../components/OperationsBackupPanel.vue";
import OperationsQueuePanel from "../components/OperationsQueuePanel.vue";
import type { BackupArtifact, JobBacklog } from "../types/operations";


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

interface Summary {
  generatedAt: string;
  health: {
    checkedAt: string;
    overallStatus: HealthStatus;
    components: HealthComponent[];
    backlog?: JobBacklog;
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

const ledger = ref<InstanceType<typeof OperationsLedger>>();

interface SwaggerDocumentationSettings {
  isEnabled: boolean;
}

const loading = ref(true);
const auth = useAuthStore();
const canManageOperations = computed(() =>
  auth.hasPermission("system.operations.manage"),
);
const refreshing = ref(false);
const backlog = computed(() => summary.value?.health.backlog);
const summary = ref<Summary>();
const backups = ref<BackupArtifact[]>([]);
const swaggerEnabled = ref(false);
const swaggerBusy = ref(false);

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

async function refreshAll() {
  refreshing.value = true;
  try {
    await Promise.all([loadSummary(), ledger.value?.refresh()]);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    refreshing.value = false;
    loading.value = false;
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

    <OperationsQueuePanel
      v-if="backlog" :backlog="backlog"
      :can-manage-operations="canManageOperations"
      :format-time="formatTime" :load-summary="loadSummary"
    />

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

      <OperationsBackupPanel
        :backups="backups" :can-manage-operations="canManageOperations"
        :format-time="formatTime" :load-summary="loadSummary"
      />
    </section>

    <AppUpdateManagementPanel v-if="canManageOperations" />

    <OperationsLedger ref="ledger" :format-time="formatTime" />
  </main>
</template>

<style scoped src="../operationsHeading.css"></style>
<style scoped>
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

.signal-board,
.console-split {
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
.signal-summary > span,
.signal-node small,
.alert-row small {
  color: #74818a;
  font-family: "Cascadia Mono", "SFMono-Regular", Consolas, monospace;
  font-size: 10px;
  letter-spacing: 0.09em;
  text-transform: uppercase;
}

.signal-summary p,
.signal-node p,
.alert-row p,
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

.alerts-panel {
  background: var(--panel);
  border: 1px solid var(--line);
}

.alerts-panel {
  flex: 0 0 min(38%, 460px);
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

@media (max-width: 1180px) {
  .signal-track {
    grid-template-columns: repeat(2, minmax(0, 1fr));
    row-gap: 18px;
  }
  .signal-node:nth-child(2)::after {
    display: none;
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
}
</style>
