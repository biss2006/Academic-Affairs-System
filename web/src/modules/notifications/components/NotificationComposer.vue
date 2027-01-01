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
<style scoped src="./NotificationComposer.css"></style>
