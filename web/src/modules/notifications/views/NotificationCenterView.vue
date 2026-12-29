<script setup lang="ts">
import { getDisplayLocale } from "../../../i18n";
import { useCursorPaging } from "../../../composables/useCursorPaging";
import { useI18n } from "vue-i18n";
const { t, locale } = useI18n();
import { computed, onMounted, reactive, ref, watch } from "vue";
import {
  Bell,
  Check,
  EditPen,
  Message,
  Promotion,
  Refresh,
  Search,
  Setting,
} from "@element-plus/icons-vue";
import { useRouter } from "vue-router";
import http, { apiErrorMessage } from "../../../api/http";
import RichMessageContent from "../../../components/RichMessageContent.vue";
import NotificationDeliverySettings from "../components/NotificationDeliverySettings.vue";
import { useAuthStore } from "../../../stores/auth";
import NotificationComposer from "../components/NotificationComposer.vue";

const router = useRouter();
const auth = useAuthStore();
const composerOpened = ref(false);
const senderRoles = [
  "SuperAdmin",
  "AcademicAdmin",
  "CollegeAdmin",
  "Counselor",
  "Teacher",
];
const canSend = computed(
  () => auth.user?.roles.some((role) => senderRoles.includes(role)) ?? false,
);

const activeTab = ref<"inbox" | "compose" | "sent" | "settings">("inbox");
const notifications = ref<any[]>([]);
const sentMessages = ref<any[]>([]);
const unreadCount = ref(0);
const loading = ref(false);
const markingAllRead = ref(false);
const sentLoading = ref(false);
const {
  page: inboxPage, cursors: inboxCursors, nextCursor: nextInboxCursor, hasMore: inboxHasMore,
  nextPage: nextInboxPage, previousPage: previousInboxPage, resetCursor: resetInboxCursor,
} = useCursorPaging(reactive({ page: 1 }), loading, () => load());
const {
  page: sentPage, cursors: sentCursors, nextCursor: nextSentCursor, hasMore: sentHasMore,
  nextPage: nextSentPage, previousPage: previousSentPage, resetCursor: resetSentCursor,
} = useCursorPaging(reactive({ page: 1 }), sentLoading, () => loadSent());
const pageSize = 20;
const unreadOnly = ref(false);
const category = ref<string>();
const keyword = ref("");
const selectedNotification = ref<any>(null);

const categories = computed<
  Record<string, { label: string; className: string }>
>(() => ({
  General: {
    label: t("notificationBatch.generalNotice"),
    className: "general",
  },
  Approval: {
    label: t("notificationBatch.pendingReview"),
    className: "approval",
  },
  Schedule: {
    label: t("notificationBatch.courseChanges"),
    className: "schedule",
  },
  Grade: { label: t("notificationBatch.gradeNotice"), className: "grade" },
  Attendance: {
    label: t("notificationBatch.attendanceNotice"),
    className: "attendance",
  },
  CourseSelection: {
    label: t("notificationBatch.courseSelectionNotice"),
    className: "selection",
  },
  Warning: {
    label: t("notificationBatch.academicWarning"),
    className: "warning",
  },
}));

function categoryLabel(value: string) {
  return categories.value[value]?.label ?? t("notificationBatch.systemMessage");
}

function categoryClass(value: string) {
  return categories.value[value]?.className ?? "general";
}

let inboxRequest = 0;
let sentRequest = 0;

async function load(reset = false) {
  const request = ++inboxRequest;
  if (reset) resetInboxCursor();
  loading.value = true;
  try {
    const { data } = await http.get("/notifications", {
      params: {
        cursor: inboxCursors.value.at(-1),
        pageSize,
        unreadOnly: unreadOnly.value || undefined,
        category: category.value || undefined,
        keyword: keyword.value.trim() || undefined,
      },
    });
    if (request !== inboxRequest) return;
    notifications.value = data.items;
    if (selectedNotification.value) {
      selectedNotification.value =
        notifications.value.find((item) => item.id === selectedNotification.value.id) ?? null;
    }
    inboxHasMore.value = data.hasMore;
    nextInboxCursor.value = data.nextCursor;
    unreadCount.value = data.unreadCount;
  } catch (error) {
    if (request === inboxRequest) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (request === inboxRequest) loading.value = false;
  }
}

async function loadSent(reset = false) {
  const request = ++sentRequest;
  if (reset) resetSentCursor();
  sentLoading.value = true;
  try {
    const { data } = await http.get("/notifications/sent", {
      params: { cursor: sentCursors.value.at(-1), pageSize },
    });
    if (request !== sentRequest) return;
    sentMessages.value = data.items;
    sentHasMore.value = data.hasMore;
    nextSentCursor.value = data.nextCursor;
  } catch (error) {
    if (request === sentRequest) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (request === sentRequest) sentLoading.value = false;
  }
}

async function changeTab(tab: "inbox" | "compose" | "sent" | "settings") {
  activeTab.value = tab;
  if (tab === "compose" && canSend.value) composerOpened.value = true;
  if (tab === "sent") await loadSent(true);
}

async function markRead(notification: any) {
  if (notification.isRead) return;
  try {
    await http.post(`/notifications/${notification.id}/read`);
    notification.isRead = true;
    unreadCount.value = Math.max(0, unreadCount.value - 1);
  } catch {
    // Keep navigation available even when the read receipt cannot be saved.
  }
}

async function openNotification(notification: any) {
  await markRead(notification);
  if (notification.linkUrl) {
    await router.push(notification.linkUrl);
    return;
  }
  selectedNotification.value = notification;
}

async function markAllRead() {
  if (markingAllRead.value) return;
  markingAllRead.value = true;
  try {
    await http.post("/notifications/read-all");
    notifications.value.forEach((notification) => {
      notification.isRead = true;
    });
    unreadCount.value = 0;
    ElMessage.success(t("notificationBatch.allMessagesMarkedAsRead"));
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    markingAllRead.value = false;
  }
}

onMounted(() => load());
watch(locale, () => {
  void load(Boolean(keyword.value.trim()));
});
</script>

<template>
  <div class="page-stack message-center">
    <section class="page-intro message-intro">
      <div>
        <span class="section-kicker">{{
          t("notificationBatch.messageCenter")
        }}</span>
        <h2>{{ t("notificationBatch.messageCenter") }}</h2>
        <p>
          {{
            t(
              "notificationBatch.viewSystemNoticesReviewTasksCourseChangesAndGradeMessagesInOnePlace",
            )
          }}
        </p>
      </div>
      <div class="intro-actions">
        <div class="unread-summary" :class="{ quiet: !unreadCount }">
          <span>{{ t("notificationBatch.unreadMessages") }}</span>
          <b>{{ unreadCount }}</b>
        </div>
        <el-button
          v-if="canSend"
          type="primary"
          :icon="EditPen"
          @click="changeTab('compose')"
        >
          {{ t("notificationBatch.compose") }}
        </el-button>
        <el-button
          :icon="Check"
          :loading="markingAllRead"
          :disabled="!unreadCount"
          :title="
            unreadCount
              ? t('notificationBatch.markAllUnreadMessagesAsRead')
              : t('notificationBatch.noUnreadMessages')
          "
          @click="markAllRead"
        >
          {{ t("notificationBatch.markAllAsRead") }}
        </el-button>
        <el-button
          v-if="activeTab !== 'settings'"
          :icon="Refresh"
          @click="activeTab === 'sent' ? loadSent() : load()"
        >
          {{ t("notificationBatch.refresh") }}
        </el-button>
      </div>
    </section>

    <section
      class="center-switcher"
      :aria-label="t('notificationBatch.messageCenterNavigation')"
    >
      <button
        type="button"
        :class="{ active: activeTab === 'inbox' }"
        @click="changeTab('inbox')"
      >
        <el-icon><Bell /></el-icon>
        {{ t("notificationBatch.inbox") }}
        <span v-if="unreadCount">{{ unreadCount }}</span>
      </button>
      <button
        v-if="canSend"
        type="button"
        :class="{ active: activeTab === 'compose' }"
        @click="changeTab('compose')"
      >
        <el-icon><Promotion /></el-icon>
        {{ t("notificationBatch.compose") }}
      </button>
      <button
        v-if="canSend"
        type="button"
        :class="{ active: activeTab === 'sent' }"
        @click="changeTab('sent')"
      >
        <el-icon><Message /></el-icon>
        {{ t("notificationBatch.sent") }}
      </button>
      <button
        type="button"
        :class="{ active: activeTab === 'settings' }"
        @click="changeTab('settings')"
      >
        <el-icon><Setting /></el-icon>
        {{ t("notificationBatch.notificationSettings") }}
      </button>
    </section>

    <template v-if="activeTab === 'inbox'">
      <section class="message-toolbar">
        <el-select
          v-model="category"
          clearable
          :placeholder="t('businessLabels.allTypes')"
          @change="load(true)"
        >
          <el-option
            v-for="(meta, value) in categories"
            :key="value"
            :label="meta.label"
            :value="value"
          />
        </el-select>
        <el-input
          v-model="keyword"
          clearable
          :prefix-icon="Search"
          :placeholder="t('notificationBatch.searchTitleOrContent')"
          @keyup.enter="load(true)"
          @clear="load(true)"
        />
        <el-checkbox v-model="unreadOnly" @change="load(true)">{{
          t("notificationBatch.unreadOnly")
        }}</el-checkbox>
      </section>

      <section v-loading="loading" class="message-list">
        <article
          v-for="notification in notifications"
          :key="notification.id"
          class="message-card"
          role="button"
          tabindex="0"
          :class="[
            categoryClass(notification.category),
            { unread: !notification.isRead, linked: notification.linkUrl },
          ]"
          @click="openNotification(notification)"
          @keyup.enter="openNotification(notification)"
        >
          <div class="category-rail" />
          <div class="message-main">
            <header>
              <div class="message-labels">
                <span class="category-label">{{
                  categoryLabel(notification.category)
                }}</span>
                <span v-if="notification.isManual" class="manual-label">{{
                  t("notificationBatch.manuallySent")
                }}</span>
                <span v-if="!notification.isRead" class="unread-label">{{
                  t("notificationBatch.unread")
                }}</span>
              </div>
              <time>{{
                new Date(notification.createdAt).toLocaleString(
                  getDisplayLocale(),
                )
              }}</time>
            </header>
            <h3>{{ notification.title }}</h3>
            <div class="message-preview">
              <RichMessageContent
                :content="notification.content"
                :rich="notification.isManual"
              />
            </div>
            <footer>
              <span>{{
                t("notificationBatch.fromName", {
                  name: notification.senderName,
                })
              }}</span>
              <span v-if="notification.audienceName">
                {{
                  t("notificationBatch.audienceAudience", {
                    audience: notification.audienceName,
                  })
                }}
              </span>
              <span v-if="notification.linkUrl" class="open-link">{{
                t("notificationBatch.viewDetails")
              }}</span>
            </footer>
          </div>
        </article>
        <el-empty
          v-if="!loading && !notifications.length"
          :description="
            unreadOnly
              ? t('notificationBatch.noUnreadMessagesMatchTheFilters')
              : t('notificationBatch.noMessagesMatchTheFilters')
          "
        />
      </section>

      <div v-if="inboxCursors.length || inboxHasMore" class="cursor-pager">
        <el-button
          :disabled="!inboxCursors.length || loading"
          @click="previousInboxPage"
        >
          {{ t("notificationBatch.previousBatch") }}
        </el-button>
        <span>{{ t("notificationBatch.batchPage", { page: inboxPage }) }}</span>
        <el-button
          type="primary"
          :disabled="!inboxHasMore || loading"
          @click="nextInboxPage"
        >
          {{ t("notificationBatch.nextBatch") }}
        </el-button>
      </div>
    </template>

    <template v-else-if="activeTab === 'sent'">
      <section v-loading="sentLoading" class="sent-list">
        <article v-for="item in sentMessages" :key="item.id" class="sent-card">
          <header>
            <span :class="['category-pill', categoryClass(item.category)]">
              {{ categoryLabel(item.category) }}
            </span>
            <time>{{
              new Date(item.createdAt).toLocaleString(getDisplayLocale())
            }}</time>
          </header>
          <h3>{{ item.title }}</h3>
          <RichMessageContent :content="item.content" rich />
          <footer>
            <span>{{ item.audienceName }}</span>
            <b>{{
              t("notificationBatch.countRecipientAccounts", {
                count: item.recipientCount,
              })
            }}</b>
          </footer>
        </article>
        <el-empty
          v-if="!sentLoading && !sentMessages.length"
          :description="t('notificationBatch.noSentMessagesYet')"
        />
      </section>

      <div v-if="sentCursors.length || sentHasMore" class="cursor-pager">
        <el-button
          :disabled="!sentCursors.length || sentLoading"
          @click="previousSentPage"
        >
          {{ t("notificationBatch.previousBatch") }}
        </el-button>
        <span>{{ t("notificationBatch.batchPage", { page: sentPage }) }}</span>
        <el-button
          type="primary"
          :disabled="!sentHasMore || sentLoading"
          @click="nextSentPage"
        >
          {{ t("notificationBatch.nextBatch") }}
        </el-button>
      </div>
    </template>

    <NotificationDeliverySettings v-else-if="activeTab === 'settings'" />
    <NotificationComposer
      v-if="canSend && composerOpened"
      v-show="activeTab === 'compose'"
      @sent="changeTab('sent')"
    />

    <el-dialog
      v-model="selectedNotification"
      width="min(680px, 92vw)"
      class="message-detail-dialog"
      destroy-on-close
    >
      <template #header>
        <div v-if="selectedNotification" class="message-detail-heading">
          <span
            :class="[
              'category-pill',
              categoryClass(selectedNotification.category),
            ]"
          >
            {{ categoryLabel(selectedNotification.category) }}
          </span>
          <h3>{{ selectedNotification.title }}</h3>
          <small>
            {{ selectedNotification.senderName }} ·
            {{
              new Date(selectedNotification.createdAt).toLocaleString(
                getDisplayLocale(),
              )
            }}
          </small>
        </div>
      </template>
      <RichMessageContent
        v-if="selectedNotification"
        :content="selectedNotification.content"
        :rich="selectedNotification.isManual"
      />
    </el-dialog>
  </div>
</template>

<style scoped>
.message-center {
  --message-blue: var(--indigo);
  --message-ink: var(--ink);
  --message-line: var(--line);
}

.message-intro {
  align-items: center;
}

.intro-actions {
  display: flex;
  align-items: center;
  gap: 10px;
}

.unread-summary {
  display: grid;
  grid-template-columns: auto auto;
  align-items: baseline;
  gap: 8px;
  min-width: 108px;
  padding: 8px 12px;
  color: #1d4ed8;
  background: #f3f5fa;
  border: 1px solid var(--message-line);
  border-left: 3px solid var(--teal);
  border-radius: var(--el-border-radius-base);
}

.unread-summary span {
  font-size: 12px;
}

.unread-summary b {
  font-size: 24px;
  line-height: 1;
}

.unread-summary.quiet {
  color: var(--muted);
  background: var(--surface-muted);
  border-color: #e2e8f0;
  border-left-color: #aab2c0;
}

.center-switcher {
  display: flex;
  gap: 4px;
  padding: 4px;
  width: fit-content;
  background: #f1f3f6;
  border: 1px solid var(--message-line);
  border-radius: var(--el-border-radius-base);
}

.center-switcher button {
  display: inline-flex;
  align-items: center;
  gap: 7px;
  min-height: 36px;
  padding: 0 15px;
  color: var(--muted);
  background: transparent;
  border: 0;
  border-radius: var(--radius-sm);
  cursor: pointer;
}

.center-switcher button.active {
  color: var(--indigo);
  background: var(--surface);
  box-shadow: 0 1px 3px rgb(15 23 42 / 10%);
  font-weight: 600;
}

.center-switcher button > span {
  min-width: 18px;
  padding: 1px 5px;
  color: #fff;
  background: var(--message-blue);
  border-radius: var(--radius-card);
  font-size: 11px;
  line-height: 16px;
}

.message-toolbar {
  display: grid;
  grid-template-columns: 160px minmax(220px, 420px) auto auto;
  align-items: center;
  gap: 12px;
  padding: 14px 16px;
  background: var(--surface);
  border: 1px solid var(--message-line);
  border-radius: 0;
}

.message-list,
.sent-list {
  display: grid;
  gap: 10px;
}

.message-card {
  position: relative;
  display: flex;
  min-height: 138px;
  overflow: hidden;
  background: var(--surface);
  border: 1px solid var(--message-line);
  border-radius: 0;
  cursor: pointer;
  transition:
    transform 0.15s ease,
    box-shadow 0.15s ease,
    border-color 0.15s ease;
}

.message-card:hover {
  border-color: #c7d2e2;
  box-shadow: 0 8px 22px rgb(15 23 42 / 7%);
  transform: translateY(-1px);
}

.message-card:focus-visible {
  outline: 2px solid var(--indigo);
  outline-offset: 2px;
}

.message-card.unread {
  background: linear-gradient(90deg, #f7faff 0, #fff 42%);
  border-color: #bfdbfe;
}

.category-rail {
  width: 5px;
  flex: 0 0 5px;
  background: #64748b;
}

.message-card.approval .category-rail {
  background: #d97706;
}
.message-card.schedule .category-rail {
  background: #7c3aed;
}
.message-card.grade .category-rail {
  background: #059669;
}
.message-card.attendance .category-rail {
  background: #db2777;
}
.message-card.selection .category-rail {
  background: #0891b2;
}
.message-card.warning .category-rail {
  background: #dc2626;
}

.message-main {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-width: 0;
  padding: 17px 20px 15px;
  color:var(--muted);
}

.message-main header,
.sent-card header,
.sent-card footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.message-labels {
  display: flex;
  align-items: center;
  gap: 7px;
}

.category-label,
.manual-label,
.unread-label,
.category-pill {
  padding: 2px 7px;
  border-radius: var(--radius-xs);
  font-size: 11px;
  font-weight: 600;
}

.category-label {
  color:var(--ink);
  background: #eef2f7;
}

.manual-label {
  color: #075985;
  background: #e0f2fe;
}

.unread-label {
  color: #1d4ed8;
  background: #dbeafe;
}

.message-main time,
.sent-card time {
  color:var(--muted);
  font-size: 12px;
}

.message-main h3,
.sent-card h3 {
  margin: 11px 0 6px;
  color: var(--message-ink);
  font-size: 16px;
}

.message-main p,
.sent-card p {
  margin: 0;
  color:var(--muted);
  font-size: 13px;
  line-height: 1.7;
  white-space: pre-wrap;
}

.message-preview {
  max-height: 7.2em;
  overflow: hidden;
  position: relative;
}

.message-preview::after {
  content: "";
  position: absolute;
  right: 0;
  bottom: 0;
  width: 35%;
  height: 1.7em;
  pointer-events: none;
  background: linear-gradient(90deg, transparent, #fff 58%);
}

.message-card.unread .message-preview::after {
  background: linear-gradient(90deg, transparent, #fff 58%);
}

.message-main footer {
  display: flex;
  flex-wrap: wrap;
  gap: 8px 18px;
  margin-top: auto;
  padding-top: 12px;
  color:var(--muted);
  font-size: 12px;
}

.open-link {
  margin-left: auto;
  color: var(--message-blue);
  font-weight: 600;
}

.sent-card {
  padding: 18px 20px;
  background: var(--surface);
  border: 1px solid var(--message-line);
  border-radius: 0;
}

.sent-card footer {
  margin-top: 15px;
  padding-top: 12px;
  color:var(--muted);
  border-top: 1px solid #eef2f6;
  font-size: 12px;
}

.sent-card footer b {
  color:var(--ink);
}

.category-pill {
  color:var(--ink);
  background: #eef2f7;
}

.category-pill.grade {
  color: #047857;
  background: #d1fae5;
}

.message-detail-heading {
  padding-right: 28px;
}

.message-detail-heading h3 {
  margin: 10px 0 5px;
  color: var(--ink);
  font-size: 20px;
}

.message-detail-heading small {
  color: var(--muted);
  font-size: 10px;
}

:deep(.message-detail-dialog .el-dialog__body) {
  padding-top: 8px;
  color:var(--ink);
  line-height: 1.75;
}

@media (max-width: 760px) {
  .message-intro,
  .intro-actions {
    align-items: stretch;
  }

  .intro-actions {
    flex-wrap: wrap;
  }

  .unread-summary {
    flex: 1;
  }

  .center-switcher {
    width: 100%;
  }

  .center-switcher button {
    flex: 1;
    justify-content: center;
    padding: 0 8px;
  }

  .message-toolbar {
    grid-template-columns: 1fr;
  }

  .message-card {
    min-height: 0;
  }

  .message-main header,
  .sent-card header {
    align-items: flex-start;
    flex-direction: column;
  }

  .open-link {
    width: 100%;
    margin-left: 0;
  }

}
</style>
