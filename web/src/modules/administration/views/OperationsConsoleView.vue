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
<style scoped src="./OperationsConsoleView.css"></style>
