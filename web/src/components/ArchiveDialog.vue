<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'

const emit = defineEmits<{ changed: [] }>()
const { locale, t } = useI18n()
const visible = ref(false)
const busy = ref(false)
const kind = ref('')
const archived = ref(true)
const reason = ref('')
const previews = ref<any[]>([])
const results = ref<any[]>([])
const history = ref<any[]>([])
const historyId = ref('')
const historyPage = ref(1)
const historyMode = ref(false)
const eligible = computed(() => previews.value.filter(x => !x.error && !x.blockers?.length && x.isArchived !== archived.value))
const title = computed(() => historyMode.value ? t('archive.historyTitle') : archived.value ? t('archive.archivePreview') : t('archive.restorePreview'))
async function open(entityKind: string, rows: { id: string }[], target: boolean) {
  if (!rows.length) { ElMessage.info(t('archive.selectRecords')); return }
  if (rows.length > 100) { ElMessage.warning(t('archive.limit')); return }
  kind.value = entityKind
  archived.value = target
  historyMode.value = false
  reason.value = ''
  previews.value = []
  results.value = []
  visible.value = true
  busy.value = true
  try {
    previews.value = (await http.post(`/archives/${entityKind}/preview`, { ids: rows.map(x => x.id), archived: target })).data
  } catch (e) { ElMessage.error(apiErrorMessage(e)) }
  finally { busy.value = false }
}
async function apply() {
  if (!reason.value.trim() || !eligible.value.length || busy.value) return
  busy.value = true
  try {
    results.value = (await http.post(`/archives/${kind.value}/apply`, {
      ids: eligible.value.map(x => x.id), archived: archived.value, reason: reason.value.trim(),
    })).data
    emit('changed')
  } catch (e) { ElMessage.error(apiErrorMessage(e)) }
  finally { busy.value = false }
}
async function loadHistory() {
  busy.value = true
  history.value = []
  try { history.value = (await http.get(`/archives/${kind.value}/${historyId.value}/history`, { params: { page: historyPage.value } })).data }
  catch (e) { ElMessage.error(apiErrorMessage(e)) }
  finally { busy.value = false }
}
async function showHistory(entityKind: string, id: string) {
  kind.value = entityKind; historyId.value = id; historyPage.value = 1
  historyMode.value = true; visible.value = true
  await loadHistory()
}
defineExpose({ open, showHistory })
</script>

<template>
  <el-dialog v-model="visible" :title="title" width="min(720px, 94vw)" :close-on-click-modal="!busy" :close-on-press-escape="!busy" :show-close="!busy">
    <div v-loading="busy" class="archive-content">
      <template v-if="historyMode">
        <article v-for="entry in history" :key="entry.id">
          <strong>{{ entry.isArchived ? t('archive.archive') : t('archive.restore') }} · {{ entry.actorName || entry.actorUserId }}</strong>
          <p>{{ new Date(entry.createdAt).toLocaleString(locale) }}</p><p>{{ entry.reason }}</p>
        </article>
        <el-empty v-if="!busy && !history.length" :description="t('archive.noHistory')" />
        <div class="archive-pagination">
          <el-button :disabled="busy || historyPage === 1" @click="historyPage--; loadHistory()">{{ t('archive.previous') }}</el-button>
          <span>{{ t('archive.page', { page: historyPage }) }}</span>
          <el-button :disabled="busy || history.length < 20" @click="historyPage++; loadHistory()">{{ t('archive.next') }}</el-button>
        </div>
      </template>
      <template v-else>
        <p>{{ t('archive.eligible', { eligible: eligible.length, total: previews.length }) }}</p>
        <article v-for="item in previews" :key="item.id">
          <strong>{{ item.name || t('archive.ineligible') }}</strong>
          <p v-if="item.error" class="archive-error">{{ item.error }}</p>
          <template v-else>
            <p>{{ item.isArchived ? t('archive.archived') : t('archive.notArchived') }}<span v-if="item.archivedAt"> · {{ new Date(item.archivedAt).toLocaleString(locale) }}</span></p>
            <p v-if="item.archiveReason">{{ t('archive.reason', { reason: item.archiveReason }) }}</p>
            <p v-if="item.isArchived === archived">{{ t('archive.alreadyTarget') }}</p>
            <p v-for="(blocker, index) in item.blockers" :key="`b${index}`" class="archive-error">
              {{ blocker.message }} <router-link v-if="blocker.link" :to="blocker.link" @click="visible = false">{{ t('archive.handle') }}</router-link>
            </p>
            <p v-for="(notice, index) in item.notices" :key="`n${index}`">{{ notice.message }}</p>
          </template>
        </article>
        <el-form v-if="!results.length" label-position="top">
          <el-form-item :label="archived ? t('archive.archiveReason') : t('archive.restoreReason')">
            <el-input v-model="reason" type="textarea" :rows="3" maxlength="500" show-word-limit :disabled="busy" />
          </el-form-item>
        </el-form>
        <article v-for="result in results" :key="result.id">
          <strong>{{ previews.find(x => x.id === result.id)?.name }}</strong>
          <p :class="{ 'archive-error': !result.success }">{{ result.message }}</p>
        </article>
      </template>
    </div>
    <template #footer>
      <el-button :disabled="busy" @click="visible = false">{{ t('archive.close') }}</el-button>
      <el-button v-if="!historyMode && !results.length" type="primary" :loading="busy" :disabled="!reason.trim() || !eligible.length" @click="apply">
        {{ archived ? t('archive.confirmArchive') : t('archive.confirmRestore') }} ({{ eligible.length }})
      </el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.archive-content { max-height: 65vh; overflow: auto; min-height: 140px; }
article { border-bottom: 1px solid var(--el-border-color-light); padding: 12px 0; overflow-wrap: anywhere; }
p { margin: 6px 0; line-height: 1.6; }
.archive-error { color: var(--el-color-danger); }
.archive-pagination { display: flex; align-items: center; gap: 12px; margin-top: 16px; }
</style>
