<script setup lang="ts">
import { reactive, ref, watch } from "vue";
import { Delete, Refresh } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";
import { getDisplayLocale } from "../../../i18n";
import { useI18n } from "vue-i18n";

const { t } = useI18n();
const props = defineProps<{ courseId: string; courseName?: string; revision: number }>();
const commentContent = defineModel<string>("content", { default: "" });
const commentAnonymous = defineModel<boolean>("anonymous", { default: false });

interface GradeAnalyticsComment {
  id: string;
  content: string;
  isAnonymous: boolean;
  authorName: string;
  createdAt: string;
  canDelete: boolean;
  replyCount: number;
  likeCount: number;
  insightfulCount: number;
  agreeCount: number;
  hasLiked: boolean;
  hasInsightful: boolean;
  hasAgreed: boolean;
  replies?: GradeAnalyticsComment[];
  repliesHasMore?: boolean;
  repliesNextCursor?: { createdAt: string; id: string };
}

const comments = ref<GradeAnalyticsComment[]>([]);
const commentsLoading = ref(false);
const commentSubmitting = ref(false);
const commentsHasMore = ref(false);
const commentsNextCursor = ref<{ createdAt: string; id: string }>();
const replyDrafts = reactive<Record<string, string>>({});
const replyAnonymous = reactive<Record<string, boolean>>({});
const replyOpen = reactive<Record<string, boolean>>({});
const replying = reactive<Record<string, boolean>>({});
const replyLoading = reactive<Record<string, boolean>>({});

let listRequest = 0;
async function loadComments(reset = false) {
  if (!reset && commentsLoading.value) return;
  const request = ++listRequest;
  const courseId = props.courseId;
  if (reset) {
    comments.value = [];
    commentsHasMore.value = false;
    commentsNextCursor.value = undefined;
  }
  commentsLoading.value = true;
  try {
    const data = (
      await http.get(`/grade-analytics/courses/${courseId}/comments`, {
        params:
          reset || !commentsNextCursor.value
            ? undefined
            : {
                beforeCreatedAt: commentsNextCursor.value.createdAt,
                beforeId: commentsNextCursor.value.id,
              },
      })
    ).data;
    if (request !== listRequest) return;
    comments.value.push(...data.items);
    commentsHasMore.value = data.hasMore;
    commentsNextCursor.value = data.nextCursor ?? undefined;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    if (request === listRequest) commentsLoading.value = false;
  }
}

async function submitComment() {
  const courseId = props.courseId;
  if (commentSubmitting.value) return;
  const content = commentContent.value.trim();
  if (!content) {
    ElMessage.warning(t("discussion.messages.enterContent"));
    return;
  }
  commentSubmitting.value = true;
  try {
    await http.post(`/grade-analytics/courses/${courseId}/comments`, {
      content,
      isAnonymous: commentAnonymous.value,
    });
    commentContent.value = "";
    await loadComments(true);
    ElMessage.success(
      commentAnonymous.value
        ? t("gradeAnalyticsScript.anonymousCommentPublished")
        : t("gradeAnalyticsScript.namedCommentPublished"),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    commentSubmitting.value = false;
  }
}

async function deleteComment(comment: GradeAnalyticsComment) {
  try {
    await ElMessageBox.confirm(
      t("gradeAnalyticsScript.deleteThisCommentThisCannotBeUndone"),
      t("gradeAnalyticsScript.deleteComment"),
      { type: "warning" },
    );
    await http.delete(`/grade-analytics/comments/${comment.id}`);
    for (const item of comments.value) {
      if (!item.replies?.some(reply => reply.id === comment.id)) continue;
      item.replies = item.replies.filter(reply => reply.id !== comment.id);
      item.replyCount = Math.max(0, item.replyCount - 1);
    }
    comments.value = comments.value.filter((item) => item.id !== comment.id);
    ElMessage.success(t("discussion.messages.deleted"));
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function toggleReaction(
  comment: GradeAnalyticsComment,
  type: "Like" | "Insightful" | "Agree",
) {
  const courseId = props.courseId;
  if (!courseId) return;
  try {
    await http.post(
      `/grade-analytics/courses/${courseId}/comments/${comment.id}/reactions/${type}`,
    );
    await loadComments(true);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function toggleReplies(comment: GradeAnalyticsComment) {
  replyOpen[comment.id] = !replyOpen[comment.id];
  if (!replyOpen[comment.id] || comment.replies) return;
  await loadReplies(comment, true);
}

async function loadReplies(comment: GradeAnalyticsComment, reset = false) {
  const courseId = props.courseId;
  if (!courseId) return;
  replyLoading[comment.id] = true;
  try {
    const cursor = reset ? undefined : comment.repliesNextCursor;
    const data = (
      await http.get(
        `/grade-analytics/courses/${courseId}/comments/${comment.id}/replies`,
        {
          params: cursor
            ? { afterCreatedAt: cursor.createdAt, afterId: cursor.id }
            : undefined,
        },
      )
    ).data;
    comment.replies = reset
      ? data.items
      : [...(comment.replies ?? []), ...data.items];
    comment.repliesHasMore = data.hasMore;
    comment.repliesNextCursor = data.nextCursor ?? undefined;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    replyLoading[comment.id] = false;
  }
}

async function submitReply(comment: GradeAnalyticsComment) {
  const courseId = props.courseId;
  const content = replyDrafts[comment.id]?.trim();
  if (!courseId || !content || replying[comment.id]) return;
  replying[comment.id] = true;
  try {
    await http.post(
      `/grade-analytics/courses/${courseId}/comments/${comment.id}/replies`,
      { content, isAnonymous: replyAnonymous[comment.id] === true },
    );
    replyDrafts[comment.id] = "";
    comment.replyCount++;
    await loadReplies(comment, true);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    replying[comment.id] = false;
  }
}

watch(() => props.revision, () => loadComments(true), { immediate: true });
</script>

<template>
  <section
    class="analytics-comments"
    v-loading="commentsLoading"
  >
    <header>
      <div>
        <span>{{ t('displayLabels.discussion') }}</span>
        <h3>
          {{
            t("gradeAnalysisTemplate.nameCourseDiscussion", {
              name: courseName,
            })
          }}
        </h3>
        <p>
          {{
            t(
              "workflowBatch.commentsBelongToThisCourseAnonymousCommentsHideTheNameButTheSystemRetainsTheAuthorForSelfDeletionAndAdministration",
            )
          }}
        </p>
      </div>
      <el-button
        :icon="Refresh"
        circle
        :aria-label="t('workflowBatch.refreshComments')"
        @click="loadComments(true)"
      />
    </header>
    <el-input
      v-model="commentContent"
      type="textarea"
      :rows="3"
      maxlength="1000"
      show-word-limit
      :placeholder="
        t(
          'workflowBatch.shareThoughtsOnGradeTrendsTeachingImprovementsOrStatistics',
        )
      "
    />
    <div class="comment-compose-actions">
      <el-checkbox v-model="commentAnonymous">{{
        t("discussion.anonymousPublish")
      }}</el-checkbox>
      <el-button
        type="primary"
        :loading="commentSubmitting"
        @click="submitComment"
        >{{ t("discussion.publish") }}</el-button
      >
    </div>
    <el-empty
      v-if="!commentsLoading && !comments.length"
      :image-size="64"
      :description="t('discussion.empty')"
    />
    <ol v-else class="comment-list">
      <li v-for="comment in comments" :key="comment.id">
        <div class="comment-meta">
          <strong>{{
            comment.authorName || t("gradeAnalysisTemplate.unnamedUser")
          }}</strong
          ><span v-if="comment.isAnonymous">{{
            t("discussion.anonymous")
          }}</span
          ><time>{{
            new Date(comment.createdAt).toLocaleString(getDisplayLocale())
          }}</time>
        </div>
        <p>{{ comment.content }}</p>
        <div class="comment-actions">
          <el-button
            text
            size="small"
            :type="comment.hasLiked ? 'primary' : 'default'"
            @click="toggleReaction(comment, 'Like')"
            >{{ t("discussion.reactions.Like") }}
            {{ comment.likeCount }}</el-button
          >
          <el-button
            text
            size="small"
            :type="comment.hasInsightful ? 'primary' : 'default'"
            @click="toggleReaction(comment, 'Insightful')"
            >{{ t("discussion.reactions.Insightful") }}
            {{ comment.insightfulCount }}</el-button
          >
          <el-button
            text
            size="small"
            :type="comment.hasAgreed ? 'primary' : 'default'"
            @click="toggleReaction(comment, 'Agree')"
            >{{ t("discussion.reactions.Agree") }}
            {{ comment.agreeCount }}</el-button
          >
          <el-button text size="small" @click="toggleReplies(comment)"
            >{{ t("discussion.reply")
            }}{{
              comment.replyCount ? ` (${comment.replyCount})` : ""
            }}</el-button
          >
          <el-button
            v-if="comment.canDelete"
            text
            type="danger"
            size="small"
            :icon="Delete"
            @click="deleteComment(comment)"
            >{{ t("businessLabels.delete") }}</el-button
          >
        </div>
        <div
          v-if="replyOpen[comment.id]"
          class="reply-panel"
          v-loading="replyLoading[comment.id]"
        >
          <ol v-if="comment.replies?.length" class="reply-list">
            <li v-for="reply in comment.replies" :key="reply.id">
              <div class="comment-meta">
                <strong>{{ reply.authorName }}</strong
                ><span v-if="reply.isAnonymous">{{
                  t("discussion.anonymous")
                }}</span
                ><time>{{
                  new Date(reply.createdAt).toLocaleString(getDisplayLocale())
                }}</time>
              </div>
              <p>{{ reply.content }}</p>
              <el-button
                v-if="reply.canDelete"
                text
                type="danger"
                size="small"
                @click="deleteComment(reply)"
                >{{ t("businessLabels.delete") }}</el-button
              >
            </li>
          </ol>
          <el-button
            v-if="comment.repliesHasMore"
            text
            size="small"
            :loading="replyLoading[comment.id]"
            @click="loadReplies(comment)"
            >{{ t("discussion.loadMoreReplies") }}</el-button
          >
          <el-input
            v-model="replyDrafts[comment.id]"
            type="textarea"
            :rows="2"
            maxlength="1000"
            show-word-limit
            :placeholder="t('discussion.replyPlaceholder')"
          />
          <div class="reply-compose">
            <el-checkbox v-model="replyAnonymous[comment.id]">{{
              t("discussion.anonymousReply")
            }}</el-checkbox
            ><el-button
              type="primary"
              size="small"
              :loading="replying[comment.id]" @click="submitReply(comment)"
              >{{ t("discussion.reply") }}</el-button
            >
          </div>
        </div>
      </li>
    </ol>
    <div v-if="commentsHasMore" class="comment-load-more">
      <el-button :loading="commentsLoading" @click="loadComments()">{{
        t("discussion.loadMoreComments")
      }}</el-button>
    </div>
  </section>
</template>

<style scoped>
.analytics-comments {
  margin-top: 26px;
  padding: 22px;
  background: var(--surface);
  border: 1px solid var(--line);
  box-shadow: 0 10px 28px rgb(24 50 79 / 5%);
}
.analytics-comments > header {
  display: flex;
  justify-content: space-between;
  gap: 18px;
  margin-bottom: 16px;
}
.analytics-comments header span {
  color:var(--muted);
  font:
    10px Consolas,
    monospace;
  letter-spacing: 0.08em;
}
.analytics-comments h3 {
  margin: 5px 0;
  color: var(--ink);
  font-size: 17px;
}
.analytics-comments header p {
  margin: 0;
  color: var(--muted);
  font-size: 12px;
}
.comment-compose-actions {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  margin-top: 10px;
}
.comment-list {
  display: grid;
  gap: 0;
  margin: 18px 0 0;
  padding: 0;
  list-style: none;
  border-top: 1px solid var(--line);
}
.comment-list li {
  padding: 15px 0;
  border-bottom: 1px solid var(--line);
}
.comment-meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  color: var(--muted);
  font-size: 12px;
}
.comment-meta strong {
  color: var(--ink);
  font-size: 13px;
}
.comment-meta span {
  padding: 2px 6px;
  color: #75511d;
  background: #fff6e7;
  border-radius: var(--radius-card);
  font-size: 10px;
}
.comment-meta time {
  margin-left: auto;
}
.comment-list p {
  margin: 9px 0 6px;
  color: var(--text-secondary);
  white-space: pre-wrap;
  word-break: break-word;
}
.comment-actions,
.reply-compose {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px;
}
.reply-panel {
  margin-top: 12px;
  padding: 12px;
  background: var(--surface-muted);
  border-left: 3px solid var(--line);
}
.reply-list {
  display: grid;
  gap: 10px;
  margin: 0 0 12px;
  padding: 0;
  list-style: none;
}
.reply-list li {
  padding-bottom: 10px;
}
.reply-compose {
  justify-content: space-between;
  margin-top: 8px;
}
.comment-load-more {
  margin-top: 16px;
  text-align: center;
}
@media (max-width: 820px) {
  .analytics-comments {
    padding: 18px 14px;
  }
}
</style>
