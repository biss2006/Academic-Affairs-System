<script setup lang="ts">
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
import { computed, onMounted, reactive, ref } from 'vue'
import {
  Document, Download, EditPen, Key, Plus, Search, Upload,
} from '@element-plus/icons-vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import { downloadApiFile, importExcel } from '../api/excel'

interface UserRow {
  id: string; userName: string; displayName: string; staffNumber?: string
  collegeId?: string; roles: string[]; isEnabled: boolean; lastLoginAt?: string
  counselorClasses: Array<{ id: string; code: string; name: string; grade: number }>
}
type DataScope = 'Self' | 'Class' | 'College' | 'All'
interface Permission {
  code: string; name: string; category: string; description: string; sensitive: boolean
}
interface Role {
  name: string; displayName: string; description: string; dataScope: DataScope
  privileged: boolean; permissions: Permission[]
}
interface AdministrativeClassOption {
  id: string; code: string; name: string; grade: number; majorName: string
  collegeId?: string; collegeName: string; counselorUserId?: string; counselorName?: string
}

const users = ref<UserRow[]>([])
const roles = ref<Role[]>([])
const colleges = ref<any[]>([])
const administrativeClasses = ref<AdministrativeClassOption[]>([])
const selectedCounselorClasses = ref<AdministrativeClassOption[]>([])
const classOptionsLoading = ref(false)
const loading = ref(false)
const importing = ref(false)
const fileInput = ref<HTMLInputElement>()
const dialogVisible = ref(false)
const roleDialogVisible = ref(false)
const passwordDialogVisible = ref(false)
const editingUser = ref<UserRow | null>(null)
const passwordUser = ref<UserRow | null>(null)
const editingRoles = ref<string[]>([])
const editingStaffNumber = ref('')
const editingCollegeId = ref<string>()
const editingCounselorClassIds = ref<string[]>([])
const keyword = ref('')
const roleFilter = ref<string>()
const collegeFilter = ref<string>()
const enabledFilter = ref<boolean>()
const loginFilter = ref<boolean>()
const page = ref(1)
const total = ref(0)
const pageSize = 20
const passwordForm = reactive({ newPassword: '', confirmPassword: '' })
const form = reactive({
  userName: '', displayName: '', password: '', staffNumber: '',
  collegeId: undefined as string | undefined, roles: [] as string[],
  counselorClassIds: [] as string[],
})
const isCreatingCounselor = computed(() => form.roles.includes('Counselor'))
const isEditingCounselor = computed(() => editingRoles.value.includes('Counselor'))
const scopePriority: Record<DataScope, number> = {
  Self: 0,
  Class: 1,
  College: 2,
  All: 3,
}
const scopeNames: Record<DataScope, string> = {
  Self: '本人数据',
  Class: '所带班级',
  College: '所属学院',
  All: '全校数据',
}
const editingScope = computed(() => {
  const values = roles.value
    .filter((role) => editingRoles.value.includes(role.name))
    .map((role) => role.dataScope)
  const effective = values.reduce<DataScope>(
    (current, value) =>
      scopePriority[value] > scopePriority[current] ? value : current,
    'Self',
  )
  return scopeNames[effective]
})
const roleByName = computed(() => new Map(roles.value.map(role => [role.name, role])))
const permissionsFor = (roleNames: string[]) => Array.from(new Map(
  roleNames.flatMap(name => roleByName.value.get(name)?.permissions ?? [])
    .map(permission => [permission.code, permission]),
).values())
const createPermissions = computed(() => permissionsFor(form.roles))
const editingPermissions = computed(() => permissionsFor(editingRoles.value))
const createHasPrivilegedRole = computed(() => form.roles.some(
  name => roleByName.value.get(name)?.privileged,
))
const editingHasPrivilegedRole = computed(() => editingRoles.value.some(
  name => roleByName.value.get(name)?.privileged,
))
const roleLabel = (name: string) => roleByName.value.get(name)?.displayName ?? name
async function load(resetPage = false) {
  if (resetPage) page.value = 1
  loading.value = true
  try {
    const [userRes, roleRes, collegeRes] = await Promise.all([
      http.get('/users', {
        params: {
          page: page.value,
          pageSize,
          keyword: keyword.value.trim() || undefined,
          roleName: roleFilter.value,
          collegeId: collegeFilter.value,
          isEnabled: enabledFilter.value,
          hasLoggedIn: loginFilter.value,
        },
      }),
      http.get('/users/roles'),
      http.get('/base-data/colleges'),
    ])
    users.value = userRes.data.items
    total.value = userRes.data.total
    roles.value = roleRes.data
    colleges.value = collegeRes.data
    if (users.value.length === 0 && page.value > 1) {
      page.value--
      await load()
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function downloadTemplate() {
  try {
    await downloadApiFile('/users/template', '用户与权限导入模板.xlsx')
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

async function exportRows() {
  try {
    await downloadApiFile('/users/export', '用户与权限.xlsx', { params: {
      keyword: keyword.value.trim() || undefined,
      roleName: roleFilter.value,
      collegeId: collegeFilter.value,
      isEnabled: enabledFilter.value,
      hasLoggedIn: loginFilter.value,
    } })
    ElMessage.success('用户与权限已导出')
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

function chooseImportFile() {
  fileInput.value?.click()
}

async function handleImport(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (!file) return
  importing.value = true
  try {
    const preview = (await importExcel('/users/import', file, true)).data
    const confirmed = await ElMessageBox.confirm(
      `预检通过：将新增 ${preview.created} 个账号、更新 ${preview.updated} 个账号，共处理 ${preview.total} 个。确认正式导入？`,
      '确认账号导入',
      { type: 'warning', confirmButtonText: '正式导入', cancelButtonText: '取消' },
    ).then(() => true).catch(() => false)
    if (!confirmed) return
    const { data } = await importExcel('/users/import', file)
    ElMessage.success(`导入完成：新增 ${data.created} 个，更新 ${data.updated} 个`)
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    importing.value = false
  }
}

function openCreate() {
  Object.assign(form, {
    userName: '', displayName: '', password: '', staffNumber: '',
    collegeId: undefined, roles: [], counselorClassIds: [],
  })
  dialogVisible.value = true
}

async function fetchClassOptions(collegeId: string | undefined, keyword = '') {
  if (!collegeId) return []
  const response = await http.get('/users/counselor-class-options', {
    params: { collegeId, keyword: keyword.trim() || undefined, page: 1, pageSize: 100 },
  })
  return response.data.items as AdministrativeClassOption[]
}

async function loadCreateClassOptions(keyword = '') {
  classOptionsLoading.value = true
  try {
    administrativeClasses.value = await fetchClassOptions(form.collegeId, keyword)
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    classOptionsLoading.value = false
  }
}

async function loadEditClassOptions(keyword = '') {
  classOptionsLoading.value = true
  try {
    const options = await fetchClassOptions(editingCollegeId.value, keyword)
    administrativeClasses.value = [
      ...selectedCounselorClasses.value,
      ...options.filter(item => !selectedCounselorClasses.value.some(selected => selected.id === item.id)),
    ]
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    classOptionsLoading.value = false
  }
}

function changeCreateCollege() {
  form.counselorClassIds = []
  administrativeClasses.value = []
  void loadCreateClassOptions()
}

function changeEditCollege() {
  editingCounselorClassIds.value = []
  selectedCounselorClasses.value = []
  administrativeClasses.value = []
  void loadEditClassOptions()
}

async function create() {
  try {
    if (createHasPrivilegedRole.value) {
      const confirmed = await ElMessageBox.confirm(
        `将创建高权限账号“${form.displayName || form.userName}”，请确认人员与职责。`,
        '确认创建高权限账号',
        { type: 'warning', confirmButtonText: '确认创建', cancelButtonText: '取消' },
      ).then(() => true).catch(() => false)
      if (!confirmed) return
    }
    await http.post('/users', form)
    ElMessage.success('账号已创建')
    dialogVisible.value = false
    administrativeClasses.value = []
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

async function setStatus(row: any) {
  try {
    if (row.isEnabled) {
      const confirmed = await ElMessageBox.confirm(
        `停用“${row.displayName}”后，其访问令牌与登录会话将失效。`,
        '确认停用账号',
        { type: 'warning', confirmButtonText: '确认停用', cancelButtonText: '取消' },
      ).then(() => true).catch(() => false)
      if (!confirmed) return
    }
    await http.put(`/users/${row.id}/status`, { isEnabled: !row.isEnabled })
    ElMessage.success(row.isEnabled ? '账号已停用' : '账号已启用')
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

async function openRoleEditor(row: any) {
  editingUser.value = row
  editingRoles.value = [...row.roles]
  editingStaffNumber.value = row.staffNumber ?? ''
  editingCollegeId.value = row.collegeId
  editingCounselorClassIds.value = []
  selectedCounselorClasses.value = []
  administrativeClasses.value = []
  roleDialogVisible.value = true
  try {
    const [assignments, options] = await Promise.all([
      http.get(`/users/${row.id}/counselor-classes`),
      fetchClassOptions(row.collegeId),
    ])
    selectedCounselorClasses.value = assignments.data.map((item: AdministrativeClassOption) => ({
      ...item,
      counselorUserId: row.id,
      counselorName: row.displayName,
    }))
    editingCounselorClassIds.value = selectedCounselorClasses.value.map(item => item.id)
    administrativeClasses.value = [
      ...selectedCounselorClasses.value,
      ...options.filter(item => !selectedCounselorClasses.value.some(selected => selected.id === item.id)),
    ]
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

async function saveRoles() {
  if (!editingUser.value) return
  try {
    if (editingHasPrivilegedRole.value) {
      const confirmed = await ElMessageBox.confirm(
        `将为“${editingUser.value.displayName}”授予高风险平台权限，请确认人员与职责。`,
        '确认高权限角色',
        { type: 'warning', confirmButtonText: '确认授权', cancelButtonText: '取消' },
      ).then(() => true).catch(() => false)
      if (!confirmed) return
    }
    await http.put(`/users/${editingUser.value.id}/roles`, {
      staffNumber: editingStaffNumber.value,
      collegeId: editingCollegeId.value,
      roles: editingRoles.value,
      counselorClassIds: isEditingCounselor.value ? editingCounselorClassIds.value : [],
    })
    ElMessage.success('角色与数据范围已更新')
    roleDialogVisible.value = false
    administrativeClasses.value = []
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

function openPasswordReset(row: any) {
  passwordUser.value = row
  Object.assign(passwordForm, { newPassword: '', confirmPassword: '' })
  passwordDialogVisible.value = true
}

async function resetPassword() {
  if (!passwordUser.value) return
  if (passwordForm.newPassword.length < 8) {
    ElMessage.warning('新密码至少需要 8 位。')
    return
  }
  if (passwordForm.newPassword !== passwordForm.confirmPassword) {
    ElMessage.warning(t('auth.activation.mismatch'))
    return
  }
  try {
    await http.put(`/users/${passwordUser.value.id}/password`, {
      newPassword: passwordForm.newPassword,
    })
    ElMessage.success(`已重置 ${passwordUser.value.displayName} 的密码`)
    passwordDialogVisible.value = false
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

onMounted(load)
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">IDENTITY & ACCESS</span>
        <h2>{{ t('dataQuality.modules.identity') }}</h2>
        <p>统一查看角色能力、有效数据范围和高风险权限；所有授权仍由后端强制执行。</p>
      </div>
      <el-button type="primary" :icon="Plus" @click="openCreate">创建账号</el-button>
    </section>

    <section class="data-card permission-model-card">
      <div class="permission-model-heading">
        <div>
          <span class="section-kicker">ROLE CAPABILITY MAP</span>
          <h3>角色权限模型</h3>
        </div>
        <el-tag effect="plain">角色叠加取并集 · 数据范围取最高级</el-tag>
      </div>
      <el-collapse>
        <el-collapse-item v-for="role in roles" :key="role.name" :name="role.name">
          <template #title>
            <div class="role-model-title">
              <strong>{{ role.displayName }}</strong>
              <code>{{ role.name }}</code>
              <el-tag size="small" effect="plain">{{ scopeNames[role.dataScope] }}</el-tag>
              <el-tag v-if="role.privileged" size="small" type="danger">高风险</el-tag>
              <span>{{ role.description }}</span>
            </div>
          </template>
          <div class="permission-list">
            <el-tooltip
              v-for="permission in role.permissions"
              :key="permission.code"
              :content="permission.description"
              placement="top"
            >
              <el-tag :type="permission.sensitive ? 'danger' : 'info'" effect="plain">
                {{ permission.name }}
              </el-tag>
            </el-tooltip>
          </div>
        </el-collapse-item>
      </el-collapse>
    </section>

    <section class="data-card">
      <div class="table-toolbar">
        <el-input
          v-model="keyword"
          :prefix-icon="Search"
          clearable
          placeholder="搜索账号、姓名、工号或角色"
          @clear="load(true)"
          @keyup.enter="load(true)"
        />
        <el-select v-model="roleFilter" clearable :placeholder="t('calendar.allRoles')" @change="load(true)">
          <el-option v-for="role in roles" :key="role.name" :label="role.name" :value="role.name" />
        </el-select>
        <el-select v-model="collegeFilter" clearable :placeholder="t('businessLabels.allColleges')" @change="load(true)">
          <el-option v-for="college in colleges" :key="college.id" :label="college.name" :value="college.id" />
        </el-select>
        <el-select v-model="enabledFilter" clearable placeholder="全部账号状态" @change="load(true)">
          <el-option :label="t('businessLabels.enabled')" :value="true" />
          <el-option label="停用" :value="false" />
        </el-select>
        <el-select v-model="loginFilter" clearable placeholder="全部登录情况" @change="load(true)">
          <el-option label="已登录过" :value="true" />
          <el-option label="从未登录" :value="false" />
        </el-select>
        <el-button :icon="Search" @click="load(true)">{{ t('businessLabels.search') }}</el-button>
        <el-button :icon="Document" @click="downloadTemplate">{{ t('businessLabels.downloadTemplate') }}</el-button>
        <el-button :icon="Upload" :loading="importing" @click="chooseImportFile">{{ t('courses.excelImport') }}</el-button>
        <el-button :icon="Download" @click="exportRows">{{ t('businessLabels.exportAll') }}</el-button>
        <input
          ref="fileInput"
          class="visually-hidden"
          type="file"
          accept=".xlsx"
          @change="handleImport"
        />
        <span>共 {{ total }} 个账号</span>
      </div>
      <el-table
        v-loading="loading"
        :data="users"
      >
        <el-table-column prop="userName" :label="t('auth.login.username')" min-width="130" />
        <el-table-column prop="displayName" :label="t('businessLabels.name')" min-width="120" />
        <el-table-column prop="staffNumber" label="工号/学号" min-width="130">
          <template #default="{ row }">{{ row.staffNumber || '—' }}</template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.role')" min-width="220">
          <template #default="{ row }">
            <el-tag v-for="role in row.roles" :key="role" class="role-tag" effect="plain">{{ roleLabel(role) }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="所带行政班" min-width="230">
          <template #default="{ row }">
            <template v-if="row.counselorClasses?.length">
              <el-tag
                v-for="item in row.counselorClasses.slice(0, 3)"
                :key="item.id"
                class="role-tag"
                effect="plain"
                type="success"
              >{{ item.name }}</el-tag>
              <span v-if="row.counselorClasses.length > 3" class="field-help">+{{ row.counselorClasses.length - 3 }} 个</span>
            </template>
            <span v-else>—</span>
          </template>
        </el-table-column>
        <el-table-column label="最后登录" min-width="170">
          <template #default="{ row }">{{ row.lastLoginAt ? new Date(row.lastLoginAt).toLocaleString() : '尚未登录' }}</template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="90">
          <template #default="{ row }"><span class="table-status" :class="{ off: !row.isEnabled }">{{ row.isEnabled ? '启用' : '停用' }}</span></template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.actions')" width="250" fixed="right">
          <template #default="{ row }">
            <el-button link type="primary" :icon="EditPen" @click="openRoleEditor(row)">
              调整角色
            </el-button>
            <el-button link type="primary" :icon="Key" @click="openPasswordReset(row)">
              重置密码
            </el-button>
            <el-button link :type="row.isEnabled ? 'danger' : 'primary'" @click="setStatus(row)">
              {{ row.isEnabled ? '停用' : '启用' }}
            </el-button>
          </template>
        </el-table-column>
      </el-table>
      <el-pagination
        v-if="total > pageSize"
        v-model:current-page="page"
        :page-size="pageSize"
        :total="total"
        layout="total, prev, pager, next"
        class="table-pagination"
        @current-change="() => load()"
      />
    </section>

    <el-dialog v-model="dialogVisible" title="创建账号" width="540px">
      <el-form label-position="top" class="entity-form">
        <div class="form-grid">
          <el-form-item :label="t('auth.account.username')" required><el-input v-model="form.userName" /></el-form-item>
          <el-form-item :label="t('businessLabels.name')" required><el-input v-model="form.displayName" /></el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="初始密码" required><el-input v-model="form.password" type="password" show-password /></el-form-item>
          <el-form-item label="工号/学号"><el-input v-model="form.staffNumber" /></el-form-item>
        </div>
        <el-form-item label="所属学院">
          <el-select v-model="form.collegeId" clearable @change="changeCreateCollege">
            <el-option v-for="item in colleges" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('businessLabels.role')" required>
          <el-select v-model="form.roles" multiple>
            <el-option v-for="role in roles" :key="role.name" :label="`${role.name} · ${role.description}`" :value="role.name" />
          </el-select>
        </el-form-item>
        <div v-if="createPermissions.length" class="permission-preview">
          <span>合并后功能权限</span>
          <el-tag
            v-for="permission in createPermissions"
            :key="permission.code"
            :type="permission.sensitive ? 'danger' : 'info'"
            effect="plain"
          >{{ permission.name }}</el-tag>
        </div>
        <el-form-item v-if="isCreatingCounselor" label="所带行政班">
          <el-select
            v-model="form.counselorClassIds"
            multiple
            filterable
            remote
            reserve-keyword
            collapse-tags
            :loading="classOptionsLoading"
            :remote-method="loadCreateClassOptions"
            :disabled="!form.collegeId"
            placeholder="输入班级编码、名称或专业搜索"
          >
            <el-option
              v-for="item in administrativeClasses"
              :key="item.id"
              :disabled="Boolean(item.counselorUserId)"
              :label="`${item.grade}级 · ${item.name} · ${item.majorName}${item.counselorName ? `（已绑定${item.counselorName}）` : ''}`"
              :value="item.id"
            />
          </el-select>
          <span class="field-help">学院仅表示组织归属，辅导员的数据权限严格来自这里选择的行政班。</span>
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">{{ t('businessLabels.cancel') }}</el-button>
        <el-button type="primary" @click="create">创建账号</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="passwordDialogVisible" title="重置密码" width="460px">
      <div v-if="passwordUser" class="role-editor-summary">
        <strong>{{ passwordUser.displayName }}</strong>
        <span>{{ passwordUser.userName }}</span>
      </div>
      <el-alert
        :closable="false"
        type="warning"
        show-icon
        title="保存后旧密码立即失效，请通过安全渠道通知本人。"
      />
      <el-form label-position="top" class="entity-form password-reset-form">
        <el-form-item label="新密码" required>
          <el-input v-model="passwordForm.newPassword" type="password" show-password />
        </el-form-item>
        <el-form-item label="再次输入新密码" required>
          <el-input
            v-model="passwordForm.confirmPassword"
            type="password"
            show-password
            @keyup.enter="resetPassword"
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="passwordDialogVisible = false">{{ t('businessLabels.cancel') }}</el-button>
        <el-button type="primary" @click="resetPassword">确认重置</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="roleDialogVisible" title="调整角色与数据范围" width="540px">
      <div v-if="editingUser" class="role-editor-summary">
        <strong>{{ editingUser.displayName }}</strong>
        <span>{{ editingUser.userName }} · {{ editingUser.staffNumber || '未关联工号/学号' }}</span>
      </div>
      <el-form label-position="top" class="entity-form">
        <div class="form-grid">
          <el-form-item label="工号/学号">
            <el-input v-model="editingStaffNumber" />
          </el-form-item>
          <el-form-item label="所属学院">
            <el-select v-model="editingCollegeId" clearable @change="changeEditCollege">
              <el-option
                v-for="item in colleges"
                :key="item.id"
                :label="item.name"
                :value="item.id"
              />
            </el-select>
          </el-form-item>
        </div>
        <el-form-item :label="t('businessLabels.role')" required>
          <el-select v-model="editingRoles" multiple>
            <el-option
              v-for="role in roles"
              :key="role.name"
              :label="`${role.name} · ${role.description}`"
              :value="role.name"
            />
          </el-select>
        </el-form-item>
        <div v-if="editingPermissions.length" class="permission-preview">
          <span>合并后功能权限</span>
          <el-tag
            v-for="permission in editingPermissions"
            :key="permission.code"
            :type="permission.sensitive ? 'danger' : 'info'"
            effect="plain"
          >{{ permission.name }}</el-tag>
        </div>
        <el-form-item v-if="isEditingCounselor" label="所带行政班">
          <el-select
            v-model="editingCounselorClassIds"
            multiple
            filterable
            remote
            reserve-keyword
            collapse-tags
            :loading="classOptionsLoading"
            :remote-method="loadEditClassOptions"
            :disabled="!editingCollegeId"
            placeholder="输入班级编码、名称或专业搜索"
          >
            <el-option
              v-for="item in administrativeClasses"
              :key="item.id"
              :disabled="Boolean(item.counselorUserId && item.counselorUserId !== editingUser?.id)"
              :label="`${item.grade}级 · ${item.name} · ${item.majorName}${item.counselorName && item.counselorUserId !== editingUser?.id ? `（已绑定${item.counselorName}）` : ''}`"
              :value="item.id"
            />
          </el-select>
          <span class="field-help">取消选择会解除该班绑定；已由其他辅导员负责的班级需先在行政班管理中完成交接。</span>
        </el-form-item>
        <el-alert
          :closable="false"
          type="info"
          show-icon
          :title="`保存后有效范围：${editingScope}`"
          description="学院是组织归属；辅导员权限以所带行政班为准。移除辅导员角色会同步解除全部班级绑定。"
        />
      </el-form>
      <template #footer>
        <el-button @click="roleDialogVisible = false">{{ t('businessLabels.cancel') }}</el-button>
        <el-button type="primary" :disabled="!editingRoles.length" @click="saveRoles">
          保存角色
        </el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.permission-model-card { padding: 18px 22px; }
.permission-model-heading,
.role-model-title,
.permission-list,
.permission-preview { display: flex; align-items: center; flex-wrap: wrap; gap: 8px; }
.permission-model-heading { justify-content: space-between; margin-bottom: 8px; }
.permission-model-heading h3 { margin: 4px 0 0; }
.role-model-title { min-width: 0; padding-right: 10px; }
.role-model-title code { color: var(--muted); font-size: 12px; }
.role-model-title > span:last-child { color: var(--muted); font-size: 13px; }
.permission-list { padding: 4px 8px 12px; }
.permission-preview { margin: -2px 0 16px; padding: 12px; border: 1px solid var(--line); border-radius: 10px; background: var(--soft); }
.permission-preview > span:first-child { width: 100%; color: var(--muted); font-size: 12px; }
</style>
