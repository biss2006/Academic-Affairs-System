<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed, onMounted, reactive, ref, toRef } from "vue";
import { Filter, Search, User } from "@element-plus/icons-vue";
import NotificationDraftForm from "./NotificationDraftForm.vue";
import { ElMessage, ElMessageBox } from "element-plus";
import { useNotificationRecipients } from "../composables/useNotificationRecipients";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();
const emit = defineEmits<{ sent: [] }>();
const sending = ref(false);
const messageForm = reactive({
  teachingTaskId: undefined as string | undefined,
  title: "",
  content: "",
});

const {
  composer, composerLoading, loadComposer, recipientMode, recipientCount, audienceName,
  recipientLoading, recipientItems, recipientTotal, recipientFilters, selectedRecipients,
  recipientCursors, recipientPage, recipientHasMore, nextRecipientPage, previousRecipientPage,
  isAdministratorComposer, visibleClasses, visibleTasks, loadRecipients, changeRecipientMode,
  onCollegeChange, isRecipientSelected, toggleRecipient, removeSelectedRecipient,
} = useNotificationRecipients(toRef(messageForm, "teachingTaskId"));

onMounted(loadComposer);

const editorTextLength = computed(() => {
  const holder = document.createElement("div");
  holder.innerHTML = messageForm.content;
  return (holder.textContent ?? "").replace(/\u00a0/g, " ").trim().length;
});

async function sendMessage() {
  if (sending.value || !composer.value || recipientLoading.value) return;
  if (!messageForm.title.trim()) {
    ElMessage.warning(t("notificationBatch.enterAMessageTitle"));
    return;
  }
  if (!editorTextLength.value) {
    ElMessage.warning(t("notificationBatch.enterTheMessageContent"));
    return;
  }
  if (
    composer.value?.audienceType === "TeachingTask" &&
    !messageForm.teachingTaskId
  ) {
    ElMessage.warning(
      t("notificationBatch.selectATeachingClassToReceiveTheMessage"),
    );
    return;
  }
  if (!recipientCount.value) {
    ElMessage.warning(
      t("notificationBatch.noAccountsInThisScopeCanReceiveMessages"),
    );
    return;
  }

  sending.value = true;
  try {
    await ElMessageBox.confirm(
      t(
        "notificationBatch.thisMessageWillBeSentToCountAccountsInAudienceAndCannotBeRecalled",
        { audience: audienceName.value, count: recipientCount.value },
      ),
      t("notificationBatch.confirmSending"),
      {
        type: "warning",
        confirmButtonText: t("notificationBatch.confirmSend"),
        cancelButtonText: t("notificationBatch.continueEditing"),
      },
    );
    const { data } = await http.post("/notifications/send", {
      title: messageForm.title,
      content: messageForm.content,
      teachingTaskId: messageForm.teachingTaskId || null,
      recipientMode: isAdministratorComposer.value
        ? recipientMode.value
        : "Scope",
      recipientFilter:
        recipientMode.value === "Filtered"
          ? {
              collegeId: recipientFilters.collegeId || null,
              role: recipientFilters.role || null,
              administrativeClassId:
                recipientFilters.administrativeClassId || null,
              teachingTaskId: recipientFilters.teachingTaskId || null,
              keyword: recipientFilters.keyword.trim() || null,
            }
          : null,
      recipientUserIds:
        recipientMode.value === "Selected"
          ? selectedRecipients.value.map((item) => item.id)
          : [],
    });
    ElMessage.success(
      t("notificationBatch.sentToCountAccounts", {
        count: data.recipientCount,
      }),
    );
    messageForm.title = "";
    messageForm.content = "";
    selectedRecipients.value = [];
    emit("sent");
  } catch (error) {
    if (error !== "cancel" && error !== "close") {
      ElMessage.error(apiErrorMessage(error));
    }
  } finally {
    sending.value = false;
  }
}

</script>

<template>
  <section
    v-loading="composerLoading"
    class="compose-shell"
  >
    <header class="compose-overview">
      <div>
        <span class="panel-kicker">{{
          t("notificationBatch.recipientScope")
        }}</span>
        <h3>{{ t("notificationBatch.composeAndSendAMessage") }}</h3>
        <p>
          {{
            t(
              "notificationBatch.recipientsAreLimitedByYourDataPermissionsMessagesCannotBeRecalledAfterSending",
            )
          }}
        </p>
      </div>
      <div class="delivery-summary">
        <span>{{ audienceName }}</span>
        <b>{{ recipientCount }}</b>
        <small>{{ t("notificationBatch.recipientAccounts") }}</small>
      </div>
    </header>

    <el-button v-if="!composer && !composerLoading" @click="loadComposer">{{ t("common.reload") }}</el-button>
    <div v-if="composer" class="compose-workspace">
      <section class="recipient-panel">
        <div class="workspace-heading">
          <div>
            <el-icon><User /></el-icon>
            <span>01</span>
          </div>
          <h3>{{ t("notificationBatch.selectRecipients") }}</h3>
        </div>

        <template v-if="isAdministratorComposer">
          <el-segmented
            :model-value="recipientMode"
            class="recipient-mode"
            :options="[
              {
                label: t('notificationBatch.allInPermittedScope'),
                value: 'Scope',
              },
              {
                label: t('notificationBatch.filterRecipients'),
                value: 'Filtered',
              },
              {
                label: t('notificationBatch.selectIndividuals'),
                value: 'Selected',
              },
            ]"
            @change="changeRecipientMode"
          />

          <div v-if="recipientMode !== 'Scope'" class="recipient-filter">
            <div class="filter-heading">
              <el-icon><Filter /></el-icon>
              <span>{{
                t("notificationBatch.filterCandidateAccounts")
              }}</span>
              <small>{{
                t("notificationBatch.countMatchingAccounts", {
                  count: recipientTotal,
                })
              }}</small>
            </div>
            <div class="filter-grid">
              <el-select
                v-if="(composer.colleges?.length ?? 0) > 1"
                v-model="recipientFilters.collegeId"
                clearable
                filterable
                :placeholder="t('businessLabels.allColleges')"
                @change="onCollegeChange"
              >
                <el-option
                  v-for="college in composer.colleges"
                  :key="college.id"
                  :value="college.id"
                  :label="college.name"
                />
              </el-select>
              <el-select
                v-model="recipientFilters.role"
                clearable
                :placeholder="t('notificationBatch.allRoles')"
                @change="loadRecipients(true)"
              >
                <el-option
                  v-for="role in composer.roles"
                  :key="role.value"
                  :value="role.value"
                  :label="role.label"
                />
              </el-select>
              <el-select
                v-model="recipientFilters.administrativeClassId"
                clearable
                filterable
                :placeholder="t('businessLabels.allClasses')"
                @change="loadRecipients(true)"
              >
                <el-option
                  v-for="item in visibleClasses"
                  :key="item.id"
                  :value="item.id"
                  :label="
                    t('notificationBatch.enrolledYearName', {
                      year: item.grade,
                      name: item.name,
                    })
                  "
                />
              </el-select>
              <el-select
                v-model="recipientFilters.teachingTaskId"
                clearable
                filterable
                :placeholder="t('notificationBatch.allTeachingClasses')"
                @change="loadRecipients(true)"
              >
                <el-option
                  v-for="task in visibleTasks"
                  :key="task.id"
                  :value="task.id"
                  :label="`${task.taskNumber} · ${task.courseName}`"
                />
              </el-select>
              <el-input
                v-model="recipientFilters.keyword"
                clearable
                :prefix-icon="Search"
                :placeholder="
                  t(
                    'notificationBatch.nameStudentNumberEmployeeNumberOrAccount',
                  )
                "
                @keyup.enter="loadRecipients(true)"
                @clear="loadRecipients(true)"
              />
              <el-button :icon="Search" @click="loadRecipients(true)">
                {{ t("notificationBatch.search") }}
              </el-button>
            </div>
          </div>

          <div v-if="recipientMode === 'Scope'" class="scope-notice">
            <strong>{{ composer.audienceName }}</strong>
            <span>
              {{
                t(
                  "notificationBatch.thisIncludesEveryEnabledAccountInYourPermittedScopeUseFiltersOrSelectIndividualsToNarrowTheAudience",
                )
              }}
            </span>
          </div>

          <div v-else v-loading="recipientLoading" class="recipient-results">
            <div class="recipient-list">
              <button
                v-for="recipient in recipientItems"
                :key="recipient.id"
                type="button"
                class="recipient-row"
                :class="{ selected: isRecipientSelected(recipient) }"
                :disabled="recipientMode === 'Filtered'"
                @click="toggleRecipient(recipient)"
              >
                <span class="recipient-avatar">
                  {{ recipient.displayName.slice(0, 1) }}
                </span>
                <span class="recipient-identity">
                  <b>{{ recipient.displayName }}</b>
                  <small>
                    {{ recipient.number || recipient.userName }}
                    <template v-if="recipient.className">
                      · {{ recipient.className }}
                    </template>
                  </small>
                </span>
                <span class="recipient-meta">
                  {{
                    recipient.collegeName ||
                    t("notificationBatch.universityAccount")
                  }}
                </span>
                <span
                  v-if="recipientMode === 'Selected'"
                  class="recipient-check"
                >
                  {{
                    isRecipientSelected(recipient)
                      ? t("notificationBatch.selected")
                      : t("notificationBatch.select")
                  }}
                </span>
              </button>
              <el-empty
                v-if="!recipientLoading && !recipientItems.length"
                :description="
                  t('notificationBatch.noEligibleAccountsMatchTheFilters')
                "
              />
            </div>
            <div
              v-if="recipientCursors.length || recipientHasMore"
              class="cursor-pager"
            >
              <el-button
                size="small"
                :disabled="!recipientCursors.length || recipientLoading"
                @click="previousRecipientPage"
                >{{ t("businessLabels.previous") }}</el-button
              >
              <span>{{
                t("notificationBatch.batchPage", { page: recipientPage })
              }}</span>
              <el-button
                size="small"
                type="primary"
                :disabled="!recipientHasMore || recipientLoading"
                @click="nextRecipientPage"
                >{{ t("businessLabels.next") }}</el-button
              >
            </div>
          </div>

          <div
            v-if="recipientMode === 'Selected' && selectedRecipients.length"
            class="selected-recipient-strip"
          >
            <header>
              <b>{{
                t("notificationBatch.countSelected", {
                  count: selectedRecipients.length,
                })
              }}</b>
              <button type="button" @click="selectedRecipients = []">
                {{ t("notificationBatch.clear") }}
              </button>
            </header>
            <div>
              <span
                v-for="recipient in selectedRecipients.slice(0, 12)"
                :key="recipient.id"
              >
                {{ recipient.displayName }}
                <button
                  type="button"
                  :aria-label="
                    t('notificationBatch.removeName', {
                      name: recipient.displayName,
                    })
                  "
                  @click="removeSelectedRecipient(recipient.id)"
                >
                  ×
                </button>
              </span>
              <small v-if="selectedRecipients.length > 12">
                {{
                  t("notificationBatch.countMore", {
                    count: selectedRecipients.length - 12,
                  })
                }}
              </small>
            </div>
          </div>
        </template>

        <el-form-item
          v-else
          :label="t('notificationBatch.recipientTeachingClass')"
          required
        >
          <el-select
            v-model="messageForm.teachingTaskId"
            filterable
            :placeholder="t('notificationBatch.selectATeachingClassYouTeach')"
          >
            <el-option
              v-for="task in composer?.teachingTasks ?? []"
              :key="task.id"
              :value="task.id"
              :label="`${task.taskNumber} · ${task.courseName} (${t('notificationBatch.countPeople', { count: task.recipientCount })})`"
            >
              <div class="task-option">
                <span>{{ task.taskNumber }} · {{ task.courseName }}</span>
                <small
                  >{{ task.termName }} ·
                  {{
                    t("notificationBatch.countPeople", {
                      count: task.recipientCount,
                    })
                  }}</small
                >
              </div>
            </el-option>
          </el-select>
          <small class="field-help">
            {{
              t(
                "notificationBatch.teachersCanSendMessagesOnlyToActiveStudentAccountsInTheirOwnTeachingClasses",
              )
            }}
          </small>
        </el-form-item>
      </section>

      <NotificationDraftForm
        v-model:title="messageForm.title"
        v-model:content="messageForm.content"
        :editor-text-length="editorTextLength"
        :recipient-count="recipientCount"
        :audience-name="audienceName"
        :sending="sending"
        :recipient-loading="recipientLoading"
        @send="sendMessage"
      />
    </div>
  </section>
</template>

<style scoped src="../composerHeading.css"></style>
<style scoped>
.compose-shell {
  background: var(--surface);
  border: 1px solid var(--message-line);
}

.compose-overview {
  min-height: 98px;
  padding: 20px 24px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 24px;
  border-bottom: 1px solid var(--message-line);
  border-left: 3px solid var(--teal);
}

.compose-overview h3 {
  margin: 5px 0 4px;
  color: var(--ink);
  font-size: 19px;
}

.compose-overview p {
  margin: 0;
  color: var(--muted);
  font-size: 11px;
}

.panel-kicker {
  color: var(--teal);
  font:
    700 9px/1.2 Consolas,
    monospace;
  letter-spacing: 0.14em;
}

.delivery-summary {
  min-width: 260px;
  display: grid;
  grid-template-columns: 1fr auto auto;
  align-items: baseline;
  gap: 7px;
  padding: 13px 16px;
  background: var(--surface-muted);
  border: 1px solid var(--message-line);
}

.delivery-summary span {
  overflow: hidden;
  color: var(--muted);
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.delivery-summary b {
  color: var(--indigo);
  font:
    700 27px/1 Consolas,
    monospace;
}

.delivery-summary small {
  color: var(--muted);
  font-size: 10px;
}

.compose-workspace {
  display: grid;
  grid-template-columns: minmax(420px, 0.95fr) minmax(480px, 1.05fr);
  min-height: 650px;
}

.recipient-panel,
.compose-form {
  min-width: 0;
  padding: 24px;
}

.recipient-panel {
  border-right: 1px solid var(--message-line);
  background: var(--surface-muted);
}

.recipient-mode {
  width: 100%;
  margin-bottom: 16px;
  --el-segmented-item-selected-bg-color: var(--indigo);
  --el-segmented-item-selected-color: #fff;
}

.recipient-filter {
  border: 1px solid var(--message-line);
  background: var(--surface);
}

.filter-heading {
  min-height: 43px;
  padding: 0 13px;
  display: flex;
  align-items: center;
  gap: 8px;
  color: var(--ink);
  border-bottom: 1px solid var(--message-line);
  font-size: 11px;
  font-weight: 650;
}

.filter-heading .el-icon {
  color: var(--teal);
}

.filter-heading small {
  margin-left: auto;
  color: var(--muted);
  font-weight: 400;
}

.filter-grid {
  padding: 12px;
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 9px;
}

.filter-grid .el-button {
  margin-left: 0;
}

.scope-notice {
  min-height: 108px;
  padding: 18px;
  display: grid;
  align-content: center;
  gap: 7px;
  border: 1px solid var(--message-line);
  border-left: 3px solid var(--teal);
  background: #f4f8f8;
}

.scope-notice strong {
  color: var(--ink);
  font-size: 14px;
}

.scope-notice span {
  color: var(--muted);
  font-size: 11px;
  line-height: 1.7;
}

.recipient-results {
  min-height: 280px;
  margin-top: 12px;
  display: grid;
  align-content: space-between;
  gap: 12px;
}

.recipient-list {
  display: grid;
  gap: 6px;
}

.recipient-row {
  width: 100%;
  min-width: 0;
  min-height: 52px;
  padding: 7px 9px;
  display: grid;
  grid-template-columns: 34px minmax(120px, 1fr) minmax(80px, auto) auto;
  align-items: center;
  gap: 9px;
  text-align: left;
  color: inherit;
  background: var(--surface);
  border: 1px solid var(--message-line);
  cursor: pointer;
}

.recipient-row:disabled {
  cursor: default;
}

.recipient-row.selected {
  border-color: var(--teal);
  box-shadow: inset 3px 0 var(--teal);
  background: #f4faf9;
}

.recipient-avatar {
  width: 30px;
  height: 30px;
  display: grid;
  place-items: center;
  color: var(--indigo);
  background: #edf0f8;
  font-size: 11px;
  font-weight: 700;
}

.recipient-identity {
  min-width: 0;
  display: grid;
  gap: 3px;
}

.recipient-identity b {
  overflow: hidden;
  color: var(--ink);
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.recipient-identity small,
.recipient-meta {
  overflow: hidden;
  color: var(--muted);
  font-size: 9px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.recipient-check {
  color: var(--indigo);
  font-size: 9px;
  font-weight: 650;
}

.selected-recipient-strip {
  margin-top: 12px;
  padding: 11px 12px;
  border: 1px solid var(--message-line);
  background: var(--surface);
}

.selected-recipient-strip header {
  margin-bottom: 8px;
  display: flex;
  justify-content: space-between;
  color: var(--ink);
  font-size: 10px;
}

.selected-recipient-strip button {
  padding: 0;
  color: var(--indigo);
  background: transparent;
  border: 0;
  cursor: pointer;
}

.selected-recipient-strip > div {
  display: flex;
  flex-wrap: wrap;
  gap: 5px;
}

.selected-recipient-strip > div > span {
  padding: 3px 6px;
  display: inline-flex;
  align-items: center;
  gap: 5px;
  color:var(--ink);
  background: #eef1f5;
  font-size: 9px;
}

.selected-recipient-strip small {
  align-self: center;
  color: var(--muted);
  font-size: 9px;
}

.field-help {
  display: block;
  width: 100%;
  margin-top: 6px;
  color:var(--muted);
  line-height: 1.5;
}

.task-option {
  display: flex;
  justify-content: space-between;
  gap: 20px;
}

.task-option small {
  color:var(--muted);
}

@media (max-width: 760px) {
  .compose-overview {
    align-items: stretch;
    flex-direction: column;
  }

  .delivery-summary {
    min-width: 0;
  }

  .compose-workspace {
    grid-template-columns: 1fr;
  }

  .recipient-panel {
    padding: 18px;
    border-right: 0;
    border-bottom: 1px solid var(--message-line);
  }

  .filter-grid {
    grid-template-columns: 1fr;
  }

  .recipient-row {
    grid-template-columns: 34px minmax(0, 1fr) auto;
  }

  .recipient-meta {
    display: none;
  }

}
</style>
