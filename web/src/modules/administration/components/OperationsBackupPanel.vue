<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ref } from "vue";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import type { BackupArtifact } from "../types/operations";

const props = defineProps<{
  backups: BackupArtifact[];
  canManageOperations: boolean;
  formatTime: (value?: string) => string;
  loadSummary: () => Promise<void>;
}>();
const { t } = useI18n();
const backupBusy = ref(false);
const backupTimeout = 30 * 60 * 1000;

function formatBytes(value: number) {
  if (value < 1024) return `${value} B`;
  if (value < 1024 ** 2) return `${(value / 1024).toFixed(1)} KB`;
  if (value < 1024 ** 3) return `${(value / 1024 ** 2).toFixed(1)} MB`;
  return `${(value / 1024 ** 3).toFixed(2)} GB`;
}

async function createBackup() {
  if (backupBusy.value || !props.canManageOperations) return;
  backupBusy.value = true;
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
          (text?.length ?? 0) <= 200 ||
          t("operationsBatch.theNoteCannotExceed200Characters"),
      },
    );
    if (!props.canManageOperations) return;
    await http.post(
      "/operations/backups",
      { note: value?.trim() || null },
      { timeout: backupTimeout },
    );
    ElMessage.success(t("operationsBatch.databaseBackupCreated"));
    await props.loadSummary();
  } catch (error) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    backupBusy.value = false;
  }
}

async function runDrill(backup: BackupArtifact) {
  if (backupBusy.value || !props.canManageOperations) return;
  backupBusy.value = true;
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
    if (!props.canManageOperations) return;
    const { data } = await http.post(
      `/operations/backups/${backup.id}/restore-drill`,
      { confirmation: "RESTORE_DRILL" },
      { timeout: backupTimeout },
    );
    if (data.succeeded) ElMessage.success(data.detail);
    else ElMessage.error(data.detail);
    await props.loadSummary();
  } catch (error) {
    if (error === "cancel" || error === "close") return;
    ElMessage.error(apiErrorMessage(error));
  } finally {
    backupBusy.value = false;
  }
}
</script>

<template>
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
</template>

<style scoped src="../operationsHeading.css"></style>
<style scoped>
.backup-panel {
  background: var(--panel);
  border: 1px solid var(--line);
}
.backup-panel {
  flex: 1;
  min-width: 0;
}

.backup-row {
  display: flex;
}
.backup-row small {
  color: #74818a;
  font-family: "Cascadia Mono", "SFMono-Regular", Consolas, monospace;
  font-size: 10px;
  letter-spacing: 0.09em;
  text-transform: uppercase;
}
.backup-rule,
.backup-copy p {
  color: var(--muted);
  margin: 0;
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

@media (max-width: 560px) {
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
}
</style>
