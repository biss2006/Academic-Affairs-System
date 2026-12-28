<script setup lang="ts">
import { ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../../../api/http'

interface CreditCourseDetail { courseCode: string; courseName: string; credits: number; sources: string[] }
interface CreditSnapshot { id: string; creditCount: number; creditFee: number; creditUnitPrice: number; calculatedAt: string; calculatedByUserId: string | null; courses: CreditCourseDetail[] }
interface CreditDetails {
  hasSnapshot: boolean
  creditUnitPrice: number | null
  creditCount: number
  creditFee: number
  courses: CreditCourseDetail[]
}

const props = defineProps<{ isStudent: boolean; money: (amount: number) => string }>()
const billId = defineModel<string | null>({ required: true })
const { t, locale } = useI18n()
const details = ref<CreditDetails>()
const history = ref<CreditSnapshot[]>([])
const loading = ref(false)

watch(billId, async (id, _, onCleanup) => {
  if (!id) return
  const controller = new AbortController()
  const { signal } = controller
  onCleanup(() => controller.abort())
  loading.value = true
  details.value = undefined
  history.value = []
  try {
    const { data } = await http.get<CreditDetails>(`/tuition/bills/${id}/credit-details`, { signal })
    if (signal.aborted) return
    details.value = data
    if (!props.isStudent) {
      const response = await http.get<CreditSnapshot[]>(`/tuition/bills/${id}/credit-history`, { signal })
      if (!signal.aborted) history.value = response.data
    }
  } catch (error) {
    if (signal.aborted) return
    billId.value = null
    ElMessage.error(apiErrorMessage(error))
  } finally {
    if (!signal.aborted) loading.value = false
  }
})
</script>

<template>
  <el-dialog :model-value="!!billId" @close="billId = null" :title="t('tuition.creditDetailsTitle')" width="min(720px, 94vw)">
    <div v-loading="loading">
      <template v-if="details">
        <p class="credit-details-summary">{{ t('tuition.creditDetailsSummary', { count: details.creditCount, fee: money(details.creditFee) }) }}</p>
        <el-alert v-if="!details.hasSnapshot" :title="t('tuition.creditSnapshotMissing')" type="warning" :closable="false" show-icon />
        <p v-else class="credit-details-summary">{{ t('tuition.creditSnapshotPrice', { price: money(details.creditUnitPrice ?? 0) }) }}</p>
        <el-table v-if="details.hasSnapshot" :data="details.courses" :empty-text="t('tuition.creditDetailsEmpty')">
          <el-table-column prop="courseCode" :label="t('tuition.courseCode')" width="130" />
          <el-table-column prop="courseName" :label="t('tuition.courseName')" min-width="180" />
          <el-table-column prop="credits" :label="t('tuition.courseCredits')" width="100" />
          <el-table-column :label="t('tuition.creditSource')" min-width="170"><template #default="{ row }">{{ row.sources.map((source: string) => t(`tuition.creditSources.${source}`)).join('、') }}</template></el-table-column>
        </el-table>
        <el-collapse v-if="!isStudent && history.length" class="credit-history">
          <el-collapse-item :title="t('tuition.creditHistory')" name="history">
            <el-table :data="history">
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
      </template>
    </div>
  </el-dialog>
</template>

<style scoped>
.credit-details-summary{margin:0 0 12px;color:#52697b;font-weight:600}
</style>
