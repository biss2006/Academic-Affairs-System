<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { Location, Refresh, Search } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../../../api/http'
import { academicTermLabel, academicTermOptionClass } from '../../../utils/academicTerms'

interface TermOption {
  id: string
  name: string
  startDate: string
  endDate: string
  isCurrent: boolean
  isArchived: boolean
  hasPublishedTimetable: boolean
}

interface PlaceOption {
  id: string
  code: string
  name: string
  campusId?: string
}

interface TimeSlotOption {
  periodNumber: number
  name: string
  startTime: string
  endTime: string
}

interface FreeClassroom {
  id: string
  code: string
  name: string
  capacity: number
  buildingId: string
  buildingName: string
  campusId: string
  campusName: string
}

const { t } = useI18n()
const weekdayOptions = computed(() => [1, 2, 3, 4, 5, 6, 7].map(value => ({ value, label: t(`freeClassrooms.weekdays.${value}`) })))
const terms = ref<TermOption[]>([])
const campuses = ref<PlaceOption[]>([])
const buildings = ref<PlaceOption[]>([])
const timeSlots = ref<TimeSlotOption[]>([])
const classrooms = ref<FreeClassroom[]>([])
const loading = ref(false)
const searched = ref(false)
const resultPage = ref(1)
const pageSize = 48
const form = reactive({
  academicTermId: '',
  week: 1,
  dayOfWeek: new Date().getDay() || 7,
  startPeriod: 1,
  periodCount: 1,
  campusId: '',
  buildingId: '',
  minimumCapacity: undefined as number | undefined,
})

const selectedTerm = computed(() =>
  terms.value.find((item) => item.id === form.academicTermId),
)
const filteredBuildings = computed(() =>
  buildings.value.filter((item) => !form.campusId || item.campusId === form.campusId),
)
const availableStartPeriods = computed(() =>
  timeSlots.value.filter((slot) =>
    timeSlots.value.some((candidate) =>
      candidate.periodNumber === slot.periodNumber + form.periodCount - 1,
    ),
  ),
)
const pagedClassrooms = computed(() =>
  classrooms.value.slice((resultPage.value - 1) * pageSize, resultPage.value * pageSize),
)
const groupedRooms = computed(() => {
  const groups = new Map<string, { campusName: string; buildingName: string; rooms: FreeClassroom[] }>()
  for (const room of pagedClassrooms.value) {
    const key = `${room.campusId}:${room.buildingId}`
    const group = groups.get(key) ?? {
      campusName: room.campusName,
      buildingName: room.buildingName,
      rooms: [],
    }
    group.rooms.push(room)
    groups.set(key, group)
  }
  return [...groups.values()]
})
const querySummary = computed(() => {
  const day = weekdayOptions.value.find((item) => item.value === form.dayOfWeek)?.label ?? ''
  const end = form.startPeriod + form.periodCount - 1
  const periods = end === form.startPeriod
    ? t('freeClassrooms.period', { period: form.startPeriod })
    : t('freeClassrooms.periodRange', { start: form.startPeriod, end })
  return t('freeClassrooms.summary', { week: form.week, day, periods })
})

function calculateCurrentWeek(term?: TermOption) {
  if (!term) return 1
  const start = new Date(`${term.startDate}T00:00:00`)
  const today = new Date()
  const week = Math.floor((today.getTime() - start.getTime()) / 604800000) + 1
  return Math.min(30, Math.max(1, week))
}

function onCampusChanged() {
  if (!filteredBuildings.value.some((item) => item.id === form.buildingId)) {
    form.buildingId = ''
  }
}

let optionsRequest = 0
let searchRequest = 0
const optionsLoading = ref(false)

watch(form, () => {
  searchRequest++
  classrooms.value = []
  searched.value = false
  loading.value = false
}, { flush: 'sync' })

async function loadOptions(academicTermId?: string) {
  const request = ++optionsRequest
  optionsLoading.value = true
  try {
    const { data } = await http.get('/timetables/free-classrooms/options', {
      params: academicTermId ? { academicTermId } : undefined,
    })
    if (request !== optionsRequest) return
    terms.value = data.terms
    campuses.value = data.campuses
    buildings.value = data.buildings
    timeSlots.value = data.timeSlots
    if (!form.academicTermId) {
      form.academicTermId = data.selectedTermId ?? ''
      form.week = calculateCurrentWeek(
        terms.value.find((item) => item.id === form.academicTermId),
      )
    }
    if (!availableStartPeriods.value.some(
      (item) => item.periodNumber === form.startPeriod,
    )) {
      form.startPeriod = availableStartPeriods.value[0]?.periodNumber ?? 1
    }
  } catch (error) {
    if (request === optionsRequest) ElMessage.error(apiErrorMessage(error))
  } finally {
    if (request === optionsRequest) optionsLoading.value = false
  }
}

async function onTermChanged() {
  form.week = calculateCurrentWeek(selectedTerm.value)
  await loadOptions(form.academicTermId)
}

async function searchRooms() {
  if (!form.academicTermId) {
    ElMessage.warning(t('freeClassrooms.selectTermMessage'))
    return
  }
  const request = ++searchRequest
  loading.value = true
  try {
    const { data } = await http.get('/timetables/free-classrooms', {
      params: {
        academicTermId: form.academicTermId,
        week: form.week,
        dayOfWeek: form.dayOfWeek,
        startPeriod: form.startPeriod,
        periodCount: form.periodCount,
        campusId: form.campusId || undefined,
        buildingId: form.buildingId || undefined,
        minimumCapacity: form.minimumCapacity,
      },
    })
    if (request !== searchRequest) return
    classrooms.value = data.items
    resultPage.value = 1
    searched.value = true
  } catch (error) {
    if (request !== searchRequest) return
    classrooms.value = []
    searched.value = false
    ElMessage.error(apiErrorMessage(error))
  } finally {
    if (request === searchRequest) loading.value = false
  }
}

onMounted(async () => {
  await loadOptions()
})
</script>

<template>
  <section class="free-room-page">
    <header class="page-heading">
      <div>
        <span class="eyebrow">{{ t('displayLabels.studentService') }} {{ t('freeClassrooms.spaceSearch') }}</span>
        <h2>{{ t('freeClassrooms.title') }}</h2>
        <p>{{ t('freeClassrooms.description') }}</p>
      </div>
      <el-tag type="success" effect="plain">{{ t('freeClassrooms.officialOnly') }}</el-tag>
    </header>

    <el-card shadow="never" class="query-card">
      <el-form label-position="top" class="query-form">
        <el-form-item :label="t('freeClassrooms.term')">
          <el-select v-model="form.academicTermId" @change="onTermChanged">
            <el-option
              v-for="term in terms"
              :key="term.id"
              :label="academicTermLabel(term)"
              :value="term.id"
              :class="academicTermOptionClass(term)"
              :disabled="!term.hasPublishedTimetable"
            >
              <span>{{ term.name }}</span>
              <small v-if="!term.hasPublishedTimetable">{{ t('freeClassrooms.unpublished') }}</small>
            </el-option>
          </el-select>
        </el-form-item>
        <el-form-item :label="t('freeClassrooms.week')">
          <el-input-number v-model="form.week" :min="1" :max="30" />
        </el-form-item>
        <el-form-item :label="t('freeClassrooms.weekday')">
          <el-select v-model="form.dayOfWeek">
            <el-option
              v-for="item in weekdayOptions"
              :key="item.value"
              :label="item.label"
              :value="item.value"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('freeClassrooms.startPeriod')">
          <el-select v-model="form.startPeriod">
            <el-option
              v-for="slot in availableStartPeriods"
              :key="slot.periodNumber"
              :label="slot.startTime
                ? `${slot.name}（${slot.startTime.slice(0, 5)}—${slot.endTime.slice(0, 5)}）`
                : slot.name"
              :value="slot.periodNumber"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('freeClassrooms.periodCount')">
          <el-input-number v-model="form.periodCount" :min="1" :max="6" />
        </el-form-item>
        <el-form-item :label="t('freeClassrooms.campus')">
          <el-select v-model="form.campusId" clearable :placeholder="t('freeClassrooms.allCampuses')" @change="onCampusChanged">
            <el-option
              v-for="campus in campuses"
              :key="campus.id"
              :label="campus.name"
              :value="campus.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('freeClassrooms.building')">
          <el-select v-model="form.buildingId" clearable :placeholder="t('freeClassrooms.allBuildings')">
            <el-option
              v-for="building in filteredBuildings"
              :key="building.id"
              :label="building.name"
              :value="building.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('freeClassrooms.minimumCapacity')">
          <el-input-number
            v-model="form.minimumCapacity"
            :min="0"
            :max="10000"
            :placeholder="t('freeClassrooms.unlimited')"
          />
        </el-form-item>
        <div class="query-action">
          <el-button type="primary" :icon="Search" :disabled="optionsLoading" :loading="loading" @click="searchRooms">
            {{ t('freeClassrooms.search') }}
          </el-button>
        </div>
      </el-form>
    </el-card>

    <section v-loading="loading" class="result-panel">
      <div class="result-heading">
        <div>
          <span>{{ t('freeClassrooms.criteria') }}</span>
          <h3>{{ querySummary }}</h3>
        </div>
        <div v-if="searched" class="result-count">
          <strong>{{ classrooms.length }}</strong>
          <span>{{ t('freeClassrooms.roomCount') }}</span>
        </div>
        <el-button v-if="searched" text :icon="Refresh" @click="searchRooms">{{ t('freeClassrooms.refresh') }}</el-button>
      </div>

      <template v-if="searched && groupedRooms.length">
        <div class="building-groups">
          <article v-for="group in groupedRooms" :key="`${group.campusName}-${group.buildingName}`">
            <header>
              <el-icon><Location /></el-icon>
              <div>
                <small>{{ group.campusName }}</small>
                <h4>{{ group.buildingName }}</h4>
              </div>
              <span>{{ t('freeClassrooms.rooms', { count: group.rooms.length }) }}</span>
            </header>
            <div class="room-grid">
              <div v-for="room in group.rooms" :key="room.id" class="room-item">
                <b>{{ room.name }}</b>
                <span>{{ room.code }}</span>
                <em>{{ t('freeClassrooms.capacity', { count: room.capacity }) }}</em>
              </div>
            </div>
          </article>
        </div>
        <el-pagination
          v-if="classrooms.length > pageSize"
          v-model:current-page="resultPage"
          class="result-pagination"
          background
          layout="prev, pager, next, jumper"
          :page-size="pageSize"
          :total="classrooms.length"
        />
      </template>
      <el-empty
        v-else-if="searched"
        :description="t('freeClassrooms.empty')"
      />
      <el-empty v-else :description="t('freeClassrooms.initial')" />
    </section>
  </section>
</template>

<style scoped>
.free-room-page {
  display: grid;
  gap: 20px;
}

.result-heading,
.result-count,
.building-groups article > header,
.room-item {
  display: flex;
  align-items: center;
}

h2,
h3,
h4,
p {
  margin: 0;
}

.result-panel h2 {
  margin-top: 5px;
  color: var(--ink);
  font-size: 25px;
}

.query-card {
  border-color: var(--line);
}

.query-form {
  display: grid;
  grid-template-columns: repeat(4, minmax(150px, 1fr));
  gap: 2px 16px;
  align-items: end;
}

.query-form :deep(.el-form-item) {
  margin-bottom: 12px;
}

.query-form :deep(.el-select),
.query-form :deep(.el-input-number) {
  width: 100%;
}

.query-form small {
  float: right;
  margin-left: 12px;
  color: #a0aec0;
}

.query-action {
  padding-bottom: 12px;
}

.query-action .el-button {
  width: 100%;
}

.result-panel {
  min-height: 260px;
  padding: 22px;
  border: 1px solid var(--line);
  background: var(--surface);
}

.result-heading {
  gap: 18px;
  padding-bottom: 18px;
  border-bottom: 1px solid #edf2f5;
}

.result-heading > div:first-child {
  flex: 1;
}

.result-heading span,
.building-groups small,
.room-item span {
  color:var(--muted);
  font-size: 13px;
}

.result-heading h3 {
  margin-top: 3px;
  color:var(--ink);
  font-size: 17px;
}

.result-count {
  gap: 7px;
}

.result-count strong {
  color: #16867c;
  font-size: 24px;
}

.building-groups {
  display: grid;
  gap: 18px;
  margin-top: 20px;
}

.result-pagination {
  justify-content: flex-end;
  margin-top: 20px;
}

.building-groups article {
  border: 1px solid var(--line);
}

.building-groups article > header {
  gap: 10px;
  padding: 13px 16px;
  border-bottom: 1px solid #e7eef1;
  background: #f5faf9;
  color: #17867c;
}

.building-groups article > header div {
  flex: 1;
}

.building-groups h4 {
  margin-top: 2px;
  color:var(--ink);
}

.building-groups article > header > span {
  color: #17867c;
  font-size: 13px;
  font-weight: 700;
}

.room-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(170px, 1fr));
  gap: 1px;
  background: #e7eef1;
}

.room-item {
  min-height: 92px;
  align-items: flex-start;
  flex-direction: column;
  padding: 14px;
  background: var(--surface);
}

.room-item b {
  color:var(--ink);
}

.room-item em {
  margin-top: auto;
  color: #17867c;
  font-size: 13px;
  font-style: normal;
}

@media (max-width: 1000px) {
  .query-form {
    grid-template-columns: repeat(2, minmax(150px, 1fr));
  }
}

@media (max-width: 600px) {
  .page-heading,
  .result-heading {
    align-items: flex-start;
    flex-direction: column;
  }

  .query-form {
    grid-template-columns: 1fr;
  }

  .result-panel {
    padding: 16px;
  }

  .building-groups {
    gap: 14px;
    margin-top: 16px;
  }

  .building-groups article > header {
    padding: 12px;
  }

  .room-grid {
    grid-template-columns: 1fr;
  }

  .room-item {
    min-height: 76px;
    padding: 13px 14px;
  }
}
</style>
