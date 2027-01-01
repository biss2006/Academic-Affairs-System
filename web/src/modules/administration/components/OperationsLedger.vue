<script setup lang="ts">
import { reactive, ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";

defineProps<{ formatTime: (value?: string) => string }>();
const { t } = useI18n();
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

const activeLedger = ref<"audit" | "jobs">("audit");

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

function httpStatusType(status: number) {
  if (status >= 500) return "danger";
  if (status >= 400) return "warning";
  if (status >= 300) return "info";
  return "success";
}

let auditVersion = 0;
async function loadAudit() {
  const version = ++auditVersion;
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
    if (version !== auditVersion) return;
    auditRows.value = data.items;
    auditTotal.value = data.total;
  } catch (error) {
    if (version === auditVersion) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (version === auditVersion) auditLoading.value = false;
  }
}

let jobsVersion = 0;
async function loadJobs() {
  const version = ++jobsVersion;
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
    if (version !== jobsVersion) return;
    jobRows.value = data.items;
    jobTotal.value = data.total;
  } catch (error) {
    if (version === jobsVersion) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (version === jobsVersion) jobsLoading.value = false;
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


function refresh() {
  return Promise.all([loadAudit(), loadJobs()]);
}

defineExpose({ refresh });
</script>

<template>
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
</template>

<style scoped src="./OperationsLedger.css"></style>
