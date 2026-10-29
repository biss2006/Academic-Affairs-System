<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'

const props = defineProps<{ student: boolean; records?: any[] }>()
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

const statusLabels: Record<string, string> = {
  Submitted: '待教师处理', Withdrawn: '已撤回', Rejected: '异议未支持',
  ModificationPending: '成绩修改审批中', Resolved: '已处理并生效',
  ModificationRejected: '成绩修改未获批准',
}
const resultOptions = computed(() => selected.value?.evaluationMethod === 'PassFail'
  ? [{ value: 'Pass', label: '通过' }, { value: 'Fail', label: '不通过' }]
  : ['A', 'B', 'C', 'D', 'E'].map(value => ({ value, label: value })))

async function load() {
  loading.value = true
  try {
    if (props.student) {
      items.value = (await http.get('/grade-appeals/mine')).data ?? []
      total.value = items.value.length
    } else {
      const { data } = await http.get('/grade-appeals/review', {
        params: { status: status.value || undefined, page: page.value, pageSize: 20 },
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
  if (createForm.reason.trim().length < 10) return ElMessage.warning('请至少填写 10 个字，说明成绩存在的具体问题')
  try {
    await http.post('/grade-appeals', createForm)
    dialog.value = false
    ElMessage.success('成绩异议已提交，请等待任课教师处理')
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function withdraw(row: any) {
  try {
    await ElMessageBox.confirm('撤回后如仍在申诉期内可以重新提交，确认撤回？', '撤回成绩异议')
    await http.post(`/grade-appeals/${row.id}/withdraw`)
    ElMessage.success('已撤回')
    await load()
  } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}

function openReview(row: any) {
  selected.value = row
  Object.assign(reviewForm, { accepted: false, response: '', requestedScore: undefined, requestedResult: '' })
  reviewDialog.value = true
}

async function review() {
  if (!reviewForm.response.trim()) return ElMessage.warning('请填写教师处理意见')
  if (reviewForm.accepted && selected.value.evaluationMethod === 'Percentage' && reviewForm.requestedScore == null)
    return ElMessage.warning('请填写拟调整后的百分制成绩')
  if (reviewForm.accepted && selected.value.evaluationMethod !== 'Percentage' && !reviewForm.requestedResult)
    return ElMessage.warning('请选择拟调整后的最终评价')
  try {
    await http.post(`/grade-appeals/${selected.value.id}/review`, {
      accepted: reviewForm.accepted,
      response: reviewForm.response,
      requestedScore: reviewForm.accepted ? reviewForm.requestedScore : null,
      requestedResult: reviewForm.accepted ? reviewForm.requestedResult || null : null,
    })
    reviewDialog.value = false
    ElMessage.success(reviewForm.accepted ? '已转入成绩修改审批' : '成绩异议已答复')
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

defineExpose({ openForRecord, load })
onMounted(load)
</script>

<template>
  <section class="appeal-panel" v-loading="loading">
    <header>
      <div><b>{{ student ? '我的成绩异议' : '成绩异议处理' }}</b><small>{{ student ? '仅可对申诉期内已发布成绩提出异议' : '教师答复后，可将认可的异议转入现有三级成绩修改审批' }}</small></div>
      <div v-if="!student"><el-select v-model="status" clearable placeholder="全部状态" @change="page=1;load()"><el-option v-for="(label,key) in statusLabels" :key="key" :value="key" :label="label" /></el-select><el-button @click="load">刷新</el-button></div>
    </header>
    <el-table :data="items" empty-text="暂无成绩异议">
      <el-table-column v-if="!student" label="学生" width="160"><template #default="{row}"><b>{{row.studentName}}</b><br><small>{{row.studentNumber}}</small></template></el-table-column>
      <el-table-column label="课程" min-width="180"><template #default="{row}"><b>{{row.courseName}}</b><br><small>{{row.courseCode}}</small></template></el-table-column>
      <el-table-column prop="reason" label="异议理由" min-width="260" show-overflow-tooltip />
      <el-table-column label="状态" width="150"><template #default="{row}"><el-tag effect="plain">{{statusLabels[row.status] ?? row.status}}</el-tag></template></el-table-column>
      <el-table-column prop="teacherResponse" label="处理意见" min-width="220" show-overflow-tooltip />
      <el-table-column label="操作" width="120"><template #default="{row}"><el-button v-if="student && row.status==='Submitted'" link type="danger" @click="withdraw(row)">撤回</el-button><el-button v-if="!student && row.status==='Submitted'" link type="primary" @click="openReview(row)">处理</el-button></template></el-table-column>
    </el-table>
    <el-pagination v-if="!student && total>20" v-model:current-page="page" :page-size="20" :total="total" layout="total, prev, pager, next" @change="load" />
  </section>

  <el-dialog v-model="dialog" title="提出成绩异议" width="560px">
    <p v-if="selected"><b>{{selected.courseName}}</b> · 当前成绩 {{selected.totalScore ?? selected.result ?? '—'}}</p>
    <el-input v-model="createForm.reason" type="textarea" :rows="5" maxlength="1000" show-word-limit placeholder="请具体说明成绩项目、计算或记录中可能存在的问题" />
    <template #footer><el-button @click="dialog=false">取消</el-button><el-button type="primary" @click="submit">提交异议</el-button></template>
  </el-dialog>

  <el-dialog v-model="reviewDialog" title="处理成绩异议" width="620px">
    <el-descriptions v-if="selected" :column="1" border><el-descriptions-item label="学生">{{selected.studentName}}（{{selected.studentNumber}}）</el-descriptions-item><el-descriptions-item label="课程">{{selected.courseName}}</el-descriptions-item><el-descriptions-item label="异议理由">{{selected.reason}}</el-descriptions-item></el-descriptions>
    <el-form label-position="top" class="review-form">
      <el-form-item label="处理结论"><el-radio-group v-model="reviewForm.accepted"><el-radio-button :value="false">说明后不支持</el-radio-button><el-radio-button :value="true">认可并发起成绩修改</el-radio-button></el-radio-group></el-form-item>
      <el-form-item v-if="reviewForm.accepted && selected?.evaluationMethod==='Percentage'" label="拟调整后成绩" required><el-input-number v-model="reviewForm.requestedScore" :min="0" :max="100" :precision="1" /></el-form-item>
      <el-form-item v-if="reviewForm.accepted && selected?.evaluationMethod!=='Percentage'" label="拟调整后评价" required><el-select v-model="reviewForm.requestedResult"><el-option v-for="item in resultOptions" :key="item.value" :value="item.value" :label="item.label" /></el-select></el-form-item>
      <el-form-item label="教师处理意见" required><el-input v-model="reviewForm.response" type="textarea" :rows="4" maxlength="1000" show-word-limit /></el-form-item>
    </el-form>
    <template #footer><el-button @click="reviewDialog=false">取消</el-button><el-button type="primary" @click="review">确认处理</el-button></template>
  </el-dialog>
</template>

<style scoped>
.appeal-panel{margin:16px 0;border:1px solid var(--line);background:#fff}.appeal-panel>header{display:flex;justify-content:space-between;gap:16px;align-items:center;padding:14px 16px;border-bottom:1px solid var(--line)}.appeal-panel>header div{display:flex;gap:10px;align-items:center;flex-wrap:wrap}.appeal-panel small{color:var(--muted)}.review-form{margin-top:18px}
</style>
