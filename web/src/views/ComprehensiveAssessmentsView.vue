<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { DataAnalysis, Plus, Refresh, Stamp, Trophy } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import { useAuthStore } from '../stores/auth'

const auth = useAuthStore()
const roles = computed(() => auth.user?.roles ?? [])
const isStudent = computed(() => roles.value.includes('Student') && !roles.value.some(x => ['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'CollegeAdmin', 'Counselor'].includes(x)))
const canEdit = computed(() => roles.value.some(x => ['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin', 'CollegeAdmin'].includes(x)))
const canPublish = computed(() => roles.value.some(x => ['SuperAdmin', 'AcademicAdmin', 'StudentAffairsAdmin'].includes(x)))
const activeTab = ref('batches')
const loading = ref(false)
const saving = ref(false)
const schemes = ref<any[]>([])
const batches = ref<any[]>([])
const terms = ref<any[]>([])
const pending = ref<any[]>([])
const appeals = ref<any[]>([])
const myResults = ref<any[]>([])
const myDeclarations = ref<any[]>([])
const selectedBatch = ref<any>()
const results = ref<any[]>([])
const resultTotal = ref(0)
const resultPage = ref(1)
const resultKeyword = ref('')
const schemeDialog = ref(false)
const editingSchemeId = ref('')
const batchDialog = ref(false)
const declarationDialog = ref(false)
const appealDialog = ref(false)
const reviewTarget = ref<any>()

const sourceOptions = [{ value: 1, label: '学业表现' }, { value: 2, label: '体育健康' }, { value: 3, label: '宿舍卫生' }, { value: 4, label: '日常考勤' }, { value: 5, label: '材料申报' }]
const batchStatusLabels: Record<string | number, string> = { 1: '草稿', 2: '材料采集中', 3: '审核计算', 4: '公示中', 5: '已发布', Draft: '草稿', Collecting: '材料采集中', Reviewing: '审核计算', Publicizing: '公示中', Published: '已发布' }
const declarationStatusLabels: Record<string | number, string> = { 1: '草稿', 2: '待辅导员初审', 3: '待学院复核', 4: '已通过', 5: '已驳回', 6: '已撤回', Draft: '草稿', Submitted: '待辅导员初审', CounselorApproved: '待学院复核', Approved: '已通过', Rejected: '已驳回', Withdrawn: '已撤回' }
const enumCode = (v: any, map: Record<string, number>) => typeof v === 'number' ? v : map[String(v)] ?? 0
const batchStatus = (v: any) => enumCode(v, { Draft: 1, Collecting: 2, Reviewing: 3, Publicizing: 4, Published: 5 })
const declarationStatus = (v: any) => enumCode(v, { Draft: 1, Submitted: 2, CounselorApproved: 3, Approved: 4, Rejected: 5, Withdrawn: 6 })

const schemeForm = reactive<any>({
  name: '本科生综合测评方案', version: 1, rankingScope: 1, publicityDays: 7, notes: '',
  dimensions: [
    { code: 'academic', name: '学业表现', sourceType: 1, weight: 60, maxScore: 100, sortOrder: 1, isRequired: true },
    { code: 'fitness', name: '体育健康', sourceType: 2, weight: 10, maxScore: 100, sortOrder: 2, isRequired: false },
    { code: 'dormitory', name: '宿舍卫生', sourceType: 3, weight: 10, maxScore: 100, sortOrder: 3, isRequired: false },
    { code: 'attendance', name: '日常考勤', sourceType: 4, weight: 10, maxScore: 100, sortOrder: 4, isRequired: true },
    { code: 'honors', name: '荣誉实践', sourceType: 5, weight: 10, maxScore: 100, sortOrder: 5, isRequired: false },
  ],
  rules: [
    { dimensionCode: 'honors', category: '学科竞赛', level: '国家级', score: 20, categoryCap: 40, sortOrder: 1 },
    { dimensionCode: 'honors', category: '学科竞赛', level: '省级', score: 12, categoryCap: 40, sortOrder: 2 },
    { dimensionCode: 'honors', category: '志愿服务', level: '校级', score: 5, categoryCap: 20, sortOrder: 3 },
  ],
})
const batchForm = reactive({ schemeId: '', name: '', academicYear: '', academicTermId: '', notes: '' })
const declarationForm = reactive({ batchId: '', ruleId: '', title: '', occurredOn: '', evidenceDescription: '', evidenceUrl: '' })
const appealForm = reactive({ batchId: '', resultDetailId: '', reason: '' })

const collectingBatches = computed(() => batches.value.filter(x => batchStatus(x.status) === 2))
const declarationRules = computed(() => batches.value.find(x => x.id === declarationForm.batchId)?.rules ?? [])
const selectedScheme = computed(() => schemes.value.find(x => x.id === batchForm.schemeId))
const weightTotal = computed(() => schemeForm.dimensions.reduce((sum: number, x: any) => sum + Number(x.weight || 0), 0))

async function safe(action: () => Promise<void>) { try { await action() } catch (error) { ElMessage.error(apiErrorMessage(error)) } }
async function load() {
  loading.value = true
  await safe(async () => {
    const requests: Promise<any>[] = [http.get('/comprehensive-assessments/batches')]
    if (isStudent.value) requests.push(http.get('/comprehensive-assessments/mine'), http.get('/comprehensive-assessments/declarations/mine'), http.get('/comprehensive-assessments/appeals'))
    else {
      if (canEdit.value) requests.push(http.get('/comprehensive-assessments/schemes'))
      requests.push(http.get('/comprehensive-assessments/declarations/pending'), http.get('/comprehensive-assessments/appeals'))
    }
    const response = await Promise.all(requests)
    batches.value = response[0].data ?? []
    if (isStudent.value) { myResults.value = response[1].data ?? []; myDeclarations.value = response[2].data ?? []; appeals.value = response[3].data ?? [] }
    else {
      let index = 1
      if (canEdit.value) schemes.value = response[index++].data ?? []
      pending.value = response[index++].data ?? []; appeals.value = response[index].data ?? []
    }
  })
  loading.value = false
}
async function loadTerms() { if (!canEdit.value) return; await safe(async () => { terms.value = (await http.get('/base-data/terms')).data ?? [] }) }
async function createScheme() {
  if (weightTotal.value !== 100) return ElMessage.warning('维度权重合计必须为 100%')
  saving.value = true
  await safe(async () => { editingSchemeId.value ? await http.put(`/comprehensive-assessments/schemes/${editingSchemeId.value}`, schemeForm) : await http.post('/comprehensive-assessments/schemes', schemeForm); schemeDialog.value = false; ElMessage.success(editingSchemeId.value ? '测评方案已更新' : '测评方案已保存为草稿'); await load() })
  saving.value = false
}
function newScheme() { editingSchemeId.value = ''; schemeDialog.value = true }
function editScheme(row: any) {
  editingSchemeId.value = row.id
  Object.assign(schemeForm, { name: row.name, version: row.version, rankingScope: enumCode(row.rankingScope, { AdministrativeClass: 1, Major: 2, College: 3 }), publicityDays: row.publicityDays, notes: row.notes ?? '', dimensions: row.dimensions.map((x: any, index: number) => ({ code: x.code, name: x.name, sourceType: enumCode(x.sourceType, { Academic: 1, PhysicalFitness: 2, DormitoryHygiene: 3, Attendance: 4, Declaration: 5 }), weight: x.weight, maxScore: x.maxScore, sortOrder: index + 1, isRequired: x.isRequired })), rules: row.rules.map((x: any, index: number) => ({ dimensionCode: row.dimensions.find((d: any) => d.id === x.comprehensiveAssessmentDimensionId)?.code ?? 'honors', category: x.category, level: x.level, score: x.score, categoryCap: x.categoryCap, sortOrder: index + 1 })) })
  schemeDialog.value = true
}
function addDimension() { const index = schemeForm.dimensions.length + 1; schemeForm.dimensions.push({ code: `custom-${index}`, name: '自定义维度', sourceType: 5, weight: 0, maxScore: 100, sortOrder: index, isRequired: false }) }
function removeDimension(index: number) { const [removed] = schemeForm.dimensions.splice(index, 1); schemeForm.rules = schemeForm.rules.filter((x: any) => x.dimensionCode !== removed.code) }
function addRule() { const dimension = schemeForm.dimensions.find((x: any) => Number(x.sourceType) === 5); if (!dimension) return ElMessage.warning('请先添加“材料申报”来源的维度'); schemeForm.rules.push({ dimensionCode: dimension.code, category: '新类别', level: '校级', score: 0, categoryCap: 20, sortOrder: schemeForm.rules.length + 1 }) }
async function publishScheme(row: any) { await safe(async () => { await http.post(`/comprehensive-assessments/schemes/${row.id}/publish`); ElMessage.success('方案已发布并锁定版本'); await load() }) }
async function createBatch() {
  saving.value = true
  await safe(async () => { await http.post('/comprehensive-assessments/batches', { ...batchForm, academicTermId: batchForm.academicTermId || null }); batchDialog.value = false; ElMessage.success('测评批次已建立'); await load() })
  saving.value = false
}
async function changeStatus(row: any, status: number) { await safe(async () => { await http.post(`/comprehensive-assessments/batches/${row.id}/status`, { status }); ElMessage.success(status === 2 ? '材料采集已开放' : '材料采集已结束'); await load() }) }
async function calculate(row: any) { await safe(async () => { await http.post(`/comprehensive-assessments/batches/${row.id}/calculate`); ElMessage.success('计算任务已进入后台队列'); await load() }) }
async function publicize(row: any) { await safe(async () => { await http.post(`/comprehensive-assessments/batches/${row.id}/publicize`, { note: '综合测评结果公示' }); ElMessage.success('结果已进入公示期'); await load() }) }
async function publish(row: any) {
  try { await ElMessageBox.confirm('正式发布后学生可查看最终结果，确认所有申诉均已处理？', '正式发布', { type: 'warning' }); await http.post(`/comprehensive-assessments/batches/${row.id}/publish`, { note: '综合测评正式结果', force: false }); ElMessage.success('综合测评结果已发布'); await load() } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
async function openResults(row: any, page = 1) { selectedBatch.value = row; resultPage.value = page; await safe(async () => { const { data } = await http.get(`/comprehensive-assessments/batches/${row.id}/results`, { params: { page, pageSize: 30, keyword: resultKeyword.value || undefined } }); results.value = data.items ?? []; resultTotal.value = data.total ?? 0; activeTab.value = 'results' }) }
async function exportResults() { if (!selectedBatch.value) return; await safe(async () => { await downloadApiFile(`/comprehensive-assessments/batches/${selectedBatch.value.id}/export.xlsx`, `${selectedBatch.value.name}-综合测评结果.xlsx`) }) }
async function createDeclaration() { saving.value = true; await safe(async () => { await http.post('/comprehensive-assessments/declarations', declarationForm); declarationDialog.value = false; ElMessage.success('材料草稿已保存'); await load() }); saving.value = false }
async function submitDeclaration(row: any) { await safe(async () => { await http.post(`/comprehensive-assessments/declarations/${row.id}/submit`); ElMessage.success('材料已提交审核'); await load() }) }
async function review(row: any, approved: boolean) {
  reviewTarget.value = row
  try {
    const { value } = await ElMessageBox.prompt(approved ? '可填写审核意见；学院复核时可在意见中说明调分依据。' : '请填写驳回原因', approved ? '审核通过' : '驳回材料', { inputType: 'textarea', inputValidator: v => approved || Boolean(v?.trim()) || '驳回时必须填写原因' })
    await http.post(`/comprehensive-assessments/declarations/${row.id}/review`, { approved, approvedScore: approved ? row.claimedScore : null, comment: value })
    ElMessage.success('审核结果已保存'); await load()
  } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
function openAppeal(result: any, detail?: any) { Object.assign(appealForm, { batchId: result.batchId, resultDetailId: detail?.id ?? '', reason: '' }); appealDialog.value = true }
async function submitAppeal() { saving.value = true; await safe(async () => { await http.post('/comprehensive-assessments/appeals', { ...appealForm, resultDetailId: appealForm.resultDetailId || null }); appealDialog.value = false; ElMessage.success('申诉已提交'); await load() }); saving.value = false }
async function reviewAppeal(row: any, approved: boolean) { try { const { value } = await ElMessageBox.prompt('请填写处理意见', approved ? '支持申诉' : '驳回申诉', { inputType: 'textarea', inputValidator: v => Boolean(v?.trim()) || '必须填写处理意见' }); await http.post(`/comprehensive-assessments/appeals/${row.id}/review`, { approved, comment: value }); await load() } catch (error: any) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) } }

onMounted(async () => { await Promise.all([load(), loadTerms()]) })
</script>

<template>
  <main class="assessment-page" v-loading="loading">
    <header class="hero">
      <div><span>STUDENT DEVELOPMENT</span><h1>{{ isStudent ? '我的综合测评' : '综合测评工作台' }}</h1><p>{{ isStudent ? '查看每项分数来源，提交荣誉实践材料，并在公示期提出异议。' : '从规则、采集、审核、计算到公示发布，全过程留痕。' }}</p></div>
      <div class="hero-score"><Trophy /><b>{{ isStudent && myResults[0] ? myResults[0].totalScore : batches.length }}</b><small>{{ isStudent ? '最新总分' : '测评批次' }}</small></div>
    </header>

    <template v-if="isStudent">
      <section class="toolbar"><el-button type="primary" :icon="Plus" :disabled="!collectingBatches.length" @click="declarationDialog = true">申报加分材料</el-button><el-button :icon="Refresh" @click="load">刷新</el-button></section>
      <section v-if="myResults.length" class="result-grid">
        <article v-for="result in myResults" :key="result.id" class="result-card">
          <div class="result-head"><div><small>{{ result.academicYear }} · {{ batchStatusLabels[result.status] }}</small><h2>{{ result.batchName }}</h2></div><strong>{{ result.totalScore }}</strong></div>
          <div class="rank-row"><span>班级第 {{ result.classRank ?? '—' }} 名</span><span>专业第 {{ result.majorRank ?? '—' }} 名</span><span>学院第 {{ result.collegeRank ?? '—' }} 名</span></div>
          <div v-for="detail in result.details" :key="detail.id" class="dimension-row">
            <div><b>{{ detail.name }}</b><small>{{ detail.explanation }}</small></div><span>{{ detail.rawScore ?? '—' }} × {{ detail.weight }}%</span><strong>{{ detail.weightedScore }}</strong>
            <el-button v-if="batchStatus(result.status)===4" link type="primary" @click="openAppeal(result,detail)">对此项申诉</el-button>
          </div>
          <el-alert v-if="result.missingRequiredDimensionCount" type="warning" :closable="false" :title="`有 ${result.missingRequiredDimensionCount} 个必需维度缺少正式数据`" />
        </article>
      </section>
      <el-empty v-else description="暂无公示或已发布的综合测评结果" />
      <section class="panel"><div class="title"><div><h2>我的申报材料</h2><p>草稿提交后由辅导员初审、学院复核。</p></div></div><el-table :data="myDeclarations"><el-table-column prop="title" label="项目" min-width="180"/><el-table-column prop="category" label="类别"/><el-table-column prop="level" label="级别"/><el-table-column prop="claimedScore" label="申报分" width="90"/><el-table-column label="状态" width="140"><template #default="{row}">{{ declarationStatusLabels[row.status] }}</template></el-table-column><el-table-column label="审核意见" min-width="180"><template #default="{row}">{{ row.collegeComment || row.counselorComment || '—' }}</template></el-table-column><el-table-column width="80"><template #default="{row}"><el-button v-if="declarationStatus(row.status)===1" link type="primary" @click="submitDeclaration(row)">提交</el-button></template></el-table-column></el-table></section>
    </template>

    <template v-else>
      <el-tabs v-model="activeTab" class="workbench-tabs">
        <el-tab-pane label="测评批次" name="batches" />
        <el-tab-pane v-if="canEdit" label="测评方案" name="schemes" />
        <el-tab-pane label="材料审核" name="reviews" />
        <el-tab-pane label="结果复核" name="results" />
        <el-tab-pane label="公示申诉" name="appeals" />
      </el-tabs>
      <section v-if="activeTab==='batches'" class="panel"><div class="title"><div><h2>测评批次</h2><p>按“采集 → 审核计算 → 公示 → 发布”推进，已发布状态不会因重新计算自动变回草稿。</p></div><el-button v-if="canEdit" type="primary" :icon="Plus" :disabled="!schemes.some(x => x.status==='Published'||x.status===2)" @click="batchDialog=true">新建批次</el-button></div><div class="batch-grid"><article v-for="row in batches" :key="row.id"><div class="batch-top"><el-tag>{{ batchStatusLabels[row.status] }}</el-tag><small>{{ row.academicYear }}</small></div><h3>{{ row.name }}</h3><p>{{ row.schemeName }} v{{ row.schemeVersion }} · {{ row.collegeName }}</p><div class="metrics"><span><b>{{ row.resultCount }}</b>结果</span><span><b>{{ row.declarationCount }}</b>申报</span></div><div class="actions"><el-button v-if="canEdit&&batchStatus(row.status)===1" type="primary" @click="changeStatus(row,2)">开放采集</el-button><el-button v-if="canEdit&&batchStatus(row.status)===2" type="warning" @click="changeStatus(row,3)">结束采集</el-button><el-button v-if="canEdit&&batchStatus(row.status)>=3&&batchStatus(row.status)!==4" @click="calculate(row)">{{batchStatus(row.status)===5?'修订重算':'后台计算'}}</el-button><el-button v-if="canEdit&&(batchStatus(row.status)===3||batchStatus(row.status)===5)&&String(row.calculationStatus).match(/3|Succeeded/)" type="success" @click="publicize(row)">{{batchStatus(row.status)===5?'公示修订结果':'开始公示'}}</el-button><el-button v-if="canPublish&&batchStatus(row.status)===4" type="success" :icon="Stamp" @click="publish(row)">正式发布</el-button><el-button v-if="row.resultCount" :icon="DataAnalysis" @click="openResults(row)">查看结果</el-button></div><el-alert v-if="row.calculationError" type="error" :closable="false" :title="row.calculationError" /></article></div></section>
      <section v-if="activeTab==='schemes'" class="panel"><div class="title"><div><h2>测评方案</h2><p>发布后锁定版本；新规则应新建版本，不能改写历史结果。</p></div><el-button type="primary" :icon="Plus" @click="newScheme">新建方案</el-button></div><el-table :data="schemes"><el-table-column prop="name" label="方案" min-width="200"/><el-table-column prop="version" label="版本" width="80"/><el-table-column prop="collegeName" label="适用范围"/><el-table-column label="维度与权重" min-width="300"><template #default="{row}"><el-tag v-for="x in row.dimensions" :key="x.id" class="dimension-tag">{{ x.name }} {{ x.weight }}%</el-tag></template></el-table-column><el-table-column label="状态" width="100"><template #default="{row}">{{ row.status==='Published'||row.status===2?'已发布':'草稿' }}</template></el-table-column><el-table-column width="140"><template #default="{row}"><template v-if="row.status==='Draft'||row.status===1"><el-button link @click="editScheme(row)">编辑</el-button><el-button link type="primary" @click="publishScheme(row)">发布</el-button></template></template></el-table-column></el-table></section>
      <section v-if="activeTab==='reviews'" class="panel"><div class="title"><div><h2>待审核材料</h2><p>辅导员按所带行政班初审，学院或学工管理员完成复核。</p></div></div><el-table :data="pending"><el-table-column prop="studentNumber" label="学号"/><el-table-column prop="name" label="姓名"/><el-table-column prop="className" label="班级"/><el-table-column prop="title" label="申报项目" min-width="180"/><el-table-column label="类别/级别"><template #default="{row}">{{row.category}} · {{row.level}}</template></el-table-column><el-table-column prop="claimedScore" label="申报分" width="80"/><el-table-column label="状态" width="140"><template #default="{row}">{{declarationStatusLabels[row.status]}}</template></el-table-column><el-table-column label="操作" width="130"><template #default="{row}"><el-button link type="success" @click="review(row,true)">通过</el-button><el-button link type="danger" @click="review(row,false)">驳回</el-button></template></el-table-column></el-table></section>
      <section v-if="activeTab==='results'" class="panel"><div class="title"><div><h2>{{ selectedBatch?.name || '结果复核' }}</h2><p>统计基于整个授权范围，不受当前分页影响。</p></div><div class="search"><el-input v-model="resultKeyword" placeholder="姓名、学号或班级" clearable @keyup.enter="selectedBatch&&openResults(selectedBatch,1)"/><el-button :disabled="!selectedBatch" @click="selectedBatch&&openResults(selectedBatch,1)">查询</el-button><el-button :disabled="!selectedBatch" @click="exportResults">导出</el-button></div></div><el-empty v-if="!selectedBatch" description="请从测评批次中选择“查看结果”"/><template v-else><el-table :data="results"><el-table-column prop="studentNumber" label="学号"/><el-table-column prop="name" label="姓名"/><el-table-column prop="className" label="班级"/><el-table-column prop="totalScore" label="总分"/><el-table-column prop="classRank" label="班级排名"/><el-table-column prop="majorRank" label="专业排名"/><el-table-column prop="collegeRank" label="学院排名"/><el-table-column label="数据状态"><template #default="{row}"><el-tag :type="row.missingRequiredDimensionCount?'warning':'success'">{{row.missingRequiredDimensionCount?`缺 ${row.missingRequiredDimensionCount} 项`:'完整'}}</el-tag></template></el-table-column></el-table><el-pagination v-model:current-page="resultPage" :page-size="30" :total="resultTotal" layout="prev, pager, next, total" @current-change="(p:number)=>openResults(selectedBatch,p)"/></template></section>
      <section v-if="activeTab==='appeals'" class="panel"><div class="title"><div><h2>公示申诉</h2><p>全部待处理申诉办结后才能正式发布。</p></div></div><el-table :data="appeals"><el-table-column prop="studentNumber" label="学号"/><el-table-column prop="name" label="姓名"/><el-table-column prop="className" label="班级"/><el-table-column prop="dimensionName" label="涉及维度"/><el-table-column prop="reason" label="申诉理由" min-width="260"/><el-table-column label="状态"><template #default="{row}">{{row.status==='Submitted'||row.status===1?'待处理':row.status==='Approved'||row.status===2?'支持':'驳回'}}</template></el-table-column><el-table-column label="操作" width="150"><template #default="{row}"><template v-if="row.status==='Submitted'||row.status===1"><el-button link type="success" @click="reviewAppeal(row,true)">支持</el-button><el-button link type="danger" @click="reviewAppeal(row,false)">驳回</el-button></template></template></el-table-column></el-table></section>
    </template>

    <el-dialog v-model="schemeDialog" :title="editingSchemeId?'编辑综合测评方案':'新建综合测评方案'" width="980px"><el-form label-width="100px"><div class="form-grid"><el-form-item label="方案名称"><el-input v-model="schemeForm.name"/></el-form-item><el-form-item label="版本"><el-input-number v-model="schemeForm.version" :min="1"/></el-form-item><el-form-item label="公示天数"><el-input-number v-model="schemeForm.publicityDays" :min="1" :max="30"/></el-form-item><el-form-item label="权重合计"><el-tag :type="weightTotal===100?'success':'danger'">{{weightTotal}}%</el-tag></el-form-item></div><div class="subhead"><h3>测评维度</h3><el-button link type="primary" @click="addDimension">添加维度</el-button></div><el-table :data="schemeForm.dimensions"><el-table-column label="编码" width="130"><template #default="{row}"><el-input v-model="row.code"/></template></el-table-column><el-table-column label="维度"><template #default="{row}"><el-input v-model="row.name"/></template></el-table-column><el-table-column label="来源"><template #default="{row}"><el-select v-model="row.sourceType"><el-option v-for="x in sourceOptions" :key="x.value" :label="x.label" :value="x.value"/></el-select></template></el-table-column><el-table-column label="权重" width="130"><template #default="{row}"><el-input-number v-model="row.weight" :min="0" :max="100"/></template></el-table-column><el-table-column label="满分" width="130"><template #default="{row}"><el-input-number v-model="row.maxScore" :min="1"/></template></el-table-column><el-table-column label="必需" width="70"><template #default="{row}"><el-switch v-model="row.isRequired"/></template></el-table-column><el-table-column width="60"><template #default="{$index}"><el-button link type="danger" @click="removeDimension($index)">删</el-button></template></el-table-column></el-table><div class="subhead"><h3>材料加分规则</h3><el-button link type="primary" @click="addRule">添加规则</el-button></div><el-table :data="schemeForm.rules"><el-table-column label="所属维度"><template #default="{row}"><el-select v-model="row.dimensionCode"><el-option v-for="x in schemeForm.dimensions.filter((d:any)=>Number(d.sourceType)===5)" :key="x.code" :label="x.name" :value="x.code"/></el-select></template></el-table-column><el-table-column label="类别"><template #default="{row}"><el-input v-model="row.category"/></template></el-table-column><el-table-column label="级别"><template #default="{row}"><el-input v-model="row.level"/></template></el-table-column><el-table-column label="分值"><template #default="{row}"><el-input-number v-model="row.score"/></template></el-table-column><el-table-column label="类别上限"><template #default="{row}"><el-input-number v-model="row.categoryCap" :min="0"/></template></el-table-column><el-table-column width="60"><template #default="{$index}"><el-button link type="danger" @click="schemeForm.rules.splice($index,1)">删</el-button></template></el-table-column></el-table></el-form><template #footer><el-button @click="schemeDialog=false">取消</el-button><el-button type="primary" :loading="saving" @click="createScheme">保存草稿</el-button></template></el-dialog>
    <el-dialog v-model="batchDialog" title="新建测评批次" width="620px"><el-form label-width="100px"><el-form-item label="测评方案"><el-select v-model="batchForm.schemeId" style="width:100%"><el-option v-for="x in schemes.filter(s=>s.status==='Published'||s.status===2)" :key="x.id" :label="`${x.name} v${x.version}`" :value="x.id"/></el-select></el-form-item><el-form-item label="批次名称"><el-input v-model="batchForm.name"/></el-form-item><el-form-item label="学年"><el-input v-model="batchForm.academicYear" placeholder="如 2026-2027"/></el-form-item><el-form-item label="学期"><el-select v-model="batchForm.academicTermId" clearable style="width:100%"><el-option v-for="x in terms" :key="x.id" :label="x.name" :value="x.id"/></el-select></el-form-item><el-alert v-if="selectedScheme" :closable="false" :title="`将使用 ${selectedScheme.name} v${selectedScheme.version}，创建后按该版本计算。`"/></el-form><template #footer><el-button @click="batchDialog=false">取消</el-button><el-button type="primary" :loading="saving" @click="createBatch">创建</el-button></template></el-dialog>
    <el-dialog v-model="declarationDialog" title="申报加分材料" width="620px"><el-form label-width="100px"><el-form-item label="测评批次"><el-select v-model="declarationForm.batchId" style="width:100%"><el-option v-for="x in collectingBatches" :key="x.id" :label="x.name" :value="x.id"/></el-select></el-form-item><el-form-item label="项目规则"><el-select v-model="declarationForm.ruleId" style="width:100%"><el-option v-for="x in declarationRules" :key="x.id" :label="`${x.category} · ${x.level}（${x.score} 分）`" :value="x.id"/></el-select></el-form-item><el-form-item label="项目名称"><el-input v-model="declarationForm.title"/></el-form-item><el-form-item label="发生日期"><el-date-picker v-model="declarationForm.occurredOn" type="date" value-format="YYYY-MM-DD"/></el-form-item><el-form-item label="证明说明"><el-input v-model="declarationForm.evidenceDescription" type="textarea" :rows="3"/></el-form-item><el-form-item label="证明链接"><el-input v-model="declarationForm.evidenceUrl" placeholder="校内材料或可信证明链接"/></el-form-item></el-form><template #footer><el-button @click="declarationDialog=false">取消</el-button><el-button type="primary" :loading="saving" @click="createDeclaration">保存草稿</el-button></template></el-dialog>
    <el-dialog v-model="appealDialog" title="提交测评申诉" width="560px"><el-input v-model="appealForm.reason" type="textarea" :rows="5" maxlength="1000" show-word-limit placeholder="请说明数据或计算存在的问题"/><template #footer><el-button @click="appealDialog=false">取消</el-button><el-button type="primary" :loading="saving" @click="submitAppeal">提交申诉</el-button></template></el-dialog>
  </main>
</template>

<style scoped>
.assessment-page{padding:24px;max-width:1500px;margin:auto;color:#172033}.hero{display:flex;justify-content:space-between;align-items:center;padding:30px 34px;border-radius:20px;background:linear-gradient(135deg,#102a43,#15616d 60%,#2c7a7b);color:white;box-shadow:0 18px 45px #0f3d4a2b}.hero span{font-size:11px;letter-spacing:.22em;color:#9fe7dc}.hero h1{margin:7px 0;font-size:30px}.hero p{margin:0;color:#d8f4ef}.hero-score{width:130px;height:108px;border:1px solid #ffffff38;border-radius:18px;background:#ffffff15;display:grid;place-items:center}.hero-score svg{width:24px}.hero-score b{font-size:30px;line-height:1}.hero-score small{color:#d8f4ef}.toolbar{display:flex;gap:10px;margin:20px 0}.panel{background:white;border:1px solid #e5eaf0;border-radius:16px;padding:20px;margin-top:18px;box-shadow:0 8px 25px #102a430d}.title{display:flex;justify-content:space-between;gap:20px;align-items:center;margin-bottom:18px}.title h2{margin:0 0 5px}.title p{margin:0;color:#667085}.result-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(460px,1fr));gap:18px;margin-top:20px}.result-card,.batch-grid article{background:white;border:1px solid #e0e8ed;border-radius:16px;padding:20px;box-shadow:0 8px 25px #102a430d}.result-head,.batch-top{display:flex;justify-content:space-between;align-items:flex-start}.result-head h2{margin:4px 0}.result-head strong{font-size:40px;color:#087f5b}.rank-row{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;margin:14px 0}.rank-row span,.metrics span{background:#f1f7f6;padding:10px;border-radius:8px;text-align:center}.dimension-row{display:grid;grid-template-columns:1fr auto 54px auto;align-items:center;gap:12px;padding:12px 0;border-top:1px solid #eef2f4}.dimension-row div{display:flex;flex-direction:column}.dimension-row small{color:#667085;margin-top:3px}.workbench-tabs{margin-top:20px}.batch-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(330px,1fr));gap:14px}.batch-grid h3{margin:13px 0 5px}.batch-grid p{color:#667085}.metrics{display:flex;gap:8px;margin:14px 0}.metrics span{flex:1}.metrics b{font-size:20px;margin-right:5px}.actions{display:flex;flex-wrap:wrap;gap:8px}.dimension-tag{margin:2px}.search{display:flex;gap:8px}.form-grid{display:grid;grid-template-columns:1fr 1fr;gap:0 18px}.subhead{display:flex;align-items:center;justify-content:space-between;margin-top:12px}.el-pagination{margin-top:18px;justify-content:flex-end}@media(max-width:760px){.assessment-page{padding:12px}.hero{padding:22px}.hero-score{display:none}.result-grid{grid-template-columns:1fr}.dimension-row{grid-template-columns:1fr auto}.form-grid{grid-template-columns:1fr}.title{align-items:flex-start;flex-direction:column}}
</style>
