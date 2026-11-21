<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile } from '../api/excel'
import { useAuthStore } from '../stores/auth'
import FeeCatalogPanel from './FeeCatalogPanel.vue'

interface Term { id: string; name: string; status: string; creditPrice: number; isCurrent: boolean }
interface OrganizationOption { id: string; name: string }
interface MajorOption extends OrganizationOption { collegeId: string }
interface ClassOption extends OrganizationOption { majorId: string; collegeId: string; grade: number }
interface Bill {
  id: string; studentNumber?: string; studentName?: string; termName?: string
  baseTuition: number; basePaid: number; creditCount: number; creditFee: number; creditPaid: number
  accommodationFee: number; accommodationPaid: number
  reconciliationAdjustment: number; adjustmentPaid: number; isPayable: boolean
}
interface CreditCourseDetail { courseCode: string; courseName: string; credits: number; sources: string[] }
interface CreditSnapshot { id: string; creditCount: number; creditFee: number; creditUnitPrice: number; calculatedAt: string; calculatedByUserId: string | null; courses: CreditCourseDetail[] }

const auth = useAuthStore()
const { locale, t } = useI18n()
const isStudent = computed(() => auth.user?.roles.includes('Student') ?? false)
const terms = ref<Term[]>([])
const colleges = ref<OrganizationOption[]>([])
const majors = ref<MajorOption[]>([])
const classes = ref<ClassOption[]>([])
const organizationFilters = ref({ grade: undefined as number | undefined, collegeId: '', majorId: '', administrativeClassId: '' })
const availableGrades = computed(() => [...new Set(classes.value.map(x => x.grade))].sort((a, b) => b - a))
const availableMajors = computed(() => majors.value.filter(x => !organizationFilters.value.collegeId || x.collegeId === organizationFilters.value.collegeId))
const availableClasses = computed(() => classes.value.filter(x =>
  (!organizationFilters.value.collegeId || x.collegeId === organizationFilters.value.collegeId) &&
  (!organizationFilters.value.majorId || x.majorId === organizationFilters.value.majorId) &&
  (organizationFilters.value.grade == null || x.grade === organizationFilters.value.grade)))
interface Payment { id: string; termName: string; item: string; amount: number; method: string; confirmedAt: string }
interface AdminPayment extends Payment { studentNumber: string; studentName: string; referenceNumber?: string | null }
const rows = ref<Bill[]>([])
const payments = ref<Payment[]>([])
const adminPayments = ref<AdminPayment[]>([])
const adminPaymentsLoading = ref(false)
const adminPaymentKeyword = ref('')
const adminPaymentTermId = ref('')
const adminPaymentCursor = ref<string | null>(null)
const adminPaymentHasMore = ref(false)
const adminPaymentTotal = ref(0)
const adminPaymentPageSize = 30
let organizationOptionsLoaded = false
const activeTab = ref('tuition')
const termId = ref('')
const creditPrice = ref<number | undefined>()
const loading = ref(false)
const fileInput = ref<HTMLInputElement | null>(null)
const keyword = ref('')
const page = ref(1)
const total = ref(0)
const pageSize = 20
const creditDetailsVisible = ref(false)
const creditDetailsLoading = ref(false)
const creditDetailsHasSnapshot = ref(false)
const creditDetailsUnitPrice = ref<number | null>(null)
const creditDetails = ref<CreditCourseDetail[]>([])
const creditHistory = ref<CreditSnapshot[]>([])
const creditDetailsBill = ref<{ count: number; fee: number } | null>(null)

const money = (value: number) => new Intl.NumberFormat(locale.value, { style: 'currency', currency: 'CNY' }).format(Number(value || 0))
const bill = (value: unknown) => value as Bill
const remaining = (total: number, paid: number) => Math.max(0, Number(total || 0) - Number(paid || 0))
const statusLabel = (value: string) => t(`tuition.statuses.${value}`)

async function load() {
  loading.value = true
  try {
    if (isStudent.value) {
      const [bills, history] = await Promise.all([http.get('/tuition/mine'), http.get('/tuition/mine/payments')])
      rows.value = bills.data; payments.value = history.data
      return
    }
    const { data } = await http.get('/tuition/terms')
    terms.value = data.map((term: any) => ({
      ...term,
      status: term.setting?.status ?? 'Draft',
      creditPrice: term.setting?.creditUnitPrice ?? 0,
    }))
    if (!organizationOptionsLoaded) {
      const [collegeResponse, majorResponse, classResponse] = await Promise.all([
        http.get('/base-data/colleges'), http.get('/base-data/majors'), http.get('/base-data/classes'),
      ])
      colleges.value = collegeResponse.data
      majors.value = majorResponse.data
      classes.value = classResponse.data
      organizationOptionsLoaded = true
    }
    if (!termId.value) termId.value = terms.value.find(x => x.isCurrent)?.id || terms.value[0]?.id || ''
    const term = terms.value.find(x => x.id === termId.value)
    creditPrice.value = term?.creditPrice
    if (!termId.value) { rows.value = []; total.value = 0; return }
    const { data: result } = await http.get('/tuition/bills', { params: {
      termId: termId.value, keyword: keyword.value || undefined, ...organizationFilterParams(),
      page: page.value, pageSize,
    } })
    rows.value = result.items; total.value = result.total
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

function organizationFilterParams() {
  return {
    grade: organizationFilters.value.grade,
    collegeId: organizationFilters.value.collegeId || undefined,
    majorId: organizationFilters.value.majorId || undefined,
    administrativeClassId: organizationFilters.value.administrativeClassId || undefined,
  }
}

function updateOrganizationFilter(level: 'grade' | 'college' | 'major' | 'class') {
  if (level === 'college') {
    organizationFilters.value.majorId = ''
    organizationFilters.value.administrativeClassId = ''
  } else if (level === 'major') {
    organizationFilters.value.administrativeClassId = ''
  } else if (level === 'grade') {
    organizationFilters.value.administrativeClassId = ''
  }
  if (activeTab.value === 'payments') void loadAdminPayments(true)
  else { page.value = 1; void load() }
}

async function saveCreditPrice() {
  if (!termId.value || creditPrice.value == null || creditPrice.value < 0) return ElMessage.warning(t('tuition.messages.invalidPrice'))
  try {
    await http.put(`/tuition/terms/${termId.value}/credit-price`, { creditUnitPrice: creditPrice.value })
    ElMessage.success(t('tuition.messages.priceSaved'))
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function downloadTemplate() {
  try { await downloadApiFile(`/tuition/terms/${termId.value}/import-template.xlsx`, t('tuition.templateFilename')) }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function importBills(event: Event) {
  const file = (event.target as HTMLInputElement).files?.[0]
  if (!file || !termId.value) return
  const form = new FormData(); form.append('file', file)
  try {
    const { data } = await http.post(`/tuition/terms/${termId.value}/import`, form)
    ElMessage.success(t('tuition.messages.imported', { count: data.imported }))
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { if (fileInput.value) fileInput.value.value = '' }
}

async function lockCredits() {
  try { await http.post(`/tuition/terms/${termId.value}/lock-credits`); ElMessage.success(t('tuition.messages.creditsLocked')); await load() }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function openPayment() {
  try { await http.post(`/tuition/terms/${termId.value}/open-payment`); ElMessage.success(t('tuition.messages.paymentOpened')); await load() }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function reconcile(row: Bill) {
  try {
    const { value } = await ElMessageBox.prompt(t('tuition.reconcilePrompt'), t('tuition.reconcileTitle'), { inputPattern: /^-?\d+(\.\d{1,2})?$/, inputErrorMessage: t('tuition.amountError') })
    await http.post(`/tuition/bills/${row.id}/reconcile`, { amount: Number(value), reason: t('tuition.reconcileReason') })
    ElMessage.success(t('tuition.messages.reconciled')); await load()
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
async function pay(row: Bill, item: string) {
  try { await http.post(`/tuition/bills/${row.id}/items/${item}/pay-balance`); ElMessage.success(t('tuition.messages.paid')); await load() }
  catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function charge(row: Bill, item: string, amount: number) {
  try {
    await ElMessageBox.confirm(t('feeCatalog.confirmCharge', { name: row.studentName, amount: money(amount) }), t('feeCatalog.charge'), { type: 'warning' })
    await http.post(`/tuition/bills/${row.id}/items/${item}/charge-balance`)
    ElMessage.success(t('tuition.messages.paid')); await load()
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
}
async function showCreditDetails(row: Bill) {
  creditDetailsLoading.value = true
  creditHistory.value = []
  creditDetailsVisible.value = true
  try {
    const { data } = await http.get(`/tuition/bills/${row.id}/credit-details`)
    creditDetailsHasSnapshot.value = data.hasSnapshot
    creditDetailsUnitPrice.value = data.creditUnitPrice
    creditDetails.value = data.courses
    creditDetailsBill.value = { count: data.creditCount, fee: data.creditFee }
    if (!isStudent.value) creditHistory.value = (await http.get(`/tuition/bills/${row.id}/credit-history`)).data
  } catch (error) {
    creditDetailsVisible.value = false
    ElMessage.error(apiErrorMessage(error))
  } finally { creditDetailsLoading.value = false }
}
async function loadAdminPayments(reset = false) {
  if (isStudent.value) return
  if (reset) {
    adminPayments.value = []
    adminPaymentCursor.value = null
  }
  adminPaymentsLoading.value = true
  try {
    const { data } = await http.get('/tuition/payments', { params: {
      termId: adminPaymentTermId.value || undefined,
      keyword: adminPaymentKeyword.value.trim() || undefined,
      ...organizationFilterParams(),
      cursor: reset ? undefined : adminPaymentCursor.value || undefined,
      pageSize: adminPaymentPageSize,
    } })
    adminPayments.value.push(...data.items)
    adminPaymentCursor.value = data.nextCursor
    adminPaymentHasMore.value = data.hasMore
    adminPaymentTotal.value = data.total ?? adminPayments.value.length
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { adminPaymentsLoading.value = false }
}
watch(activeTab, tab => {
  if (tab === 'payments' && !isStudent.value) void loadAdminPayments(true)
})
onMounted(load)
</script>

<template>
  <section v-loading="loading" class="tuition">
    <header>
      <p>{{ isStudent ? 'MY TUITION' : 'TUITION OPERATIONS' }}</p>
      <h2>{{ t(isStudent ? 'tuition.myTitle' : 'tuition.managementTitle') }}</h2>
      <span>{{ t('tuition.description') }}</span>
    </header>

    <el-tabs v-model="activeTab">
      <el-tab-pane :label="t(isStudent ? 'feeCatalog.myBill' : 'tuition.managementTitle')" name="tuition">
    <el-card v-if="!isStudent" class="workbench">
      <div class="toolbar">
        <el-select v-model="termId" :placeholder="t('tuition.selectTerm')" @change="page = 1; load()">
          <el-option v-for="term in terms" :key="term.id" :label="`${term.name}（${statusLabel(term.status)}）`" :value="term.id" />
        </el-select>
        <el-input-number v-model="creditPrice" :min="0" :precision="2" :placeholder="t('tuition.creditPrice')" />
        <el-button @click="saveCreditPrice">{{ t('tuition.savePrice') }}</el-button>
        <el-button :disabled="!termId" @click="downloadTemplate">{{ t('tuition.downloadTemplate') }}</el-button>
        <el-button :disabled="!termId" @click="fileInput?.click()">{{ t('tuition.importFees') }}</el-button>
        <input ref="fileInput" type="file" accept=".xlsx" hidden @change="importBills" />
        <el-button :disabled="!termId" @click="lockCredits">{{ t('tuition.lockCredits') }}</el-button>
        <el-button type="primary" :disabled="!termId" @click="openPayment">{{ t('tuition.openPayment') }}</el-button>
      </div>
      <div class="toolbar organization-filter">
        <el-select v-model="organizationFilters.grade" clearable :placeholder="t('tuition.filterGrade')" @change="updateOrganizationFilter('grade')">
          <el-option v-for="grade in availableGrades" :key="grade" :label="t('tuition.gradeLabel', { grade })" :value="grade" />
        </el-select>
        <el-select v-model="organizationFilters.collegeId" clearable :placeholder="t('tuition.filterCollege')" @change="updateOrganizationFilter('college')">
          <el-option v-for="college in colleges" :key="college.id" :label="college.name" :value="college.id" />
        </el-select>
        <el-select v-model="organizationFilters.majorId" clearable :placeholder="t('tuition.filterMajor')" @change="updateOrganizationFilter('major')">
          <el-option v-for="major in availableMajors" :key="major.id" :label="major.name" :value="major.id" />
        </el-select>
        <el-select v-model="organizationFilters.administrativeClassId" clearable :placeholder="t('tuition.filterClass')" @change="updateOrganizationFilter('class')">
          <el-option v-for="item in availableClasses" :key="item.id" :label="`${item.name} · ${t('tuition.gradeLabel', { grade: item.grade })}`" :value="item.id" />
        </el-select>
      </div>
      <el-alert type="info" :closable="false" :title="t('tuition.workflow')" />
    </el-card>

    <el-card>
      <div v-if="!isStudent" class="bill-filter"><el-input v-model="keyword" clearable :placeholder="t('tuition.searchPlaceholder')" @keyup.enter="page = 1; load()" /><el-button @click="page = 1; load()">{{ t('tuition.search') }}</el-button></div>
      <div class="mobile-list">
        <el-empty v-if="!rows.length" :description="t('tuition.empty')" />
        <article v-for="row in rows" :key="row.id" class="mobile-record">
          <h3>{{ isStudent ? row.termName : `${row.studentName} · ${row.studentNumber}` }}</h3>
          <div v-for="entry in [
            { key: 'BaseTuition', label: t('tuition.baseTuition'), total: row.baseTuition, paid: row.basePaid, action: t('tuition.payBase') },
            { key: 'CreditFee', label: t('tuition.creditFee'), total: row.creditFee, paid: row.creditPaid, action: t('tuition.payCredits') },
            { key: 'AccommodationFee', label: t('tuition.accommodationFee'), total: row.accommodationFee, paid: row.accommodationPaid, action: t('tuition.payAccommodation') },
            { key: 'ReconciliationAdjustment', label: t('tuition.adjustment'), total: row.reconciliationAdjustment, paid: row.adjustmentPaid, action: t('tuition.payAdjustment') },
          ]" :key="entry.key" class="mobile-fee">
            <div><strong>{{ entry.label }}</strong><span>{{ money(entry.total) }}</span><small v-if="entry.key === 'CreditFee'">{{ t('tuition.creditCount', { count: row.creditCount }) }}</small><small>{{ t('tuition.remaining', { amount: money(remaining(entry.total, entry.paid)) }) }}</small><small v-if="entry.key === 'CreditFee' && entry.paid > entry.total">{{ t('tuition.overpaid', { amount: money(entry.paid - entry.total) }) }}</small></div>
            <div class="mobile-fee-actions">
              <el-button v-if="entry.key === 'CreditFee'" size="small" link type="primary" @click="showCreditDetails(row)">{{ t('tuition.creditDetails') }}</el-button>
              <el-button v-if="remaining(entry.total, entry.paid) > 0 && (!isStudent || row.isPayable)" size="small" type="primary" plain @click="isStudent ? pay(row, entry.key) : charge(row, entry.key, remaining(entry.total, entry.paid))">{{ isStudent ? entry.action : t('feeCatalog.charge') }}</el-button>
            </div>
          </div>
          <el-button v-if="!isStudent" class="mobile-reconcile" type="warning" plain @click="reconcile(row)">{{ t('tuition.reconcile') }}</el-button>
        </article>
      </div>
      <el-table class="desktop-table" :data="rows" :empty-text="t('tuition.empty')">
        <el-table-column v-if="!isStudent" prop="studentNumber" :label="t('tuition.studentNumber')" width="140" />
        <el-table-column v-if="!isStudent" prop="studentName" :label="t('tuition.student')" width="120" />
        <el-table-column v-if="isStudent" prop="termName" :label="t('tuition.term')" min-width="160" />
        <el-table-column :label="t('tuition.baseTuition')" min-width="155"><template #default="{ row }">{{ money(bill(row).baseTuition) }}<small>{{ t('tuition.remaining', { amount: money(remaining(bill(row).baseTuition, bill(row).basePaid)) }) }}</small></template></el-table-column>
        <el-table-column :label="t('tuition.creditFee')" min-width="175"><template #default="{ row }">{{ money(bill(row).creditFee) }}<small>{{ t('tuition.creditCount', { count: bill(row).creditCount }) }}</small><small>{{ t('tuition.remaining', { amount: money(remaining(bill(row).creditFee, bill(row).creditPaid)) }) }}</small><small v-if="bill(row).creditPaid > bill(row).creditFee">{{ t('tuition.overpaid', { amount: money(bill(row).creditPaid - bill(row).creditFee) }) }}</small><el-button link type="primary" size="small" @click="showCreditDetails(bill(row))">{{ t('tuition.creditDetails') }}</el-button></template></el-table-column>
        <el-table-column :label="t('tuition.accommodationFee')" min-width="155"><template #default="{ row }">{{ money(bill(row).accommodationFee) }}<small>{{ t('tuition.remaining', { amount: money(remaining(bill(row).accommodationFee, bill(row).accommodationPaid)) }) }}</small></template></el-table-column>
        <el-table-column :label="t('tuition.adjustment')" min-width="155"><template #default="{ row }">{{ money(bill(row).reconciliationAdjustment) }}<small>{{ t('tuition.remaining', { amount: money(remaining(bill(row).reconciliationAdjustment, bill(row).adjustmentPaid)) }) }}</small></template></el-table-column>
        <el-table-column v-if="isStudent" :label="t('tuition.balancePayment')" width="260" fixed="right">
          <template #default="{ row }">
            <el-button v-if="bill(row).isPayable && remaining(bill(row).baseTuition, bill(row).basePaid) > 0" link type="primary" @click="pay(bill(row), 'BaseTuition')">{{ t('tuition.payBase') }}</el-button>
            <el-button v-if="bill(row).isPayable && remaining(bill(row).creditFee, bill(row).creditPaid) > 0" link type="primary" @click="pay(bill(row), 'CreditFee')">{{ t('tuition.payCredits') }}</el-button>
            <el-button v-if="bill(row).isPayable && remaining(bill(row).accommodationFee, bill(row).accommodationPaid) > 0" link type="primary" @click="pay(bill(row), 'AccommodationFee')">{{ t('tuition.payAccommodation') }}</el-button>
            <el-button v-if="bill(row).isPayable && remaining(bill(row).reconciliationAdjustment, bill(row).adjustmentPaid) > 0" link type="primary" @click="pay(bill(row), 'ReconciliationAdjustment')">{{ t('tuition.payAdjustment') }}</el-button>
          </template>
        </el-table-column>
        <el-table-column v-else :label="t('feeCatalog.actions')" width="220" fixed="right"><template #default="{ row }">
          <el-button link type="warning" @click="reconcile(bill(row))">{{ t('tuition.reconcile') }}</el-button>
          <el-dropdown trigger="click" @command="(item: string) => charge(bill(row), item, item === 'BaseTuition' ? remaining(bill(row).baseTuition, bill(row).basePaid) : item === 'CreditFee' ? remaining(bill(row).creditFee, bill(row).creditPaid) : item === 'AccommodationFee' ? remaining(bill(row).accommodationFee, bill(row).accommodationPaid) : remaining(bill(row).reconciliationAdjustment, bill(row).adjustmentPaid))">
            <el-button link type="primary">{{ t('feeCatalog.charge') }}</el-button>
            <template #dropdown><el-dropdown-menu>
              <el-dropdown-item command="BaseTuition" :disabled="remaining(bill(row).baseTuition, bill(row).basePaid) <= 0">{{ t('tuition.baseTuition') }}</el-dropdown-item>
              <el-dropdown-item command="CreditFee" :disabled="remaining(bill(row).creditFee, bill(row).creditPaid) <= 0">{{ t('tuition.creditFee') }}</el-dropdown-item>
              <el-dropdown-item command="AccommodationFee" :disabled="remaining(bill(row).accommodationFee, bill(row).accommodationPaid) <= 0">{{ t('tuition.accommodationFee') }}</el-dropdown-item>
              <el-dropdown-item command="ReconciliationAdjustment" :disabled="remaining(bill(row).reconciliationAdjustment, bill(row).adjustmentPaid) <= 0">{{ t('tuition.adjustment') }}</el-dropdown-item>
            </el-dropdown-menu></template>
          </el-dropdown>
        </template></el-table-column>
      </el-table>
      <el-pagination v-if="!isStudent && total > pageSize" v-model:current-page="page" :page-size="pageSize" :total="total" layout="total, prev, pager, next" @current-change="load" />
    </el-card>
    <el-dialog v-model="creditDetailsVisible" :title="t('tuition.creditDetailsTitle')" width="min(720px, 94vw)">
      <div v-loading="creditDetailsLoading">
        <p v-if="creditDetailsBill" class="credit-details-summary">{{ t('tuition.creditDetailsSummary', { count: creditDetailsBill.count, fee: money(creditDetailsBill.fee) }) }}</p>
        <el-alert v-if="!creditDetailsHasSnapshot" :title="t('tuition.creditSnapshotMissing')" type="warning" :closable="false" show-icon />
        <p v-else class="credit-details-summary">{{ t('tuition.creditSnapshotPrice', { price: money(creditDetailsUnitPrice ?? 0) }) }}</p>
        <el-table v-if="creditDetailsHasSnapshot" :data="creditDetails" :empty-text="t('tuition.creditDetailsEmpty')">
          <el-table-column prop="courseCode" :label="t('tuition.courseCode')" width="130" />
          <el-table-column prop="courseName" :label="t('tuition.courseName')" min-width="180" />
          <el-table-column prop="credits" :label="t('tuition.courseCredits')" width="100" />
          <el-table-column :label="t('tuition.creditSource')" min-width="170"><template #default="{ row }">{{ row.sources.map((source: string) => t(`tuition.creditSources.${source}`)).join('、') }}</template></el-table-column>
        </el-table>
        <el-collapse v-if="!isStudent && creditHistory.length" class="credit-history">
          <el-collapse-item :title="t('tuition.creditHistory')" name="history">
            <el-table :data="creditHistory">
              <el-table-column type="expand"><template #default="{ row }">
                <p>{{ t('tuition.creditHistoryOperator') }}: {{ row.calculatedByUserId || '—' }}</p>
                <el-table :data="row.courses">
                  <el-table-column prop="courseCode" :label="t('tuition.courseCode')" />
                  <el-table-column prop="courseName" :label="t('tuition.courseName')" />
                  <el-table-column prop="credits" :label="t('tuition.courseCredits')" />
                  <el-table-column :label="t('tuition.creditSource')"><template #default="{ row: course }">{{ course.sources.map((source: string) => t(`tuition.creditSources.${source}`)).join('、') }}</template></el-table-column>
                </el-table>
              </template></el-table-column>
              <el-table-column :label="t('tuition.creditHistoryTime')" min-width="170"><template #default="{ row }">{{ new Date(row.calculatedAt).toLocaleString(locale) }}</template></el-table-column>
              <el-table-column prop="creditCount" :label="t('tuition.courseCredits')" />
              <el-table-column :label="t('tuition.creditHistoryPrice')"><template #default="{ row }">{{ money(row.creditUnitPrice) }}</template></el-table-column>
              <el-table-column :label="t('tuition.creditFee')"><template #default="{ row }">{{ money(row.creditFee) }}</template></el-table-column>
            </el-table>
          </el-collapse-item>
        </el-collapse>
      </div>
    </el-dialog>
    <el-card v-if="isStudent" class="history">
      <template #header>{{ t('feeCatalog.tuitionHistory') }}</template>
      <div class="mobile-list">
        <el-empty v-if="!payments.length" />
        <article v-for="payment in payments" :key="payment.id" class="mobile-record mobile-history">
          <strong>{{ payment.termName }} · {{ t(`feeCatalog.items.${payment.item}`) }}</strong>
          <span>{{ money(payment.amount) }} · {{ t(`feeCatalog.methods.${payment.method}`) }}</span>
          <small>{{ new Date(payment.confirmedAt).toLocaleString(locale) }}</small>
        </article>
      </div>
      <el-table class="desktop-table" :data="payments">
        <el-table-column prop="termName" :label="t('tuition.term')" />
        <el-table-column :label="t('feeCatalog.name')"><template #default="{ row }">{{ t(`feeCatalog.items.${(row as Payment).item}`) }}</template></el-table-column>
        <el-table-column :label="t('feeCatalog.amount')"><template #default="{ row }">{{ money((row as Payment).amount) }}</template></el-table-column>
        <el-table-column :label="t('feeCatalog.method')"><template #default="{ row }">{{ t(`feeCatalog.methods.${(row as Payment).method}`) }}</template></el-table-column>
        <el-table-column :label="t('feeCatalog.time')"><template #default="{ row }">{{ new Date((row as Payment).confirmedAt).toLocaleString(locale) }}</template></el-table-column>
      </el-table>
    </el-card>
      </el-tab-pane>
      <el-tab-pane v-if="!isStudent" :label="t('tuition.paymentRecords')" name="payments" lazy>
        <el-card>
          <div class="toolbar payment-filter">
            <el-select v-model="adminPaymentTermId" clearable :placeholder="t('tuition.allTerms')" @change="loadAdminPayments(true)">
              <el-option v-for="term in terms" :key="term.id" :label="term.name" :value="term.id" />
            </el-select>
            <el-input v-model="adminPaymentKeyword" clearable :placeholder="t('tuition.paymentSearchPlaceholder')" @keyup.enter="loadAdminPayments(true)" />
            <el-button @click="loadAdminPayments(true)">{{ t('tuition.search') }}</el-button>
          </div>
          <div class="toolbar organization-filter">
            <el-select v-model="organizationFilters.grade" clearable :placeholder="t('tuition.filterGrade')" @change="updateOrganizationFilter('grade')">
              <el-option v-for="grade in availableGrades" :key="grade" :label="t('tuition.gradeLabel', { grade })" :value="grade" />
            </el-select>
            <el-select v-model="organizationFilters.collegeId" clearable :placeholder="t('tuition.filterCollege')" @change="updateOrganizationFilter('college')">
              <el-option v-for="college in colleges" :key="college.id" :label="college.name" :value="college.id" />
            </el-select>
            <el-select v-model="organizationFilters.majorId" clearable :placeholder="t('tuition.filterMajor')" @change="updateOrganizationFilter('major')">
              <el-option v-for="major in availableMajors" :key="major.id" :label="major.name" :value="major.id" />
            </el-select>
            <el-select v-model="organizationFilters.administrativeClassId" clearable :placeholder="t('tuition.filterClass')" @change="updateOrganizationFilter('class')">
              <el-option v-for="item in availableClasses" :key="item.id" :label="`${item.name} · ${t('tuition.gradeLabel', { grade: item.grade })}`" :value="item.id" />
            </el-select>
          </div>
          <div v-loading="adminPaymentsLoading" class="admin-payment-results">
            <div class="mobile-list">
              <el-empty v-if="!adminPayments.length" :description="t('tuition.noPaymentRecords')" />
              <article v-for="payment in adminPayments" :key="payment.id" class="mobile-record mobile-payment">
                <h3>{{ payment.studentName }} · {{ payment.studentNumber }}</h3>
                <strong>{{ payment.termName }} · {{ t(`feeCatalog.items.${payment.item}`) }}</strong>
                <span>{{ money(payment.amount) }} · {{ t(`feeCatalog.methods.${payment.method}`) }}</span>
                <small>{{ new Date(payment.confirmedAt).toLocaleString(locale) }}</small>
                <small v-if="payment.referenceNumber">{{ t('tuition.referenceNumber') }}: {{ payment.referenceNumber }}</small>
              </article>
            </div>
            <el-table class="desktop-table" :data="adminPayments" :empty-text="t('tuition.noPaymentRecords')">
              <el-table-column prop="studentNumber" :label="t('tuition.studentNumber')" width="140" />
              <el-table-column prop="studentName" :label="t('tuition.student')" width="120" />
              <el-table-column prop="termName" :label="t('tuition.term')" min-width="130" />
              <el-table-column :label="t('tuition.paymentItem')" min-width="140"><template #default="{ row }">{{ t(`feeCatalog.items.${row.item}`) }}</template></el-table-column>
              <el-table-column :label="t('feeCatalog.amount')" width="130"><template #default="{ row }">{{ money(row.amount) }}</template></el-table-column>
              <el-table-column :label="t('feeCatalog.method')" width="110"><template #default="{ row }">{{ t(`feeCatalog.methods.${row.method}`) }}</template></el-table-column>
              <el-table-column prop="referenceNumber" :label="t('tuition.referenceNumber')" min-width="150" />
              <el-table-column :label="t('feeCatalog.time')" min-width="180"><template #default="{ row }">{{ new Date(row.confirmedAt).toLocaleString(locale) }}</template></el-table-column>
            </el-table>
          </div>
          <div class="payment-pagination">
            <span>{{ t('tuition.paymentRecordCount', { count: adminPaymentTotal }) }}</span>
            <el-button v-if="adminPaymentHasMore" :loading="adminPaymentsLoading" @click="loadAdminPayments()">{{ t('tuition.loadMorePayments') }}</el-button>
          </div>
        </el-card>
      </el-tab-pane>
      <el-tab-pane :label="t('feeCatalog.title')" name="catalog"><FeeCatalogPanel /></el-tab-pane>
    </el-tabs>
  </section>
</template>

<style scoped>
.tuition{display:grid;gap:18px;min-width:0}.tuition :deep(.el-tabs),.tuition :deep(.el-tab-pane){min-width:0}.workbench,.history{margin-bottom:18px}.history{margin-top:18px}.tuition header p{margin:0;color:#17867c;font-size:12px;font-weight:800;letter-spacing:.16em}.tuition h2{margin:6px 0;color:#183b56}.tuition header span,small{color:var(--muted)}.toolbar,.bill-filter{display:flex;gap:10px;flex-wrap:wrap;margin-bottom:14px}.toolbar .el-select,.bill-filter .el-input{width:260px}small{display:block;margin-top:4px}.el-pagination{justify-content:flex-end;margin-top:16px}.mobile-list{display:none}.mobile-fee-actions{display:flex;align-items:center;gap:4px;flex-shrink:0}.credit-details-summary{margin:0 0 12px;color:#52697b;font-weight:600}.payment-filter .el-input{width:260px}.payment-pagination{display:flex;align-items:center;justify-content:space-between;gap:12px;margin-top:16px;color:var(--muted)}.mobile-payment>strong,.mobile-payment>span{display:block;margin-top:6px}.admin-payment-results{min-height:80px}
@media(max-width:720px){
  .toolbar>*:not([hidden]),.bill-filter>*{width:100%!important;margin-left:0}.desktop-table{display:none}.mobile-list{display:grid;gap:12px}.mobile-record{min-width:0;border:1px solid var(--el-border-color-light);border-radius:var(--radius-card);padding:14px}.mobile-record h3{margin:0 0 8px;font-size:16px;overflow-wrap:anywhere}.mobile-fee{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:10px 0;border-top:1px solid var(--el-border-color-lighter)}.mobile-fee>div{min-width:0}.mobile-fee strong{display:block}.mobile-fee span{display:block;margin-top:4px}.mobile-fee .el-button{flex-shrink:0}.mobile-reconcile{width:100%;margin-top:8px}.mobile-history strong,.mobile-history span{display:block;overflow-wrap:anywhere}.mobile-history span{margin-top:6px}.el-pagination{justify-content:center}
}
</style>
