<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { Download, Refresh, Search } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'

const loading = ref(false)
const scanning = ref(false)
const batches = ref<any[]>([])
const total = ref(0)
const scan = ref<any>()
const rollbackPolicy = ref('')
const query = reactive({ page: 1, pageSize: 20, module: '', status: '' })

const moduleOptions = [
  { value: 'base-data', label: '基础数据' },
  { value: 'courses', label: '课程库' },
  { value: 'personnel', label: '教师/学生档案' },
  { value: 'identity', label: '用户与权限' },
  { value: 'attendance', label: '考勤' },
  { value: 'grades', label: '课程成绩' },
  { value: 'experiment-grades', label: '实验成绩' },
  { value: 'other-exams', label: '其他考试' },
  { value: 'physical-fitness', label: '体质测试' },
  { value: 'dormitory', label: '宿舍分配' },
  { value: 'dormitory-hygiene', label: '宿舍卫生' },
  { value: 'campus-wallet', label: '校园钱包' },
  { value: 'tuition', label: '学费名单' },
]

const statusLabels: Record<string, string> = {
  PreviewSucceeded: '预检通过', Succeeded: '已导入', Failed: '失败',
}
const statusTypes: Record<string, 'success' | 'warning' | 'danger'> = {
  PreviewSucceeded: 'warning', Succeeded: 'success', Failed: 'danger',
}
const severityLabels: Record<string, string> = {
  error: '错误', warning: '需关注', info: '提示',
}

const totalIssues = computed(() =>
  (scan.value?.errorCount ?? 0) +
  (scan.value?.warningCount ?? 0) +
  (scan.value?.infoCount ?? 0))

function moduleLabel(value: string) {
  return moduleOptions.find(item => item.value === value)?.label ?? value
}

async function loadBatches(reset = false) {
  if (reset) query.page = 1
  loading.value = true
  try {
    const { data } = await http.get('/data-quality/batches', {
      params: {
        page: query.page,
        pageSize: query.pageSize,
        module: query.module || undefined,
        status: query.status || undefined,
      },
    })
    batches.value = data.items
    total.value = data.total
    rollbackPolicy.value = data.rollbackPolicy
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function runScan() {
  scanning.value = true
  try {
    scan.value = (await http.get('/data-quality/scan')).data
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    scanning.value = false
  }
}

async function downloadErrors(row: any) {
  try {
    await downloadApiFile(
      `/data-quality/batches/${row.id}/errors.xlsx`,
      `${moduleLabel(row.module)}-导入错误.xlsx`,
    )
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

onMounted(() => Promise.all([loadBatches(), runScan()]))
</script>

<template>
  <div class="page-shell">
    <header class="page-heading">
      <div>
        <p class="eyebrow">DATA QUALITY</p>
        <h1>导入与数据质量中心</h1>
        <p>统一查看高风险 Excel 导入批次、下载逐行错误，并检查身份关联和关键编码质量。</p>
      </div>
      <el-button :icon="Refresh" :loading="scanning" @click="runScan">重新扫描</el-button>
    </header>

    <section class="summary-grid">
      <article><span>质量问题总数</span><b>{{ totalIssues }}</b><small>按当前账号数据范围统计</small></article>
      <article class="error"><span>错误</span><b>{{ scan?.errorCount ?? 0 }}</b><small>需要优先处理</small></article>
      <article class="warning"><span>需关注</span><b>{{ scan?.warningCount ?? 0 }}</b><small>可能影响业务使用</small></article>
      <article><span>导入批次</span><b>{{ total }}</b><small>含预检、成功与失败</small></article>
    </section>

    <section class="panel quality-panel" v-loading="scanning">
      <header><div><h2>质量检查</h2><p>重复编码、账号身份号、停用账号关联及当前学期检查。</p></div><span>{{ scan?.scope === 'College' ? '学院范围' : '全校范围' }}</span></header>
      <div class="check-grid">
        <article v-for="item in scan?.checks ?? []" :key="item.code" :class="item.severity">
          <div><b>{{ item.name }}</b><el-tag :type="item.severity === 'error' ? 'danger' : item.severity === 'warning' ? 'warning' : 'info'">{{ severityLabels[item.severity] }}</el-tag></div>
          <strong>{{ item.count }}</strong>
          <p>{{ item.description }}</p>
        </article>
      </div>
    </section>

    <section class="panel">
      <header><div><h2>导入批次</h2><p>系统只保存文件名、大小和 SHA-256 指纹，不留存含个人信息的原始 Excel。</p></div></header>
      <div class="toolbar">
        <el-select v-model="query.module" clearable placeholder="全部模块">
          <el-option v-for="item in moduleOptions" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
        <el-select v-model="query.status" clearable placeholder="全部状态">
          <el-option v-for="(label, value) in statusLabels" :key="value" :label="label" :value="value" />
        </el-select>
        <el-button :icon="Search" @click="loadBatches(true)">查询</el-button>
      </div>
      <el-alert class="rollback-note" type="info" :closable="false" show-icon :title="rollbackPolicy" />
      <el-table v-loading="loading" :data="batches" empty-text="暂无导入批次">
        <el-table-column label="模块/目标" min-width="190"><template #default="{ row }"><b>{{ moduleLabel(row.module) }}</b><small class="block">{{ row.target }}</small></template></el-table-column>
        <el-table-column prop="fileName" label="文件" min-width="210" show-overflow-tooltip />
        <el-table-column label="状态" width="110"><template #default="{ row }"><el-tag :type="statusTypes[row.status]">{{ statusLabels[row.status] ?? row.status }}</el-tag></template></el-table-column>
        <el-table-column label="结果" width="170"><template #default="{ row }">共 {{ row.totalRows }} · 新增 {{ row.createdCount }} · 更新 {{ row.updatedCount }}</template></el-table-column>
        <el-table-column label="操作者" width="130"><template #default="{ row }">{{ row.operatorName || row.createdByUserId }}</template></el-table-column>
        <el-table-column label="完成时间" width="180"><template #default="{ row }">{{ new Date(row.completedAt).toLocaleString('zh-CN') }}</template></el-table-column>
        <el-table-column label="错误" width="110"><template #default="{ row }"><el-button v-if="row.errorCount" link type="danger" :icon="Download" @click="downloadErrors(row)">{{ row.errorCount }} 条</el-button><span v-else>—</span></template></el-table-column>
      </el-table>
      <el-pagination v-model:current-page="query.page" v-model:page-size="query.pageSize" :total="total" layout="total, prev, pager, next" @current-change="loadBatches()" />
    </section>
  </div>
</template>

<style scoped>
.page-shell{padding:24px;display:grid;gap:20px}.page-heading,.panel>header{display:flex;justify-content:space-between;align-items:flex-start;gap:20px}.page-heading h1,.panel h2{margin:4px 0 6px;color:#17233f}.page-heading p,.panel p{margin:0;color:#6b778d}.eyebrow{color:#326cb3!important;font-size:12px;font-weight:800;letter-spacing:.14em}.summary-grid{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:14px}.summary-grid article{display:grid;gap:5px;padding:18px;border:1px solid #e3e9f2;border-radius:15px;background:#fff}.summary-grid span,.summary-grid small{color:#718096}.summary-grid b{font-size:30px;color:#244d82}.summary-grid .error b{color:#b42318}.summary-grid .warning b{color:#a15c00}.panel{display:grid;gap:16px;padding:20px;border:1px solid #e1e7f0;border-radius:17px;background:#fff}.panel>header>span{padding:6px 10px;border-radius:99px;background:#edf3fb;color:#42638e}.check-grid{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:12px}.check-grid article{padding:14px;border:1px solid #e4e9f1;border-radius:13px}.check-grid article.error{border-color:#f0c2be}.check-grid article.warning{border-color:#efd5a9}.check-grid article>div{display:flex;justify-content:space-between;gap:8px}.check-grid strong{display:block;margin:12px 0 5px;font-size:26px;color:#263c5c}.check-grid p{font-size:13px;line-height:1.55}.toolbar{display:flex;gap:10px;flex-wrap:wrap}.toolbar .el-select{width:180px}.rollback-note{margin-top:-4px}.block{display:block;margin-top:3px;color:#7b8798}.el-pagination{justify-content:flex-end}@media(max-width:1100px){.summary-grid,.check-grid{grid-template-columns:repeat(2,minmax(0,1fr))}}@media(max-width:650px){.page-shell{padding:16px}.page-heading,.panel>header{flex-direction:column}.summary-grid,.check-grid{grid-template-columns:1fr}.toolbar .el-select{width:100%}}
</style>
