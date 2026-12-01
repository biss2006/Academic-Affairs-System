<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'

const props = defineProps<{ student: boolean; records?: any[] }>()
const route = useRoute()
const router = useRouter()
const targetId = computed(() => typeof route.query.appealId === 'string' ? route.query.appealId : undefined)
const loading = ref(false)
const items = ref<any[]>([])
const total = ref(0)
const page = ref(1)
const status = ref('')
const dialog = ref(false)
const reviewDialog = ref(false)
const selected = ref<any>(null)
const createForm = reactive({ gradeRecordId: '', reason: '' })
const reviewForm = reactive({ accepted: false, response: '', requestedScore: undefined as number | undefined, requestedResult: '' })
const { t, locale } = useI18n()

const statusValues = ['Submitted', 'Withdrawn', 'Rejected', 'ModificationPending', 'Resolved', 'ModificationRejected']
const statusLabel = (value: string) => t(`gradeAppeal.statuses.${value}`)
const resultOptions = computed(() => selected.value?.evaluationMethod === 'PassFail'
  ? [{ value: 'Pass', label: t('gradeAppeal.pass') }, { value: 'Fail', label: t('gradeAppeal.fail') }]
  : ['A', 'B', 'C', 'D', 'E'].map(value => ({ value, label: value })))

async function load() {
  loading.value = true
  try {
    if (props.student) {
      items.value = (await http.get('/grade-appeals/mine')).data ?? []
      total.value = items.value.length
    } else {
      const { data } = await http.get('/grade-appeals/review', {
        params: { status: status.value || undefined, page: page.value, pageSize: 20, id: targetId.value },
      })
      items.value = data.items ?? []
      total.value = data.total ?? 0
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

function openForRecord(record: any) {
  createForm.gradeRecordId = record.id
  createForm.reason = ''
  selected.value = record
  dialog.value = true
}

async function submit() {
  if (createForm.reason.trim().length < 10) return ElMessage.warning(t('gradeAppeal.messages.reasonLength'))
  try {
    await http.post('/grade-appeals', createForm)
    dialog.value = false
    ElMessage.success(t('gradeAppeal.messages.submitted'))
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function withdraw(row: any) {
  try {
    await ElMessageBox.confirm(t('gradeAppeal.messages.withdrawConfirm'), t('gradeAppeal.messages.withdrawTitle'))
    await http.post(`/grade-appeals/${row.id}/withdraw`)
    ElMessage.success(t('gradeAppeal.messages.withdrawn'))
    await load()
  } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}

function openReview(row: any) {
  selected.value = row
  Object.assign(reviewForm, { accepted: false, response: '', requestedScore: undefined, requestedResult: '' })
  reviewDialog.value = true
}

async function downloadForm(row: any) {
  try { await downloadApiFile(`/grade-appeals/${row.id}/form.docx`, 'grade-appeal.docx') }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function review() {
  if (!reviewForm.response.trim()) return ElMessage.warning(t('gradeAppeal.messages.responseRequired'))
  if (reviewForm.accepted && selected.value.evaluationMethod === 'Percentage' && reviewForm.requestedScore == null)
    return ElMessage.warning(t('gradeAppeal.messages.scoreRequired'))
  if (reviewForm.accepted && selected.value.evaluationMethod !== 'Percentage' && !reviewForm.requestedResult)
    return ElMessage.warning(t('gradeAppeal.messages.resultRequired'))
  try {
    await http.post(`/grade-appeals/${selected.value.id}/review`, {
      accepted: reviewForm.accepted,
      response: reviewForm.response,
      requestedScore: reviewForm.accepted ? reviewForm.requestedScore : null,
      requestedResult: reviewForm.accepted ? reviewForm.requestedResult || null : null,
    })
    reviewDialog.value = false
    ElMessage.success(t(reviewForm.accepted ? 'gradeAppeal.messages.modificationPending' : 'gradeAppeal.messages.responded'))
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

defineExpose({ openForRecord, load })
onMounted(load)
</script>

<template>
  <section class="appeal-panel" v-loading="loading">
    <el-alert v-if="!student && targetId" :closable="false" type="info" show-icon>
      {{ locale.startsWith('zh') ? '正在查看审批中心指定的成绩异议。' : 'Showing the grade appeal selected in the approval center.' }}
      <el-button link type="primary" @click="router.replace({ query: {} }).then(() => { page = 1; load() })">{{ locale.startsWith('zh') ? '查看全部' : 'Show all' }}</el-button>
    </el-alert>
    <header>
      <div><b>{{ t(student ? 'gradeAppeal.myTitle' : 'gradeAppeal.reviewTitle') }}</b><small>{{ t(student ? 'gradeAppeal.myDescription' : 'gradeAppeal.reviewDescription') }}</small></div>
      <div v-if="!student" class="appeal-filters"><el-select v-model="status" clearable :placeholder="t('gradeAppeal.allStatuses')" @change="page=1;load()"><el-option v-for="key in statusValues" :key="key" :value="key" :label="statusLabel(key)" /></el-select><el-button @click="load">{{ t('gradeAppeal.refresh') }}</el-button></div>
    </header>
    <el-table :data="items" :empty-text="t('gradeAppeal.empty')">
      <el-table-column v-if="!student" :label="t('gradeAppeal.student')" width="160"><template #default="{row}"><b>{{row.studentName}}</b><br><small>{{row.studentNumber}}</small></template></el-table-column>
      <el-table-column :label="t('gradeAppeal.course')" min-width="180"><template #default="{row}"><b>{{row.courseName}}</b><br><small>{{row.courseCode}}</small></template></el-table-column>
      <el-table-column prop="reason" :label="t('gradeAppeal.reason')" min-width="260" show-overflow-tooltip />
      <el-table-column :label="t('gradeAppeal.status')" width="150"><template #default="{row}"><el-tag effect="plain">{{statusLabel(row.status)}}</el-tag></template></el-table-column>
      <el-table-column prop="teacherResponse" :label="t('gradeAppeal.response')" min-width="220" show-overflow-tooltip />
      <el-table-column :label="t('gradeAppeal.actions')" min-width="180"><template #default="{row}"><el-button link @click="downloadForm(row)">{{ locale.startsWith('zh') ? '下载申请表' : 'Download form' }}</el-button><el-button v-if="student && row.status==='Submitted'" link type="danger" @click="withdraw(row)">{{ t('gradeAppeal.withdraw') }}</el-button><el-button v-if="!student && row.status==='Submitted'" link type="primary" @click="openReview(row)">{{ t('gradeAppeal.review') }}</el-button></template></el-table-column>
    </el-table>
    <el-pagination v-if="!student && total>20" v-model:current-page="page" :page-size="20" :total="total" layout="total, prev, pager, next" @change="load" />
  </section>

  <el-dialog v-model="dialog" :title="t('gradeAppeal.createTitle')" width="560px">
    <p v-if="selected"><b>{{selected.courseName}}</b> · {{ t('gradeAppeal.currentGrade', { grade: selected.totalScore ?? selected.result ?? '—' }) }}</p>
    <el-input v-model="createForm.reason" type="textarea" :rows="5" maxlength="1000" show-word-limit :placeholder="t('gradeAppeal.reasonPlaceholder')" />
    <template #footer><el-button @click="dialog=false">{{ t('gradeAppeal.cancel') }}</el-button><el-button type="primary" @click="submit">{{ t('gradeAppeal.submit') }}</el-button></template>
  </el-dialog>

  <el-dialog v-model="reviewDialog" :title="t('gradeAppeal.handleTitle')" width="620px">
    <el-descriptions v-if="selected" :column="1" border><el-descriptions-item :label="t('gradeAppeal.student')">{{selected.studentName}}（{{selected.studentNumber}}）</el-descriptions-item><el-descriptions-item :label="t('gradeAppeal.course')">{{selected.courseName}}</el-descriptions-item><el-descriptions-item :label="t('gradeAppeal.reason')">{{selected.reason}}</el-descriptions-item></el-descriptions>
    <el-form label-position="top" class="review-form">
      <el-form-item :label="t('gradeAppeal.conclusion')"><el-radio-group v-model="reviewForm.accepted"><el-radio-button :value="false">{{ t('gradeAppeal.reject') }}</el-radio-button><el-radio-button :value="true">{{ t('gradeAppeal.accept') }}</el-radio-button></el-radio-group></el-form-item>
      <el-form-item v-if="reviewForm.accepted && selected?.evaluationMethod==='Percentage'" :label="t('gradeAppeal.requestedScore')" required><el-input-number v-model="reviewForm.requestedScore" :min="0" :max="100" :precision="1" /></el-form-item>
      <el-form-item v-if="reviewForm.accepted && selected?.evaluationMethod!=='Percentage'" :label="t('gradeAppeal.requestedResult')" required><el-select v-model="reviewForm.requestedResult"><el-option v-for="item in resultOptions" :key="item.value" :value="item.value" :label="item.label" /></el-select></el-form-item>
      <el-form-item :label="t('gradeAppeal.teacherResponse')" required><el-input v-model="reviewForm.response" type="textarea" :rows="4" maxlength="1000" show-word-limit /></el-form-item>
    </el-form>
    <template #footer><el-button @click="reviewDialog=false">{{ t('gradeAppeal.cancel') }}</el-button><el-button type="primary" @click="review">{{ t('gradeAppeal.confirm') }}</el-button></template>
  </el-dialog>
</template>

<style scoped>
.appeal-panel{margin:16px 0;border:1px solid var(--line);background:var(--surface)}.appeal-panel>header{display:flex;justify-content:space-between;gap:16px;align-items:center;padding:14px 16px;border-bottom:1px solid var(--line)}.appeal-panel>header>div{display:flex;gap:10px;align-items:center;flex-wrap:wrap}.appeal-panel small{color:var(--muted)}.review-form{margin-top:18px}
.appeal-filters { flex: 0 0 auto; }
.appeal-filters :deep(.el-select) { width: 150px; }
@media (max-width: 600px) { .appeal-panel > header { align-items: flex-start; flex-direction: column; } .appeal-filters { width: 100%; } .appeal-filters :deep(.el-select) { flex: 1; min-width: 120px; } }
</style>
