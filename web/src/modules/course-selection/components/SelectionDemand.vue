<script setup lang="ts">
import { computed, ref, watch } from "vue"
import { useI18n } from "vue-i18n"
import http, { apiErrorMessage } from "../../../api/http"
import { downloadApiFile } from "../../../api/excel"

interface DemandRow {
  courseCode: string
  courseName: string
  taskNumber: string
  capacity: number
  enrolled: number
  waiting: number
  taskCapacity: number
  roomCapacity: number | null
  extraSeats: number
  advice: string
}
interface DemandReport {
  total: number
  enrolled: number
  waiting: number
  items: DemandRow[]
}

const props = defineProps<{ roundId: string; roundName: string }>()
const { t, locale } = useI18n()
const open = ref(false)
const page = ref(1)
const waitingOnly = ref(false)
const loading = ref(false)
const downloading = ref(false)
const error = ref("")
const report = ref<DemandReport>()
const endpoint = computed(() => `/course-selections/rounds/${props.roundId}/demand`)
const refresh = ref(0)
const percent = computed(() => new Intl.NumberFormat(locale.value, {
  style: "percent", maximumFractionDigits: 1,
}))
function ratio(value: number, total: number) {
  return total > 0 ? percent.value.format(value / total) : "—"
}

watch([open, endpoint, waitingOnly, page, locale, refresh], async (_, __, cleanup) => {
  report.value = undefined
  error.value = ""
  if (!open.value) return
  const request = new AbortController()
  cleanup(() => request.abort())
  loading.value = true
  try {
    const { data } = await http.get<DemandReport>(endpoint.value, {
      params: { page: page.value, waitingOnly: waitingOnly.value }, signal: request.signal,
    })
    if (request.signal.aborted) return
    if (!data.items.length && page.value > 1) page.value = 1
    else report.value = data
  } catch (cause) {
    if (!request.signal.aborted) error.value = apiErrorMessage(cause)
  } finally {
    if (!request.signal.aborted) loading.value = false
  }
})

async function exportReport() {
  if (downloading.value) return
  downloading.value = true
  try {
    await downloadApiFile(endpoint.value + ".xlsx", t("selectionDemand.file"), {
      params: { waitingOnly: waitingOnly.value },
    })
  } catch (cause) {
    ElMessage.error(apiErrorMessage(cause))
  } finally {
    downloading.value = false
  }
}
</script>

<template>
  <el-button @click="open = true">{{ t("selectionDemand.title") }}</el-button>
  <el-dialog v-model="open" :title="t('selectionDemand.title')" width="min(96vw, 1100px)" top="5vh" append-to-body>
    <div class="demand-tools">
      <strong>{{ roundName }}</strong>
      <el-checkbox v-model="waitingOnly" @change="page = 1">{{ t("selectionDemand.only") }}</el-checkbox>
      <el-button :disabled="loading" @click="refresh++">{{ t("businessLabels.refresh") }}</el-button>
      <el-button :disabled="!report?.total" :loading="downloading" @click="exportReport">
        {{ t("businessLabels.exportFiltered") }}
      </el-button>
    </div>
    <div v-loading="loading" class="demand-results">
      <el-alert v-if="error" type="error" :title="error" :closable="false" />
      <template v-if="report">
        <p>{{ t("selectionDemand.summary", {
          total: report.total, enrolled: report.enrolled, waiting: report.waiting,
          rate: ratio(report.enrolled, report.enrolled + report.waiting),
        }) }}</p>
        <el-table :data="report.items" max-height="50vh" class="data-table">
          <el-table-column :label="t('batchBusiness.teachingClassCourse')" min-width="180">
            <template #default="{ row }">
              <b>{{ row.courseName }}</b><br />{{ row.courseCode }} · {{ row.taskNumber }}
            </template>
          </el-table-column>
          <el-table-column prop="capacity" :label="t('businessLabels.capacity')" width="96" />
          <el-table-column prop="enrolled" :label="t('selectionDemand.enrolled')" width="92" />
          <el-table-column prop="waiting" :label="t('selectionDemand.waiting')" width="92" />
          <el-table-column :label="t('selectionDemand.rate')" width="110">
            <template #default="{ row }">{{ ratio(row.enrolled + row.waiting, row.capacity) }}</template>
          </el-table-column>
          <el-table-column :label="t('selectionDemand.met')" width="115">
            <template #default="{ row }">{{ ratio(row.enrolled, row.enrolled + row.waiting) }}</template>
          </el-table-column>
          <el-table-column :label="t('selectionDemand.limits')" min-width="136">
            <template #default="{ row }">{{ row.taskCapacity }} / {{ row.roomCapacity ?? "—" }}</template>
          </el-table-column>
          <el-table-column :label="t('selectionDemand.advice')" min-width="178">
            <template #default="{ row }">
              <b v-if="row.extraSeats">{{ t("selectionDemand.extra", { count: row.extraSeats }) }}</b>
              <div>{{ row.advice }}</div>
            </template>
          </el-table-column>
        </el-table>
        <el-pagination v-if="report.total > 20" v-model:current-page="page" small
          layout="prev, pager, next" :pager-count="5" :page-size="20" :total="report.total" />
      </template>
    </div>
    <p class="demand-note">{{ t("selectionDemand.note") }}</p>
  </el-dialog>
</template>

<style scoped>
.demand-tools { display: flex; align-items: center; flex-wrap: wrap; gap: 12px; }
.demand-tools strong { margin-right: auto; overflow-wrap: anywhere; }
.demand-tools .el-button { margin: 0; }
.demand-results { min-height: 90px; margin-block: 16px; }
.demand-results p { font-weight: 600; line-height: 1.7; }
.demand-note { color: var(--el-text-color-secondary); line-height: 1.6; }
</style>
