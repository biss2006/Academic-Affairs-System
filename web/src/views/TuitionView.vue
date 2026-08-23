<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import { useAuthStore } from '../stores/auth'

interface Term { id: string; name: string; status: string; creditPrice: number; isCurrent: boolean }
interface Bill {
  id: string; studentNumber?: string; studentName?: string; termName?: string
  baseTuition: number; basePaid: number; creditFee: number; creditPaid: number
  accommodationFee: number; accommodationPaid: number
  reconciliationAdjustment: number; adjustmentPaid: number; isPayable: boolean
}

const auth = useAuthStore()
const isStudent = computed(() => auth.user?.roles.includes('Student') ?? false)
const terms = ref<Term[]>([])
const rows = ref<Bill[]>([])
const termId = ref('')
const creditPrice = ref<number | undefined>()
const loading = ref(false)
const fileInput = ref<HTMLInputElement | null>(null)
const keyword = ref('')
const page = ref(1)
const total = ref(0)
const pageSize = 20

const money = (value: number) => `¥${Number(value || 0).toFixed(2)}`
const bill = (value: unknown) => value as Bill
const remaining = (total: number, paid: number) => Math.max(0, Number(total || 0) - Number(paid || 0))
const statusText: Record<string, string> = { Draft: '待导入', CreditsLocked: '学分费已锁定', OpenForPayment: '缴费中', Reconciliation: '期末对账', Closed: '已结清' }

async function load() {
  loading.value = true
  try {
    if (isStudent.value) {
      rows.value = (await http.get('/tuition/mine')).data
      return
    }
    const { data } = await http.get('/tuition/terms')
    terms.value = data.map((term: any) => ({
      ...term,
      status: term.setting?.status ?? 'Draft',
      creditPrice: term.setting?.creditUnitPrice ?? 0,
    }))
    if (!termId.value) termId.value = terms.value.find(x => x.isCurrent)?.id || terms.value[0]?.id || ''
    const term = terms.value.find(x => x.id === termId.value)
    creditPrice.value = term?.creditPrice
    if (!termId.value) { rows.value = []; total.value = 0; return }
    const { data: result } = await http.get('/tuition/bills', { params: { termId: termId.value, keyword: keyword.value || undefined, page: page.value, pageSize } })
    rows.value = result.items; total.value = result.total
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function saveCreditPrice() {
  if (!termId.value || creditPrice.value == null || creditPrice.value < 0) return ElMessage.warning('请输入有效的每学分金额')
  try {
    await http.put(`/tuition/terms/${termId.value}/credit-price`, { creditUnitPrice: creditPrice.value })
    ElMessage.success('每学分金额已保存')
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function downloadTemplate() {
  try { await downloadApiFile(`/tuition/terms/${termId.value}/import-template.xlsx`, '学费名单导入模板.xlsx') }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function importBills(event: Event) {
  const file = (event.target as HTMLInputElement).files?.[0]
  if (!file || !termId.value) return
  const form = new FormData(); form.append('file', file)
  try {
    const { data } = await http.post(`/tuition/terms/${termId.value}/import`, form)
    ElMessage.success(`已导入或更新 ${data.imported} 条学费账单`)
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { if (fileInput.value) fileInput.value.value = '' }
}

async function lockCredits() {
  try { await http.post(`/tuition/terms/${termId.value}/lock-credits`); ElMessage.success('已按锁定选课学分生成学分费'); await load() }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function openPayment() {
  try { await http.post(`/tuition/terms/${termId.value}/open-payment`); ElMessage.success('该学期已开放缴费'); await load() }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function reconcile(row: Bill) {
  try {
    const { value } = await ElMessageBox.prompt('正数补收、负数退费。请按本学期最终应收金额对账后填写差额。', '期末多退少补', { inputPattern: /^-?\d+(\.\d{1,2})?$/, inputErrorMessage: '请输入金额，最多两位小数' })
    await http.post(`/tuition/bills/${row.id}/reconcile`, { amount: Number(value), reason: '期末对账多退少补' })
    ElMessage.success('对账调整已保存'); await load()
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
async function pay(row: Bill, item: string) {
  try { await http.post(`/tuition/bills/${row.id}/items/${item}/pay-balance`); ElMessage.success('余额支付成功'); await load() }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
onMounted(load)
</script>

<template>
  <section v-loading="loading" class="tuition">
    <header>
      <p>{{ isStudent ? 'MY TUITION' : 'TUITION OPERATIONS' }}</p>
      <h2>{{ isStudent ? '我的学费账单' : '学费管理' }}</h2>
      <span>基础学费、学分费、住宿费与期末调整项均可独立结算。</span>
    </header>

    <el-card v-if="!isStudent" class="workbench">
      <div class="toolbar">
        <el-select v-model="termId" placeholder="选择学期" @change="page = 1; load()">
          <el-option v-for="term in terms" :key="term.id" :label="`${term.name}（${statusText[term.status] || term.status}）`" :value="term.id" />
        </el-select>
        <el-input-number v-model="creditPrice" :min="0" :precision="2" placeholder="每学分金额" />
        <el-button @click="saveCreditPrice">保存学分单价</el-button>
        <el-button :disabled="!termId" @click="downloadTemplate">下载账单模板</el-button>
        <el-button :disabled="!termId" @click="fileInput?.click()">导入基础费/住宿费</el-button>
        <input ref="fileInput" type="file" accept=".xlsx" hidden @change="importBills" />
        <el-button :disabled="!termId" @click="lockCredits">锁定选课并计算学分费</el-button>
        <el-button type="primary" :disabled="!termId" @click="openPayment">开放学生缴费</el-button>
      </div>
      <el-alert type="info" :closable="false" title="操作顺序：上传基础学费与住宿费 → 设置每学分金额 → 选课结束后锁定学分费 → 开放缴费；期末对账后逐人录入多退少补。" />
    </el-card>

    <el-card>
      <div v-if="!isStudent" class="bill-filter"><el-input v-model="keyword" clearable placeholder="按学号或姓名筛选账单" @keyup.enter="page = 1; load()" /><el-button @click="page = 1; load()">查询</el-button></div>
      <el-table :data="rows" empty-text="该范围暂无学费账单，请先导入名单和费用。">
        <el-table-column v-if="!isStudent" prop="studentNumber" label="学号" width="140" />
        <el-table-column v-if="!isStudent" prop="studentName" label="学生" width="120" />
        <el-table-column v-if="isStudent" prop="termName" label="学期" min-width="160" />
        <el-table-column label="基础学费" min-width="155"><template #default="{ row }">{{ money(bill(row).baseTuition) }}<small>待缴 {{ money(remaining(bill(row).baseTuition, bill(row).basePaid)) }}</small></template></el-table-column>
        <el-table-column label="学分费" min-width="155"><template #default="{ row }">{{ money(bill(row).creditFee) }}<small>待缴 {{ money(remaining(bill(row).creditFee, bill(row).creditPaid)) }}</small></template></el-table-column>
        <el-table-column label="住宿费" min-width="155"><template #default="{ row }">{{ money(bill(row).accommodationFee) }}<small>待缴 {{ money(remaining(bill(row).accommodationFee, bill(row).accommodationPaid)) }}</small></template></el-table-column>
        <el-table-column label="期末调整" min-width="155"><template #default="{ row }">{{ money(bill(row).reconciliationAdjustment) }}<small>待缴 {{ money(remaining(bill(row).reconciliationAdjustment, bill(row).adjustmentPaid)) }}</small></template></el-table-column>
        <el-table-column v-if="isStudent" label="余额支付" width="260" fixed="right">
          <template #default="{ row }">
            <el-button v-if="bill(row).isPayable && remaining(bill(row).baseTuition, bill(row).basePaid) > 0" link type="primary" @click="pay(bill(row), 'BaseTuition')">缴基础费</el-button>
            <el-button v-if="bill(row).isPayable && remaining(bill(row).creditFee, bill(row).creditPaid) > 0" link type="primary" @click="pay(bill(row), 'CreditFee')">缴学分费</el-button>
            <el-button v-if="bill(row).isPayable && remaining(bill(row).accommodationFee, bill(row).accommodationPaid) > 0" link type="primary" @click="pay(bill(row), 'AccommodationFee')">缴住宿费</el-button>
            <el-button v-if="bill(row).isPayable && remaining(bill(row).reconciliationAdjustment, bill(row).adjustmentPaid) > 0" link type="primary" @click="pay(bill(row), 'ReconciliationAdjustment')">缴调整项</el-button>
          </template>
        </el-table-column>
        <el-table-column v-else label="期末对账" width="110" fixed="right"><template #default="{ row }"><el-button link type="warning" @click="reconcile(bill(row))">多退少补</el-button></template></el-table-column>
      </el-table>
      <el-pagination v-if="!isStudent && total > pageSize" v-model:current-page="page" :page-size="pageSize" :total="total" layout="total, prev, pager, next" @current-change="load" />
    </el-card>
  </section>
</template>

<style scoped>
.tuition{display:grid;gap:18px}.tuition header p{margin:0;color:#17867c;font-size:12px;font-weight:800;letter-spacing:.16em}.tuition h2{margin:6px 0;color:#183b56}.tuition header span,small{color:#738596}.toolbar,.bill-filter{display:flex;gap:10px;flex-wrap:wrap;margin-bottom:14px}.toolbar .el-select,.bill-filter .el-input{width:260px}small{display:block;margin-top:4px}.el-pagination{justify-content:flex-end;margin-top:16px}@media(max-width:720px){.toolbar>*,.bill-filter>*{width:100%!important}}
</style>
