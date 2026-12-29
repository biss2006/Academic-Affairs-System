<script setup lang="ts">
import { computed, onMounted, onUnmounted, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Check, CircleCheck, Plus, Refresh, Stamp } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../../../api/http'
import { useAuthStore } from '../../../stores/auth'

const auth = useAuthStore()
const { locale, t } = useI18n()
const isStudent = computed(() => auth.user?.roles.includes('Student') ?? false)
const isManager = computed(() =>
  auth.user?.roles.some((role) => ['SuperAdmin', 'AcademicAdmin'].includes(role)) ?? false)
const batches = ref<any[]>([])
const selected = ref<any | null>(null)
const myClearance = ref<any | null>(null)
const loading = ref(false)
const createDialog = ref(false)
const recordDialog = ref(false)
const recordTarget = ref<any | null>(null)
const recordForm = reactive({ status: 'Completed', notes: '' })
const keyword = ref('')
const progressFilter = ref('')
const resultPage = ref(1)
const resultPageSize = 20
const resultCursors = ref<string[]>([])
const nextResultCursor = ref<string>()
const resultHasMore = ref(false)
const resultRequestId = ref(0)
let filterTimer: ReturnType<typeof setTimeout> | undefined
const batchForm = reactive({
  name: t('businessDefaults.graduationClearance.batch'),
  graduationYear: 2030,
  notes: '',
  items: [
    { code: 'LIBRARY', name: t('businessDefaults.graduationClearance.libraryReturn'), responsibleUnit: t('businessDefaults.graduationClearance.library'), responsibleRole: 'AcademicAdmin', isRequired: true },
    { code: 'FINANCE', name: t('businessDefaults.graduationClearance.financeSettlement'), responsibleUnit: t('businessDefaults.graduationClearance.financeOffice'), responsibleRole: 'AcademicAdmin', isRequired: true },
    { code: 'DORM', name: t('businessDefaults.graduationClearance.housingCheckout'), responsibleUnit: t('businessDefaults.graduationClearance.studentAffairs'), responsibleRole: 'Counselor', isRequired: true },
    { code: 'COLLEGE', name: t('businessDefaults.graduationClearance.collegeArchive'), responsibleUnit: t('businessDefaults.graduationClearance.college'), responsibleRole: 'CollegeAdmin', isRequired: true },
    { code: 'CERTIFICATE', name: t('businessDefaults.graduationClearance.collectCertificate'), responsibleUnit: t('businessDefaults.graduationClearance.academicAffairs'), responsibleRole: 'AcademicAdmin', isRequired: false },
  ],
})
const statusLabel = (value: string) => t(`graduationClearance.statuses.${value}`)
const roleLabel = (value: string) => t(`graduationClearance.roles.${value}`)
const studentItems = computed(() => selected.value?.students?.items ?? [])
const studentTotal = computed(() => selected.value?.students?.total ?? 0)
function dateText(value?: string) {
  if (!value) return '—'
  return new Intl.DateTimeFormat(locale.value, {
    year: 'numeric', month: '2-digit', day: '2-digit',
    hour: '2-digit', minute: '2-digit', hour12: false,
  }).format(new Date(value))
}
function completedCount(records: any[]) {
  return records.filter((x) => x.status !== 'Pending').length
}
function canManage(record: any) {
  const roles = auth.user?.roles ?? []
  return roles.includes('SuperAdmin') || roles.includes(record.responsibleRole)
}
function tagType(status: string) {
  if (status === 'Completed') return 'success'
  if (status === 'Waived') return 'info'
  return 'warning'
}
async function load() {
  loading.value = true
  try {
    if (isStudent.value) {
      myClearance.value = (await http.get('/graduation-clearance/my-clearance')).data
      return
    }
    batches.value = (await http.get('/graduation-clearance/batches')).data
    const batch = batches.value.find((x) => x.id === selected.value?.id) ?? batches.value[0]
    if (batch) await selectBatch(batch.id)
    else selected.value = null
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}
async function selectBatch(id: string) {
  resultPage.value = 1
  resultCursors.value = []
  nextResultCursor.value = undefined
  await loadBatch(id)
}
async function loadBatch(id = selected.value?.id) {
  if (!id) return
  const requestId = ++resultRequestId.value
  loading.value = true
  try {
    const response = await http.get(`/graduation-clearance/batches/${id}`, {
      params: {
        cursor: resultCursors.value.at(-1),
        pageSize: resultPageSize,
        keyword: keyword.value.trim() || undefined,
        progress: progressFilter.value || undefined,
      },
    })
    if (requestId === resultRequestId.value) {
      selected.value = response.data
      resultHasMore.value = response.data.students.hasMore
      nextResultCursor.value = response.data.students.nextCursor
    }
  } catch (error) {
    if (requestId === resultRequestId.value) ElMessage.error(apiErrorMessage(error))
  } finally {
    if (requestId === resultRequestId.value) loading.value = false
  }
}
async function nextResultPage() {
  if (!nextResultCursor.value || loading.value) return
  resultCursors.value.push(nextResultCursor.value)
  resultPage.value += 1
  await loadBatch()
}
async function previousResultPage() {
  if (!resultCursors.value.length || loading.value) return
  resultCursors.value.pop()
  resultPage.value -= 1
  await loadBatch()
}
function addItem() {
  batchForm.items.push({
    code: '', name: '', responsibleUnit: '',
    responsibleRole: 'AcademicAdmin', isRequired: true,
  })
}
function removeItem(index: number) {
  batchForm.items.splice(index, 1)
}
async function createBatch() {
  if (!batchForm.items.length || batchForm.items.some((x) =>
    !x.code.trim() || !x.name.trim() || !x.responsibleUnit.trim())) {
    ElMessage.warning(t('graduationClearance.messages.incompleteItems'))
    return
  }
  try {
    const response = await http.post('/graduation-clearance/batches', batchForm)
    createDialog.value = false
    await http.post(`/graduation-clearance/batches/${response.data.id}/generate`)
    ElMessage.success(t('graduationClearance.messages.created'))
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}
async function generate() {
  try {
    await http.post(`/graduation-clearance/batches/${selected.value.id}/generate`)
    ElMessage.success(t('graduationClearance.messages.generated'))
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}
function openRecord(record: any, status: string) {
  recordTarget.value = record
  recordForm.status = status
  recordForm.notes = record.notes ?? ''
  recordDialog.value = true
}
async function saveRecord() {
  try {
    await http.put(`/graduation-clearance/records/${recordTarget.value.id}`, recordForm)
    recordDialog.value = false
    ElMessage.success(t('graduationClearance.messages.updated'))
    await loadBatch()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}
async function closeBatch() {
  try {
    await ElMessageBox.confirm(t('graduationClearance.messages.closeConfirm'), t('graduationClearance.closeBatch'), {
      type: 'warning', confirmButtonText: t('graduationClearance.confirmClose'),
    })
    await http.post(`/graduation-clearance/batches/${selected.value.id}/close`)
    ElMessage.success(t('graduationClearance.messages.closed'))
    await load()
  } catch (error: any) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  }
}

watch([keyword, progressFilter], () => {
  resultPage.value = 1
  resultCursors.value = []
  nextResultCursor.value = undefined
  if (filterTimer) clearTimeout(filterTimer)
  filterTimer = setTimeout(() => loadBatch(), 300)
})

onUnmounted(() => {
  if (filterTimer) clearTimeout(filterTimer)
  resultRequestId.value++
})

onMounted(load)
</script>

<template>
  <div class="page-stack clearance-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.graduationClearance') }}</span>
        <h2>{{ t(isStudent ? 'graduationClearance.studentTitle' : 'graduationClearance.managerTitle') }}</h2>
        <p>{{ t(isStudent ? 'graduationClearance.studentDescription' : 'graduationClearance.managerDescription') }}</p>
      </div>
      <el-button v-if="isManager && !isStudent" type="primary" :icon="Plus" @click="createDialog = true">{{ t('graduationClearance.newBatch') }}</el-button>
      <el-button v-else :icon="Refresh" @click="load">{{ t('graduationClearance.refresh') }}</el-button>
    </section>

    <template v-if="isStudent">
      <section v-if="myClearance" class="clearance-pass" v-loading="loading">
        <header>
          <div><span>{{ t('displayLabels.leavingCampusChecklist') }}</span><h3>{{ myClearance.name }}</h3><p>{{ t('graduationClearance.classOf', { year: myClearance.graduationYear }) }} · {{ t(myClearance.status === 'Closed' ? 'graduationClearance.complete' : 'graduationClearance.inProgress') }}</p></div>
          <b>{{ completedCount(myClearance.items) }} / {{ myClearance.items.length }}</b>
        </header>
        <div class="clearance-student-list">
          <article v-for="(item, index) in myClearance.items" :key="item.id" :class="{ done: item.status !== 'Pending' }">
            <i><el-icon v-if="item.status !== 'Pending'"><Check /></el-icon><span v-else>{{ Number(index) + 1 }}</span></i>
            <div><span>{{ item.responsibleUnit }}</span><h4>{{ item.itemName }}</h4><p>{{ item.notes || t(item.isRequired ? 'graduationClearance.required' : 'graduationClearance.optional') }}</p></div>
            <el-tag :type="tagType(item.status)" effect="plain">{{ statusLabel(item.status) }}</el-tag>
          </article>
        </div>
      </section>
      <el-empty v-else v-loading="loading" :description="t('graduationClearance.emptyStudent')" />
    </template>

    <template v-else>
      <section class="clearance-batch-strip">
        <button v-for="batch in batches" :key="batch.id" :class="{ active: selected?.id === batch.id }" @click="selectBatch(batch.id)">
          <span>{{ t('graduationClearance.batchSummary', { year: batch.graduationYear, count: batch.itemCount }) }}</span><b>{{ batch.name }}</b>
          <small>{{ t('graduationClearance.batchProgress', { students: batch.studentCount, completed: batch.completedCount, total: batch.recordCount }) }}</small><i>{{ t(batch.status === 'Closed' ? 'graduationClearance.closed' : 'graduationClearance.processing') }}</i>
        </button>
      </section>

      <section v-if="selected" class="clearance-workbench" v-loading="loading">
        <header>
          <div><span>{{ t('displayLabels.clearanceLedger') }}</span><h3>{{ selected.name }}</h3><p>{{ t('graduationClearance.ledgerSummary', { items: selected.items.length, students: selected.studentCount }) }}</p></div>
          <div v-if="selected.status === 'Open' && isManager"><el-button :icon="Refresh" @click="generate">{{ t('graduationClearance.fillRoster') }}</el-button><el-button type="primary" :icon="Stamp" @click="closeBatch">{{ t('graduationClearance.closeBatch') }}</el-button></div>
          <el-tag v-else type="success" effect="plain">{{ t('graduationClearance.locked') }}</el-tag>
        </header>
        <div class="clearance-item-legend">
          <div v-for="item in selected.items" :key="item.id"><span>{{ item.code }}</span><b>{{ item.name }}</b><small>{{ item.responsibleUnit }} · {{ roleLabel(item.responsibleRole) }}</small></div>
        </div>
        <div class="graduation-filter">
          <el-input v-model="keyword" clearable :placeholder="t('graduationClearance.searchPlaceholder')" />
          <el-select v-model="progressFilter" clearable :placeholder="t('graduationClearance.allProgress')">
            <el-option :label="t('graduationClearance.hasPending')" value="Pending" />
            <el-option :label="t('graduationClearance.requiredComplete')" value="Completed" />
          </el-select>
          <span>{{ t('graduationClearance.studentTotal', { count: studentTotal }) }}</span>
        </div>
        <div class="clearance-ledgers">
          <article v-for="student in studentItems" :key="student.studentId">
            <header><div><span>{{ student.studentNumber }} · {{ student.className }}</span><h4>{{ student.name }}</h4><p>{{ student.majorName }}</p></div><b>{{ completedCount(student.records) }}/{{ student.records.length }}</b></header>
            <div class="clearance-record-grid">
              <div v-for="record in student.records" :key="record.id" :class="{ done: record.status !== 'Pending' }">
                <el-icon><CircleCheck /></el-icon>
                <span>{{ record.responsibleUnit }}</span><b>{{ record.itemName }}</b>
                <small>{{ statusLabel(record.status) }}<template v-if="record.completedAt"> · {{ dateText(record.completedAt) }}</template></small>
                <div v-if="selected.status === 'Open' && canManage(record)">
                  <el-button link type="primary" @click="openRecord(record, 'Completed')">{{ t('graduationClearance.finish') }}</el-button>
                  <el-button link @click="openRecord(record, 'Waived')">{{ t('graduationClearance.waive') }}</el-button>
                  <el-button v-if="record.status !== 'Pending'" link type="danger" @click="openRecord(record, 'Pending')">{{ t('graduationClearance.reset') }}</el-button>
                </div>
              </div>
            </div>
          </article>
          <el-empty v-if="!studentItems.length" :description="t('graduationClearance.emptyFiltered')" />
          <div v-if="resultCursors.length || resultHasMore" class="cursor-pager">
            <el-button size="small" :disabled="!resultCursors.length || loading" @click="previousResultPage">{{ t('graduationClearance.previous') }}</el-button>
            <span>{{ t('graduationClearance.pageSummary', { page: resultPage, total: studentTotal }) }}</span>
            <el-button size="small" type="primary" :disabled="!resultHasMore || loading" @click="nextResultPage">{{ t('graduationClearance.next') }}</el-button>
          </div>
        </div>
      </section>
      <el-empty v-else v-loading="loading" :description="t('graduationClearance.emptyBatches')" />
    </template>

    <el-dialog v-model="createDialog" :title="t('graduationClearance.newBatch')" width="900px">
      <el-form label-position="top">
        <div class="form-grid"><el-form-item :label="t('graduationClearance.batchName')"><el-input v-model="batchForm.name" /></el-form-item><el-form-item :label="t('graduationClearance.graduationYear')"><el-input-number v-model="batchForm.graduationYear" :min="2000" :max="2200" /></el-form-item></div>
        <el-form-item :label="t('graduationClearance.notes')"><el-input v-model="batchForm.notes" /></el-form-item>
        <div class="clearance-form-head"><b>{{ t('graduationClearance.itemConfig') }}</b><el-button :icon="Plus" @click="addItem">{{ t('graduationClearance.addItem') }}</el-button></div>
        <div class="clearance-form-list">
          <div v-for="(item, index) in batchForm.items" :key="index">
            <el-input v-model="item.code" :placeholder="t('graduationClearance.itemCode')" />
            <el-input v-model="item.name" :placeholder="t('graduationClearance.itemName')" />
            <el-input v-model="item.responsibleUnit" :placeholder="t('graduationClearance.responsibleUnit')" />
            <el-select v-model="item.responsibleRole"><el-option :label="t('graduationClearance.roleOptions.school')" value="AcademicAdmin" /><el-option :label="t('graduationClearance.roleOptions.college')" value="CollegeAdmin" /><el-option :label="t('graduationClearance.roleOptions.counselor')" value="Counselor" /></el-select>
            <el-switch v-model="item.isRequired" :active-text="t('graduationClearance.requiredShort')" />
            <el-button link type="danger" @click="removeItem(index)">{{ t('graduationClearance.remove') }}</el-button>
          </div>
        </div>
      </el-form>
      <template #footer><el-button @click="createDialog=false">{{ t('graduationClearance.cancel') }}</el-button><el-button type="primary" @click="createBatch">{{ t('graduationClearance.createAndGenerate') }}</el-button></template>
    </el-dialog>

    <el-dialog v-model="recordDialog" :title="t('graduationClearance.updateItem')" width="580px">
      <div v-if="recordTarget" class="review-target"><span>{{ recordTarget.studentNumber }}</span><b>{{ recordTarget.name }} · {{ recordTarget.itemName }}</b><p>{{ recordTarget.responsibleUnit }}</p></div>
      <el-form label-position="top"><el-form-item :label="t('graduationClearance.processingStatus')"><el-radio-group v-model="recordForm.status"><el-radio-button value="Completed">{{ statusLabel('Completed') }}</el-radio-button><el-radio-button value="Waived">{{ statusLabel('Waived') }}</el-radio-button><el-radio-button value="Pending">{{ t('graduationClearance.resetPending') }}</el-radio-button></el-radio-group></el-form-item><el-form-item :label="t('graduationClearance.processingNotes')"><el-input v-model="recordForm.notes" type="textarea" :rows="4" maxlength="500" show-word-limit /></el-form-item></el-form>
      <template #footer><el-button @click="recordDialog=false">{{ t('graduationClearance.cancel') }}</el-button><el-button type="primary" @click="saveRecord">{{ t('graduationClearance.saveStatus') }}</el-button></template>
    </el-dialog>
  </div>
</template>
