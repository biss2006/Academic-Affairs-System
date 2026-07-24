<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { Plus, Refresh, Search } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../api/http'
import { useAuthStore } from '../stores/auth'

type Kind = 'campuses' | 'colleges' | 'majors' | 'classes' | 'terms' | 'buildings' | 'classrooms'
interface Row { id: string; code: string; name: string; isEnabled: boolean; [key: string]: unknown }

const tabs: { key: Kind; label: string; hint: string }[] = [
  { key: 'campuses', label: '校区', hint: '学校的物理校区' },
  { key: 'colleges', label: '学院', hint: '教学组织单位' },
  { key: 'majors', label: '专业', hint: '专业与授予学位' },
  { key: 'classes', label: '行政班', hint: '按年级组织的班级' },
  { key: 'terms', label: '学期', hint: '教学运行时间轴' },
  { key: 'buildings', label: '教学楼', hint: '校区内教学建筑' },
  { key: 'classrooms', label: '教室', hint: '可排课教学空间' },
]

const auth = useAuthStore()
const active = ref<Kind>('campuses')
const rows = ref<Row[]>([])
const loading = ref(false)
const dialogVisible = ref(false)
const editingId = ref('')
const keyword = ref('')
const references = reactive<Record<string, any[]>>({
  campuses: [], colleges: [], majors: [], buildings: [], counselors: [],
})
const form = reactive<Record<string, any>>({})

const title = computed(() => tabs.find((x) => x.key === active.value)?.label ?? '')
const canManage = computed(() =>
  auth.user?.roles.some((role) => ['SuperAdmin', 'AcademicAdmin'].includes(role)) ?? false,
)
const filteredRows = computed(() => {
  const q = keyword.value.trim().toLowerCase()
  if (!q) return rows.value
  return rows.value.filter((row) =>
    [row.code, row.name, row.collegeName, row.campusName, row.majorName, row.buildingName]
      .filter(Boolean).some((value) => String(value).toLowerCase().includes(q)),
  )
})

function resetForm(row?: Row) {
  Object.keys(form).forEach((key) => delete form[key])
  Object.assign(form, {
    code: '', name: '', sortOrder: 0, isEnabled: true,
    campusId: undefined, collegeId: undefined, majorId: undefined, buildingId: undefined,
    shortName: '', degreeType: '学士', schoolingYears: 4,
    grade: new Date().getFullYear(), counselorUserId: undefined,
    academicYear: `${new Date().getFullYear()}-${new Date().getFullYear() + 1}`,
    season: 'Autumn', startDate: '', endDate: '', isCurrent: false,
    capacity: 60, roomType: '普通教室', equipment: '',
  }, row ?? {})
}

async function load() {
  loading.value = true
  try {
    rows.value = (await http.get(`/base-data/${active.value}`)).data
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function loadReferences() {
  const kinds = ['campuses', 'colleges', 'majors', 'buildings'] as const
  await Promise.all(kinds.map(async (kind) => {
    references[kind] = (await http.get(`/base-data/${kind}`)).data
  }))
  if (canManage.value) {
    references.counselors = (await http.get('/base-data/counselors')).data
  }
}

async function changeTab() {
  keyword.value = ''
  await load()
}

function openCreate() {
  editingId.value = ''
  resetForm()
  dialogVisible.value = true
}

function openEdit(row: any) {
  editingId.value = row.id
  resetForm(row)
  dialogVisible.value = true
}

async function save() {
  if (!form.code?.trim() || !form.name?.trim()) {
    ElMessage.warning('请填写编码和名称。')
    return
  }
  try {
    if (editingId.value) {
      await http.put(`/base-data/${active.value}/${editingId.value}`, form)
    } else {
      await http.post(`/base-data/${active.value}`, form)
    }
    ElMessage.success(editingId.value ? '已保存修改' : `已新增${title.value}`)
    dialogVisible.value = false
    await Promise.all([load(), loadReferences()])
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

async function remove(row: any) {
  try {
    await ElMessageBox.confirm(
      `确定删除“${row.name}”吗？已被业务引用的数据将无法删除。`,
      '删除确认',
      { type: 'warning', confirmButtonText: '删除', cancelButtonText: '取消' },
    )
    await http.delete(`/base-data/${active.value}/${row.id}`)
    ElMessage.success('已删除')
    await load()
  } catch (error: any) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  }
}

onMounted(async () => {
  await Promise.all([load(), loadReferences()])
})
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">MASTER DATA</span>
        <h2>基础数据</h2>
        <p>先建立稳定的组织与教学资源编码，后续业务均从这里引用。</p>
      </div>
      <el-button v-if="canManage" type="primary" :icon="Plus" @click="openCreate">新增{{ title }}</el-button>
    </section>

    <section class="data-card">
      <nav class="data-tabs" aria-label="基础数据分类">
        <button
          v-for="tab in tabs"
          :key="tab.key"
          type="button"
          :class="{ active: active === tab.key }"
          @click="active = tab.key; changeTab()"
        >
          <b>{{ tab.label }}</b>
          <span>{{ tab.hint }}</span>
        </button>
      </nav>

      <div class="table-toolbar">
        <el-input v-model="keyword" :prefix-icon="Search" clearable placeholder="搜索编码、名称或所属单位" />
        <el-button :icon="Refresh" @click="load">刷新</el-button>
        <span>共 {{ filteredRows.length }} 条</span>
      </div>

      <el-table v-loading="loading" :data="filteredRows" class="data-table">
        <el-table-column prop="code" label="编码" min-width="130" />
        <el-table-column prop="name" label="名称" min-width="180" />
        <el-table-column v-if="active === 'colleges'" prop="campusName" label="所属校区" min-width="140" />
        <el-table-column v-if="active === 'majors'" prop="collegeName" label="所属学院" min-width="150" />
        <el-table-column v-if="active === 'majors'" prop="degreeType" label="学位类型" min-width="120" />
        <el-table-column v-if="active === 'classes'" prop="majorName" label="所属专业" min-width="170" />
        <el-table-column v-if="active === 'classes'" prop="grade" label="年级" width="90" />
        <el-table-column v-if="active === 'classes'" prop="counselorName" label="辅导员" min-width="120">
          <template #default="{ row }">{{ row.counselorName || '未分配' }}</template>
        </el-table-column>
        <el-table-column v-if="active === 'terms'" prop="academicYear" label="学年" width="120" />
        <el-table-column v-if="active === 'terms'" label="当前学期" width="100">
          <template #default="{ row }"><el-tag v-if="row.isCurrent" type="success">当前</el-tag><span v-else>—</span></template>
        </el-table-column>
        <el-table-column v-if="active === 'buildings'" prop="campusName" label="所属校区" min-width="140" />
        <el-table-column v-if="active === 'classrooms'" prop="buildingName" label="教学楼" min-width="130" />
        <el-table-column v-if="active === 'classrooms'" prop="capacity" label="容量" width="90" />
        <el-table-column label="状态" width="90">
          <template #default="{ row }">
            <span class="table-status" :class="{ off: !row.isEnabled }">{{ row.isEnabled ? '启用' : '停用' }}</span>
          </template>
        </el-table-column>
        <el-table-column v-if="canManage" label="操作" width="150" fixed="right">
          <template #default="{ row }">
            <el-button link type="primary" @click="openEdit(row)">编辑</el-button>
            <el-button link type="danger" @click="remove(row)">删除</el-button>
          </template>
        </el-table-column>
        <template #empty><el-empty description="暂无数据，点击右上角开始新增" /></template>
      </el-table>
    </section>

    <el-dialog v-model="dialogVisible" :title="`${editingId ? '编辑' : '新增'}${title}`" width="560px">
      <el-form label-position="top" class="entity-form">
        <div class="form-grid">
          <el-form-item label="编码" required><el-input v-model="form.code" placeholder="用于唯一识别" /></el-form-item>
          <el-form-item label="名称" required><el-input v-model="form.name" /></el-form-item>
        </div>
        <el-form-item v-if="active === 'campuses'" label="地址">
          <el-input v-model="form.description" />
        </el-form-item>
        <el-form-item v-if="active === 'colleges' || active === 'buildings'" label="所属校区">
          <el-select v-model="form.campusId" clearable>
            <el-option v-for="item in references.campuses" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <el-form-item v-if="active === 'colleges'" label="学院简称"><el-input v-model="form.shortName" /></el-form-item>
        <el-form-item v-if="active === 'majors'" label="所属学院" required>
          <el-select v-model="form.collegeId">
            <el-option v-for="item in references.colleges" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <div v-if="active === 'majors'" class="form-grid">
          <el-form-item label="学位类型"><el-input v-model="form.degreeType" /></el-form-item>
          <el-form-item label="学制"><el-input-number v-model="form.schoolingYears" :min="1" :max="8" /></el-form-item>
        </div>
        <el-form-item v-if="active === 'classes'" label="所属专业" required>
          <el-select v-model="form.majorId" filterable>
            <el-option v-for="item in references.majors" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <div v-if="active === 'classes'" class="form-grid">
          <el-form-item label="年级"><el-input-number v-model="form.grade" :min="2000" :max="2200" /></el-form-item>
          <el-form-item label="辅导员账号">
            <el-select v-model="form.counselorUserId" clearable filterable>
              <el-option
                v-for="item in references.counselors"
                :key="item.id"
                :label="`${item.displayName}${item.staffNumber ? ` · ${item.staffNumber}` : ''}`"
                :value="item.id"
              />
            </el-select>
          </el-form-item>
        </div>
        <template v-if="active === 'terms'">
          <div class="form-grid">
            <el-form-item label="学年"><el-input v-model="form.academicYear" /></el-form-item>
            <el-form-item label="学期季">
              <el-select v-model="form.season">
                <el-option label="秋季学期" value="Autumn" />
                <el-option label="春季学期" value="Spring" />
                <el-option label="夏季学期" value="Summer" />
              </el-select>
            </el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item label="开始日期"><el-date-picker v-model="form.startDate" value-format="YYYY-MM-DD" /></el-form-item>
            <el-form-item label="结束日期"><el-date-picker v-model="form.endDate" value-format="YYYY-MM-DD" /></el-form-item>
          </div>
          <el-form-item><el-checkbox v-model="form.isCurrent">设为当前学期</el-checkbox></el-form-item>
        </template>
        <el-form-item v-if="active === 'classrooms'" label="所属教学楼" required>
          <el-select v-model="form.buildingId">
            <el-option v-for="item in references.buildings" :key="item.id" :label="`${item.campusName} · ${item.name}`" :value="item.id" />
          </el-select>
        </el-form-item>
        <div v-if="active === 'classrooms'" class="form-grid">
          <el-form-item label="容量"><el-input-number v-model="form.capacity" :min="1" :max="1000" /></el-form-item>
          <el-form-item label="教室类型"><el-input v-model="form.roomType" /></el-form-item>
        </div>
        <el-form-item v-if="active === 'classrooms'" label="设备"><el-input v-model="form.equipment" /></el-form-item>
        <div class="form-grid compact">
          <el-form-item label="排序"><el-input-number v-model="form.sortOrder" :min="0" /></el-form-item>
          <el-form-item label="状态"><el-switch v-model="form.isEnabled" active-text="启用" inactive-text="停用" /></el-form-item>
        </div>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" @click="save">保存</el-button>
      </template>
    </el-dialog>
  </div>
</template>
