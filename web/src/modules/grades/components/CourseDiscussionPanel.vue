<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Delete, Refresh } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../../../api/http'

type Reply = { id: string; content: string; isAnonymous: boolean; authorName: string; createdAt: string; canDelete: boolean }
type ReplyCursor = { createdAt: string; id: string }
type ReactionName = 'Like' | 'Insightful' | 'Agree' | 'Hooray' | 'Heart' | 'Rocket' | 'Eyes' | 'Laugh'
type ReactionOption = { type: ReactionName; emoji: string; label: string; countKey: string; activeKey: string }
type Comment = Reply & { replyCount: number; replies?: Reply[]; repliesHasMore?: boolean; repliesNextCursor?: ReplyCursor; [key: string]: string | number | boolean | Reply[] | ReplyCursor | undefined }
const { locale, t } = useI18n()
const reactionDefinitions = [
  ['Like', '👍', 'likeCount', 'hasLiked'], ['Insightful', '💡', 'insightfulCount', 'hasInsightful'], ['Agree', '🤝', 'agreeCount', 'hasAgreed'], ['Hooray', '🎉', 'hoorayCount', 'hasHoorayed'],
  ['Heart', '❤️', 'heartCount', 'hasHearted'], ['Rocket', '🚀', 'rocketCount', 'hasRocketed'], ['Eyes', '👀', 'eyesCount', 'hasEyed'], ['Laugh', '😄', 'laughCount', 'hasLaughed'],
] as const
const reactionOptions = computed<ReactionOption[]>(() => reactionDefinitions.map(([type, emoji, countKey, activeKey]) => ({ type, emoji, label: t(`discussion.reactions.${type}`), countKey, activeKey })))
const props = defineProps<{ sheetId: string; courseName?: string }>()
const comments = ref<Comment[]>([]); const loading = ref(false); const submitting = ref(false)
const content = ref(''); const anonymous = ref(false); const hasMore = ref(false)
const cursor = ref<{ createdAt: string; id: string }>(); const drafts = reactive<Record<string, string>>({})
const replyAnonymous = reactive<Record<string, boolean>>({}); const replyOpen = reactive<Record<string, boolean>>({}); const replyLoading = reactive<Record<string, boolean>>({})
const base = () => `/grades/sheets/${props.sheetId}/discussion`

async function load(reset = false) {
  if (!props.sheetId) return
  if (reset) { comments.value = []; hasMore.value = false; cursor.value = undefined }
  loading.value = true
  try {
    const data = (await http.get(`${base()}/comments`, { params: reset || !cursor.value ? undefined : { beforeCreatedAt: cursor.value.createdAt, beforeId: cursor.value.id } })).data
    comments.value.push(...data.items); hasMore.value = data.hasMore; cursor.value = data.nextCursor ?? undefined
  } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { loading.value = false }
}
async function submit() {
  const text = content.value.trim(); if (!text) return ElMessage.warning(t('discussion.messages.enterContent'))
  submitting.value = true
  try { await http.post(`${base()}/comments`, { content: text, isAnonymous: anonymous.value }); content.value = ''; await load(true); ElMessage.success(t(anonymous.value ? 'discussion.messages.anonymousPublished' : 'discussion.messages.published')) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { submitting.value = false }
}
function reactionCount(comment: Comment, option: ReactionOption) { return Number(comment[option.countKey] ?? 0) }
function reacted(comment: Comment, option: ReactionOption) { return comment[option.activeKey] === true }
async function react(comment: Comment, type: ReactionName) { try { await http.post(`${base()}/comments/${comment.id}/reactions/${type}`); await load(true) } catch (error) { ElMessage.error(apiErrorMessage(error)) } }
async function toggleReplies(comment: Comment) {
  replyOpen[comment.id] = !replyOpen[comment.id]; if (!replyOpen[comment.id] || comment.replies) return
  await loadReplies(comment, true)
}
async function loadReplies(comment: Comment, reset = false) {
  replyLoading[comment.id] = true
  try {
    const cursor = reset ? undefined : comment.repliesNextCursor
    const data = (await http.get(`${base()}/comments/${comment.id}/replies`, { params: cursor ? { afterCreatedAt: cursor.createdAt, afterId: cursor.id } : undefined })).data
    comment.replies = reset ? data.items : [...(comment.replies ?? []), ...data.items]
    comment.repliesHasMore = data.hasMore
    comment.repliesNextCursor = data.nextCursor ?? undefined
  } catch (error) { ElMessage.error(apiErrorMessage(error)) } finally { replyLoading[comment.id] = false }
}
async function reply(comment: Comment) {
  const text = drafts[comment.id]?.trim(); if (!text) return
  try { await http.post(`${base()}/comments/${comment.id}/replies`, { content: text, isAnonymous: replyAnonymous[comment.id] === true }); drafts[comment.id] = ''; comment.replies = undefined; replyOpen[comment.id] = false; await toggleReplies(comment); await load(true) } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function remove(comment: Reply) {
  try { await ElMessageBox.confirm(t('discussion.messages.deleteConfirm'), t('discussion.messages.deleteTitle'), { type: 'warning' }); await http.delete(`${base()}/comments/${comment.id}`); await load(true); ElMessage.success(t('discussion.messages.deleted')) }
  catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
watch(() => props.sheetId, () => load(true), { immediate: true })
</script>

<template>
  <section class="course-discussion" v-loading="loading">
    <header><div><span>{{ t('displayLabels.courseDiscussion') }}</span><h3>{{ courseName }} · {{ t('discussion.title') }}</h3><p>{{ t('discussion.description') }}</p></div><el-button :icon="Refresh" circle :aria-label="t('discussion.refresh')" @click="load(true)" /></header>
    <el-input v-model="content" type="textarea" :rows="3" maxlength="1000" show-word-limit :placeholder="t('discussion.placeholder')" />
    <div class="compose"><el-checkbox v-model="anonymous">{{ t('discussion.anonymousPublish') }}</el-checkbox><el-button type="primary" :loading="submitting" @click="submit">{{ t('discussion.publish') }}</el-button></div>
    <el-empty v-if="!loading && !comments.length" :image-size="64" :description="t('discussion.empty')" />
    <ol v-else class="comments"><li v-for="comment in comments" :key="comment.id"><div class="meta"><strong>{{ comment.authorName || t('discussion.unnamed') }}</strong><span v-if="comment.isAnonymous">{{ t('discussion.anonymous') }}</span><time>{{ new Date(comment.createdAt).toLocaleString(locale) }}</time></div><p>{{ comment.content }}</p><div class="actions"><div class="reaction-bar"><button v-for="option in reactionOptions.filter(item => reactionCount(comment, item))" :key="option.type" type="button" class="reaction-chip" :class="{ active: reacted(comment, option) }" :aria-label="`${option.label} ${reactionCount(comment, option)}`" @click="react(comment, option.type)">{{ option.emoji }} <span>{{ reactionCount(comment, option) }}</span></button><el-popover placement="top-start" :width="260" trigger="click"><template #reference><el-button class="reaction-add" text size="small" :aria-label="t('discussion.addReaction')">😊</el-button></template><div class="reaction-picker" :aria-label="t('discussion.selectReaction')"><button v-for="option in reactionOptions" :key="option.type" type="button" :class="{ active: reacted(comment, option) }" :aria-label="option.label" @click="react(comment, option.type)"><span>{{ option.emoji }}</span><small>{{ option.label }}</small></button></div></el-popover></div><el-button text size="small" @click="toggleReplies(comment)">{{ t('discussion.reply') }}{{ comment.replyCount ? ` (${comment.replyCount})` : '' }}</el-button><el-button v-if="comment.canDelete" text type="danger" size="small" :icon="Delete" @click="remove(comment)">{{ t('discussion.delete') }}</el-button></div><div v-if="replyOpen[comment.id]" class="replies" v-loading="replyLoading[comment.id]"><ol v-if="comment.replies?.length"><li v-for="item in comment.replies" :key="item.id"><div class="meta"><strong>{{ item.authorName }}</strong><span v-if="item.isAnonymous">{{ t('discussion.anonymous') }}</span><time>{{ new Date(item.createdAt).toLocaleString(locale) }}</time></div><p>{{ item.content }}</p><el-button v-if="item.canDelete" text type="danger" size="small" @click="remove(item)">{{ t('discussion.delete') }}</el-button></li></ol><div v-if="comment.repliesHasMore" class="more"><el-button size="small" :loading="replyLoading[comment.id]" @click="loadReplies(comment)">{{ t('discussion.loadMoreReplies') }}</el-button></div><el-input v-model="drafts[comment.id]" type="textarea" :rows="2" maxlength="1000" show-word-limit :placeholder="t('discussion.replyPlaceholder')" /><div class="compose"><el-checkbox v-model="replyAnonymous[comment.id]">{{ t('discussion.anonymousReply') }}</el-checkbox><el-button type="primary" size="small" @click="reply(comment)">{{ t('discussion.reply') }}</el-button></div></div></li></ol>
    <div v-if="hasMore" class="more"><el-button :loading="loading" @click="load()">{{ t('discussion.loadMoreComments') }}</el-button></div>
  </section>
</template>

<style scoped>
.course-discussion { margin-top:18px; padding:22px; background:var(--el-bg-color); border:1px solid var(--el-border-color-lighter); box-shadow:var(--shadow-card); }.course-discussion header { display:flex; justify-content:space-between; gap:18px; margin-bottom:16px; }.course-discussion header span { color:var(--muted); font:10px Consolas,monospace; letter-spacing:.08em; }.course-discussion h3 { margin:5px 0; color:#173f78; font-size:17px; }.course-discussion header p { margin:0; color:var(--muted); font-size:12px; }.compose { display:flex; align-items:center; justify-content:space-between; gap:12px; margin-top:10px; }.comments,.replies ol { display:grid; gap:0; margin:18px 0 0; padding:0; list-style:none; border-top:1px solid var(--el-border-color-lighter); }.comments>li { padding:15px 0; border-bottom:1px solid var(--el-border-color-lighter); }.meta { display:flex; flex-wrap:wrap; align-items:center; gap:8px; color:var(--muted); font-size:12px; }.meta strong { color:#18324f; font-size:13px; }.meta span { padding:2px 6px; color:#75511d; background:#fff6e7; border-radius:var(--radius-card); font-size:10px; }.meta time { margin-left:auto; }.comments p { margin:9px 0 6px; color:var(--text-secondary); white-space:pre-wrap; word-break:break-word; }.actions,.replies .compose { display:flex; flex-wrap:wrap; align-items:center; gap:4px; }.reaction-bar { display:flex; align-items:center; gap:5px; margin-right:4px; }.reaction-chip { display:inline-flex; align-items:center; gap:4px; min-height:27px; padding:2px 8px; color:var(--text-secondary); background:var(--surface-muted); border:1px solid #d8e0ea; border-radius:var(--radius-2xl); cursor:pointer; }.reaction-chip:hover,.reaction-chip.active { color:#174ea6; background:#edf5ff; border-color:#79a8e2; }.reaction-chip span { font:600 11px/1 Consolas,monospace; }.reaction-add { min-width:28px; padding:3px 5px; border:1px dashed #c7d2df; border-radius:var(--radius-2xl); }.reaction-picker { display:grid; grid-template-columns:repeat(4,1fr); gap:6px; }.reaction-picker button { display:grid; gap:2px; padding:7px 3px; color:var(--muted); background:transparent; border:1px solid transparent; border-radius:var(--radius-control); cursor:pointer; }.reaction-picker button:hover,.reaction-picker button.active { color:var(--indigo); background:var(--selection-surface); border-color:var(--selection-border); }.reaction-picker span { font-size:20px; line-height:1; }.reaction-picker small { font-size:10px; }.replies { margin-top:12px; padding:12px; background:var(--surface-muted); border-left:3px solid var(--line); }.replies ol { margin:0 0 12px; border:0; gap:10px; }.replies li { padding-bottom:10px; }.more { margin-top:16px; text-align:center; }@media (max-width:640px) { .course-discussion { padding:18px 14px; } }
</style>
