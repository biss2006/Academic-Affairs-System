<script setup lang="ts">
import { computed, ref, watch } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { approvalPageSize, type ApprovalPage } from "../api/approvalQueries";
import { isAxiosError } from "axios";
import { useRoute, useRouter } from "vue-router";
import { Check, Close } from "@element-plus/icons-vue";
import { getDisplayLocale } from "../../../i18n";
import { isActionable, type PendingApproval } from "../api/approvalReviews";
import StudentIdentityChangePanel from "../../../components/StudentIdentityChangePanel.vue";
import ApprovalReviewDialog from "./ApprovalReviewDialog.vue";

import { approvalDefinition, approvalRoute, useApprovalLabels } from "../approvalRegistry";

const { approvalLabel, approvalCountLabel } = useApprovalLabels();
const { t } = useI18n();
const route = useRoute();
const router = useRouter();
defineProps<{
  active: boolean;
  isManager: boolean;
}>();
const emit = defineEmits<{
  reviewed: [];
  progress: [type: string, id: string];
  leave: [id: string];
}>();
const pendingTotal = defineModel<number>("total", { required: true });
const reviewDialog = ref<InstanceType<typeof ApprovalReviewDialog>>();
const pending = ref<PendingApproval[]>([]);

async function afterReview(item: PendingApproval) {
  if (targetApprovalId.value === item.id && targetApprovalType.value === item.type) {
    // The route watcher reloads the first page after leaving a notification link.
    await router.replace({ path: "/approvals", query: { tab: "pending" } });
    return;
  }
  emit("reviewed");
}

const timelinessEnabled = ref(false);
const deadlineOnly = ref(false);
interface Efficiency { count: number; onTime: number; averageHours: number }
const efficiency = ref<Efficiency>();
const checking = ref(false);
async function checkEfficiency() {
  if (checking.value) return;
  checking.value = true;
  efficiency.value = undefined;
  try {
    const { data } = await http.get<Efficiency>("/approvals/course-efficiency");
    if (data) efficiency.value = data;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    checking.value = false;
  }
}
const now = ref(Date.now());
const warningWindowMs = 60 * 60 * 1000;
watch(timelinessEnabled, (enabled, _, cleanup) => {
  if (!enabled) return;
  now.value = Date.now();
  const timer = window.setInterval(() => { now.value = Date.now(); }, 60_000);
  cleanup(() => window.clearInterval(timer));
});

function approvalDeadline(value: string) {
  const deadline = new Date(/(?:Z|[+-]\d\d:\d\d)$/i.test(value) ? value : value + 'Z');
  const label = new Intl.DateTimeFormat(getDisplayLocale(), { timeZone: 'Asia/Shanghai', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(deadline);
  const remaining = deadline.getTime() - now.value;
  if (remaining <= 0) return t('approvalDeadlineOverdue', { time: label });
  if (remaining <= warningWindowMs) return t('approvalReminder.soon', { time: label });
  return t('approvalDeadlineTarget', { time: label });
}
const pendingPage = ref(1);
const oldestPending = ref<PendingApproval | null>(null);
const oldestFirst = ref(false);
const selectedPendingType = ref("");
const pendingCounts = ref<Record<string, number>>({});
const storedOverdueHours = Number(
  localStorage.getItem("jiaowu_approval_overdue_hours"),
);
const overdueHours = ref(
  Number.isInteger(storedOverdueHours) &&
    storedOverdueHours >= 1 &&
    storedOverdueHours <= 8760
    ? storedOverdueHours
    : 72,
);
const overdueOnly = ref(false);
const targetApprovalType = computed(() => {
  const value = route.query.type;
  return typeof value === "string" ? value : undefined;
});
const targetApprovalId = computed(() => {
  const value = route.query.id;
  return typeof value === "string" ? value : undefined;
});
const targetSecondaryId = computed(() => typeof route.query.secondaryId === 'string' ? route.query.secondaryId : undefined);
const targetMissing = ref(false);
const loading = ref(false);
let loadSequence = 0;
async function load(): Promise<void> {
  const sequence = ++loadSequence;
  loading.value = true;
  try {
    let total = 1;
    if (targetApprovalType.value && targetApprovalId.value) {
      pending.value = [];
      pendingTotal.value = 0;
      pendingCounts.value = {};
      targetMissing.value = false;
      let data: PendingApproval;
      try {
        ({ data } = await http.get<PendingApproval>(
          `/approvals/pending/${encodeURIComponent(targetApprovalType.value)}/${encodeURIComponent(targetApprovalId.value)}`,
          { params: { secondaryId: targetSecondaryId.value } },
        ));
      } catch (error) {
        if (sequence !== loadSequence) return;
        if (!isAxiosError(error) || error.response?.status !== 404) throw error;
        pending.value = [];
        pendingTotal.value = 0;
        pendingCounts.value = {};
        targetMissing.value = true;
        return;
      }
      if (sequence !== loadSequence) return;
      targetMissing.value = false;
      pending.value = [data];
      timelinessEnabled.value = Boolean(data.deadlineUtc);
      pendingTotal.value = 1;
      pendingCounts.value = {};
    } else {
      targetMissing.value = false;
      const { data } = await http.get<ApprovalPage<PendingApproval> & { counts: Record<string, number>; timelinessEnabled: boolean }>("/approvals/pending", {
        params: {
          page: pendingPage.value,
          pageSize: approvalPageSize,
          oldestFirst: oldestFirst.value,
          type: selectedPendingType.value || undefined,
          deadlineOnly: deadlineOnly.value || undefined,
          overdueHours: overdueOnly.value ? overdueHours.value : undefined,
        },
      });
      if (sequence !== loadSequence) return;
      pending.value = data.items;
      now.value = Date.now();
      timelinessEnabled.value = data.timelinessEnabled;
      if (timelinessEnabled.value) oldestFirst.value = true;
      else deadlineOnly.value = false;
      total = data.total;
      pendingTotal.value = total;
      pendingCounts.value = data.counts ?? {};
    }
    oldestPending.value =
      oldestFirst.value && pendingPage.value === 1 && !targetApprovalId.value
        ? (pending.value[0] ?? null)
        : null;
    const lastPage = Math.max(1, Math.ceil(total / approvalPageSize));
    if (!pending.value.length && pendingPage.value > lastPage) {
      pendingPage.value = lastPage;
      return await load();
    }
  } catch (e) {
    if (sequence === loadSequence) ElMessage.error(apiErrorMessage(e));
  } finally {
    if (sequence === loadSequence) loading.value = false;
  }
}

function selectPendingType(type: string) {
  selectedPendingType.value = type;
  pendingPage.value = 1;
  void load();
}

function updateOverdueHours(value: number | undefined) {
  if (!value || !Number.isInteger(value) || value < 1 || value > 8760) return;
  overdueHours.value = value;
  localStorage.setItem("jiaowu_approval_overdue_hours", String(value));
  if (overdueOnly.value) {
    pendingPage.value = 1;
    void load();
  }
}

function approvalStageLabel(stage: string) {
  if (stage === "receivingCollege") return t('approvalCenter.receivingCollegeReview');
  if (stage === "counselor") return t("approvalCenterCounselorStage");
  if (stage === "dormitory") return t("approvalCenterDormitoryStage");
  return stage === "college"
    ? t("approvalCenterExtra.collegeStage")
    : t("approvalCenterExtra.finalStage");
}

function reset() {
  deadlineOnly.value = false;
  efficiency.value = undefined;
  loadSequence++;
  reviewDialog.value?.reset();
  pendingPage.value = 1;
  pending.value = [];
  oldestPending.value = null;
  targetMissing.value = false;
}

defineExpose({ load, reset });
</script>

<template>
  <section v-if="active" v-loading="loading" class="appr-list">
    <StudentIdentityChangePanel v-if="isManager && !targetApprovalId" reviewer />
    <el-alert v-if="targetApprovalId && targetApprovalType" :closable="false" :type="targetMissing ? 'warning' : 'info'" show-icon>
      {{ targetMissing ? t('approvalCenter.selection.unavailable') : t('approvalCenter.selection.fromNotification') }}
      <el-button link type="primary" @click="router.replace({ path: '/approvals', query: { tab: 'pending' } })">{{ t('approvalCenter.selection.showAllPending') }}</el-button>
    </el-alert>
    <div class="approval-monitor">
      <span>{{
        t("approvalCenterExtra.pendingTotal", { count: pendingTotal })
      }}</span>
      <span v-if="oldestPending">{{
        t("approvalCenterExtra.oldest", {
          title: oldestPending.title,
          time: new Date(oldestPending.time).toLocaleString(
            getDisplayLocale(),
          ),
        })
      }}</span>
      <el-switch
        v-model="oldestFirst"
        :disabled="timelinessEnabled || !!targetApprovalId"
        :active-text="t('approvalCenterExtra.oldestFirst')"
        @change="
          pendingPage = 1;
          load();
        "
      />
      <template v-if="timelinessEnabled && !targetApprovalId">
        <el-switch v-model="deadlineOnly" :active-text="t('approvalReminder.filter')"
          @change="pendingPage = 1; load()" />
        <el-button v-if="isManager" :loading="checking" @click="checkEfficiency">{{ t("approvalReminder.stats") }}</el-button>
        <small v-if="isManager && efficiency">{{ efficiency.count ? t("approvalReminder.summary", {
          count: efficiency.count,
          rate: (efficiency.onTime / efficiency.count).toLocaleString(getDisplayLocale(), { style: "percent", maximumFractionDigits: 1 }),
          hours: efficiency.averageHours.toLocaleString(getDisplayLocale()),
        }) : t("approvalReminder.empty") }}</small>
      </template>
      <div class="approval-overdue-filter">
        <el-switch
          v-model="overdueOnly"
          :disabled="!!targetApprovalId"
          :active-text="t('approvalOverdue.only')"
          @change="
            pendingPage = 1;
            load();
          "
        />
        <el-input-number
          :model-value="overdueHours"
          :disabled="!!targetApprovalId"
          :min="1"
          :max="8760"
          :step="1"
          :precision="0"
          size="small"
          @change="updateOverdueHours"
        />
        <span>{{ t("approvalOverdue.hours") }}</span>
      </div>
      <small v-if="overdueOnly">{{ t("approvalOverdue.hint") }}</small>
      <div
        v-if="Object.keys(pendingCounts).length"
        class="approval-monitor-counts"
      >
        <el-button
          size="small"
          :type="selectedPendingType ? 'default' : 'primary'"
          @click="selectPendingType('')"
          >{{ t("approvalCenterAllTypes") }}</el-button
        >
        <el-button
          v-for="(count, type) in pendingCounts"
          :key="type"
          size="small"
          :type="selectedPendingType === type ? 'primary' : 'default'"
          @click="selectPendingType(String(type))"
          >{{ approvalCountLabel(String(type)) }} · {{ count }}</el-button
        >
      </div>
    </div>
    <article
      v-for="item in pending"
      :key="`${item.type}-${item.id}-${item.secondaryId ?? ''}`"
      class="appr-card"
    >
      <el-tag
        size="small"
        :type="item.type === 'AttendanceAppeal' ? 'warning' : 'primary'"
        >{{ approvalLabel(item) }}</el-tag
      >
      <div class="appr-body">
        <b>{{ item.title }}</b>
        <p v-if="timelinessEnabled && item.deadlineUtc">{{ approvalDeadline(item.deadlineUtc) }}</p>
        <el-text v-if="timelinessEnabled && item.missingHolidayYears?.length" type="warning" tag="p">{{ t('approvalHolidayMissing', { years: item.missingHolidayYears.join(', ') }) }}</el-text>
        <p>{{ item.desc }}</p>
        <small
          >{{ item.college }} ·
          {{ new Date(item.time).toLocaleString(getDisplayLocale())
          }}<template v-if="item.stage">
            · {{ approvalStageLabel(item.stage) }}</template
          ></small
        >
      </div>
      <div v-if="isActionable(item)" class="appr-actions">
        <el-button
          v-if="approvalDefinition(item.type)?.progress"
          size="small"
          text
          type="primary"
          @click="emit('progress', item.type, item.id)"
          >{{ t("approvalProgress.title") }}</el-button
        >
        <el-button
          v-if="approvalRoute(item.type)"
          size="small"
          text
          type="primary"
          @click="
            $router.push({
              path: approvalRoute(item.type),
              query: approvalDefinition(item.type)?.query?.(item),
            })
          "
          >{{ t("approvalBatch.view") }}</el-button
        >
        <el-button
          size="small"
          type="danger"
          plain
          :disabled="loading || reviewDialog?.busy"
          :icon="Close"
          @click="reviewDialog?.start(item, false)"
          >{{ t("businessLabels.reject") }}</el-button
        >
        <el-button
          size="small"
          type="success"
          :disabled="loading || reviewDialog?.busy"
          :icon="Check"
          @click="reviewDialog?.start(item, true)"
          >{{ t("businessLabels.approve") }}</el-button
        >
      </div>
      <div v-else-if="item.type === 'StudentLeave'" class="appr-actions">
        <el-button size="small" text type="primary" @click="emit('leave', item.id)">{{ t('approvalBatch.view') }}</el-button>
      </div>
      <div v-else-if="approvalRoute(item.type)" class="appr-actions">
        <el-button
          v-if="approvalDefinition(item.type)?.progress"
          size="small"
          text
          type="primary"
          @click="emit('progress', item.type, item.id)"
          >{{ t("approvalProgress.title") }}</el-button
        >
        <el-button
          size="small"
          text
          type="primary"
          @click="
            $router.push({
              path: approvalRoute(item.type),
              query: approvalDefinition(item.type)?.query?.(item),
            })
          "
        >
          {{ t("approvalBatch.view") }}
        </el-button>
      </div>
    </article>
    <el-empty
      v-if="!pending.length"
      :description="t('approvalBatch.noPendingRequests')"
    />
    <el-pagination
      v-if="pendingTotal > approvalPageSize"
      v-model:current-page="pendingPage"
      class="approval-pagination"
      layout="prev, pager, next"
      :page-size="approvalPageSize"
      :total="pendingTotal"
      @current-change="() => load()"
    />
  </section>

  <ApprovalReviewDialog ref="reviewDialog" @reviewed="afterReview" />
</template>

<style scoped src="../approvalCards.css"></style>

<style scoped>
.approval-monitor {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 12px 20px;
  padding: 12px 16px;
  color: #475467;
  background: #f3f6fb;
  border-radius: var(--radius-card);
  font-size: 13px;
}
.approval-monitor .el-switch {
  margin-left: auto;
}
.approval-monitor-counts {
  display: flex;
  flex-basis: 100%;
  flex-wrap: wrap;
  gap: 6px;
}
.approval-overdue-filter {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
}
</style>
