<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../../../api/http'
import { useAuthStore } from '../../../stores/auth'

interface FeeItem { id: string; name: string; description: string | null; presetAmounts: number[]; allowCustomAmount: boolean; isEnabled: boolean }
interface FeePayment { id: string; itemName: string; amount: number; createdAt: string; studentNumber: string; studentName: string }
const { t, locale } = useI18n()
const auth = useAuthStore()
const student = computed(() => auth.user?.roles.includes('Student') ?? false)
const items = ref<FeeItem[]>([])
const payments = ref<FeePayment[]>([])
const editVisible = ref(false)
const paying = ref(false)
const editingId = ref('')
const form = reactive({ name: '', description: '', presets: '', allowCustomAmount: false, isEnabled: true })
const selections = reactive<Record<string, number | undefined>>({})
const pending = reactive<Record<string, { amount: number; id: string }>>({})
function newRequestId() {
  if (typeof crypto.randomUUID === 'function') return crypto.randomUUID()
  const bytes = crypto.getRandomValues(new Uint8Array(16))
  bytes[6] = (bytes[6]! & 15) | 64; bytes[8] = (bytes[8]! & 63) | 128
  const hex = Array.from(bytes, x => x.toString(16).padStart(2, '0')).join('')
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`
}
const money = (n: number) => new Intl.NumberFormat(locale.value, { style: 'currency', currency: 'CNY' }).format(n)
async function load() {
  try {
    const [catalog, history] = await Promise.all([http.get('/fee-catalog'), http.get('/fee-catalog/payments')])
    items.value = catalog.data; payments.value = history.data
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
function edit(item?: FeeItem) {
  editingId.value = item?.id ?? ''
  Object.assign(form, { name: item?.name ?? '', description: item?.description ?? '', presets: item?.presetAmounts.join(', ') ?? '', allowCustomAmount: item?.allowCustomAmount ?? false, isEnabled: item?.isEnabled ?? true })
  editVisible.value = true
}
async function save() {
  const presets = form.presets.trim() ? form.presets.split(/[,，]/).map(x => Number(x.trim())) : []
  if (!form.name.trim() || presets.some(x => !Number.isFinite(x) || x <= 0 || Math.abs(Math.round(x * 100) - x * 100) > 1e-7) || (!presets.length && !form.allowCustomAmount)) return ElMessage.warning(t('feeCatalog.invalid'))
  try {
    const data = { name: form.name, description: form.description, presetAmounts: presets, allowCustomAmount: form.allowCustomAmount, isEnabled: form.isEnabled }
    if (editingId.value) await http.put(`/fee-catalog/${editingId.value}`, data); else await http.post('/fee-catalog', data)
    editVisible.value = false; ElMessage.success(t('feeCatalog.saved')); await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}
async function pay(item: FeeItem) {
  const amount = selections[item.id]
  if (!amount || amount <= 0) return ElMessage.warning(t('feeCatalog.selectAmount'))
  try {
    await ElMessageBox.confirm(t('feeCatalog.confirmPay', { name: item.name, amount: money(amount) }), t('feeCatalog.pay'), { type: 'warning' })
    paying.value = true
    const key = `fee-payment:${auth.user?.id}:${item.id}`
    if (!pending[item.id]) {
      try { const saved = sessionStorage.getItem(key); if (saved) pending[item.id] = JSON.parse(saved) } catch { sessionStorage.removeItem(key) }
    }
    if (!pending[item.id] || pending[item.id].amount !== amount) pending[item.id] = { amount, id: newRequestId() }
    sessionStorage.setItem(key, JSON.stringify(pending[item.id]))
    await http.post(`/fee-catalog/${item.id}/pay`, { amount, requestId: pending[item.id].id })
    delete pending[item.id]; sessionStorage.removeItem(key); ElMessage.success(t('feeCatalog.paid')); await load()
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)) }
  finally { paying.value = false }
}
onMounted(load)
</script>

<template>
  <div class="fee-catalog">
    <el-card>
      <template #header><div class="card-heading"><strong>{{ t('feeCatalog.title') }}</strong><el-button v-if="!student" type="primary" @click="edit()">{{ t('feeCatalog.create') }}</el-button></div></template>
      <div class="mobile-list">
        <el-empty v-if="!items.length" />
        <article v-for="item in items" :key="item.id" class="mobile-record">
          <div class="mobile-heading"><strong>{{ item.name }}</strong><el-tag v-if="!student" :type="item.isEnabled ? 'success' : 'info'">{{ item.isEnabled ? t('feeCatalog.enabled') : t('feeCatalog.disabled') }}</el-tag></div>
          <p v-if="item.description">{{ item.description }}</p>
          <p><span>{{ t('feeCatalog.presets') }}：</span>{{ item.presetAmounts.map(money).join(' / ') || '—' }}</p>
          <p v-if="!student"><span>{{ t('feeCatalog.custom') }}：</span>{{ item.allowCustomAmount ? t('feeCatalog.yes') : t('feeCatalog.no') }}</p>
          <div v-if="student" class="mobile-payment">
            <el-select v-if="item.presetAmounts.length" v-model="selections[item.id]" :placeholder="t('feeCatalog.selectAmount')"><el-option v-for="amount in item.presetAmounts" :key="amount" :label="money(amount)" :value="amount" /></el-select>
            <el-input-number v-if="item.allowCustomAmount" v-model="selections[item.id]" :min="0.01" :max="99999999.99" :precision="2" :controls="false" :placeholder="t('feeCatalog.selectAmount')" />
            <el-button type="primary" :loading="paying" @click="pay(item)">{{ t('feeCatalog.pay') }}</el-button>
          </div>
          <el-button v-else class="mobile-edit" type="primary" plain @click="edit(item)">{{ t('feeCatalog.edit') }}</el-button>
        </article>
      </div>
      <el-table class="desktop-table" :data="items">
        <el-table-column prop="name" :label="t('feeCatalog.name')" min-width="150" />
        <el-table-column prop="description" :label="t('feeCatalog.description')" min-width="180" />
        <el-table-column :label="t('feeCatalog.presets')" min-width="170"><template #default="{ row }">{{ (row as FeeItem).presetAmounts.map(money).join(' / ') || '—' }}</template></el-table-column>
        <el-table-column v-if="!student" :label="t('feeCatalog.status')" width="110"><template #default="{ row }">{{ (row as FeeItem).isEnabled ? t('feeCatalog.enabled') : t('feeCatalog.disabled') }}</template></el-table-column>
        <el-table-column v-if="!student" :label="t('feeCatalog.custom')" width="120"><template #default="{ row }">{{ (row as FeeItem).allowCustomAmount ? t('feeCatalog.yes') : t('feeCatalog.no') }}</template></el-table-column>
        <el-table-column :label="t('feeCatalog.actions')" min-width="280"><template #default="{ row }">
          <template v-if="student">
            <el-select v-if="!(row as FeeItem).allowCustomAmount" v-model="selections[(row as FeeItem).id]" :placeholder="t('feeCatalog.selectAmount')" style="width: 140px"><el-option v-for="amount in (row as FeeItem).presetAmounts" :key="amount" :label="money(amount)" :value="amount" /></el-select>
            <template v-else><el-select v-if="(row as FeeItem).presetAmounts.length" v-model="selections[(row as FeeItem).id]" :placeholder="t('feeCatalog.selectAmount')" style="width: 130px"><el-option v-for="amount in (row as FeeItem).presetAmounts" :key="amount" :label="money(amount)" :value="amount" /></el-select><el-input-number v-model="selections[(row as FeeItem).id]" :min="0.01" :max="99999999.99" :precision="2" :controls="false" style="width: 120px" /></template>
            <el-button link type="primary" :loading="paying" @click="pay(row as FeeItem)">{{ t('feeCatalog.pay') }}</el-button>
          </template>
          <el-button v-else link type="primary" @click="edit(row as FeeItem)">{{ t('feeCatalog.edit') }}</el-button>
        </template></el-table-column>
      </el-table>
    </el-card>
    <el-card>
      <template #header>{{ t('feeCatalog.history') }}</template>
      <div class="mobile-list">
        <el-empty v-if="!payments.length" />
        <article v-for="payment in payments" :key="payment.id" class="mobile-record">
          <div class="mobile-heading"><strong>{{ payment.itemName }}</strong><strong>{{ money(payment.amount) }}</strong></div>
          <p v-if="!student">{{ payment.studentName }} · {{ payment.studentNumber }}</p>
          <p>{{ new Date(payment.createdAt).toLocaleString(locale) }}</p>
        </article>
      </div>
      <el-table class="desktop-table" :data="payments">
        <el-table-column v-if="!student" prop="studentNumber" :label="t('tuition.studentNumber')" />
        <el-table-column v-if="!student" prop="studentName" :label="t('tuition.student')" />
        <el-table-column prop="itemName" :label="t('feeCatalog.name')" />
        <el-table-column :label="t('feeCatalog.amount')"><template #default="{ row }">{{ money((row as FeePayment).amount) }}</template></el-table-column>
        <el-table-column :label="t('feeCatalog.time')"><template #default="{ row }">{{ new Date((row as FeePayment).createdAt).toLocaleString(locale) }}</template></el-table-column>
      </el-table>
    </el-card>
    <el-dialog v-model="editVisible" :title="t(editingId ? 'feeCatalog.edit' : 'feeCatalog.create')" width="min(560px, 95%)">
      <el-form label-position="top">
        <el-form-item :label="t('feeCatalog.name')"><el-input v-model="form.name" maxlength="100" /></el-form-item>
        <el-form-item :label="t('feeCatalog.description')"><el-input v-model="form.description" maxlength="500" type="textarea" /></el-form-item>
        <el-form-item :label="t('feeCatalog.presetsHint')"><el-input v-model="form.presets" placeholder="10, 20, 50" /></el-form-item>
        <el-form-item :label="t('feeCatalog.custom')"><el-switch v-model="form.allowCustomAmount" /></el-form-item>
        <el-form-item :label="t('feeCatalog.enabled')"><el-switch v-model="form.isEnabled" /></el-form-item>
      </el-form>
      <template #footer><el-button @click="editVisible = false">{{ t('feeCatalog.cancel') }}</el-button><el-button type="primary" @click="save">{{ t('feeCatalog.save') }}</el-button></template>
    </el-dialog>
  </div>
</template>
<style scoped>
.fee-catalog{display:grid;gap:18px;min-width:0}.card-heading{display:flex;align-items:center;justify-content:space-between;gap:12px}.mobile-list{display:none}
@media(max-width:720px){
  .desktop-table{display:none}.mobile-list{display:grid;gap:12px}.mobile-record{min-width:0;padding:14px;border:1px solid var(--el-border-color-light);border-radius:var(--radius-card)}.mobile-heading{display:flex;justify-content:space-between;align-items:flex-start;gap:10px}.mobile-heading strong{min-width:0;overflow-wrap:anywhere}.mobile-record p{margin:8px 0 0;color:var(--el-text-color-regular);overflow-wrap:anywhere}.mobile-record p span{color:var(--el-text-color-secondary)}.mobile-payment{display:grid;gap:8px;margin-top:14px}.mobile-payment :deep(.el-select),.mobile-payment :deep(.el-input-number),.mobile-payment .el-button,.mobile-edit{width:100%}.mobile-edit{margin-top:14px}
}
</style>
