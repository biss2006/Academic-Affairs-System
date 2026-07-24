<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { Plus, Search } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../api/http'

interface UserRow {
  id: string; userName: string; displayName: string; staffNumber?: string
  roles: string[]; isEnabled: boolean; lastLoginAt?: string
}
interface Role { name: string; description: string }

const users = ref<UserRow[]>([])
const roles = ref<Role[]>([])
const colleges = ref<any[]>([])
const loading = ref(false)
const dialogVisible = ref(false)
const keyword = ref('')
const form = reactive({
  userName: '', displayName: '', password: '', staffNumber: '',
  collegeId: undefined as string | undefined, roles: [] as string[],
})

async function load() {
  loading.value = true
  try {
    const [userRes, roleRes, collegeRes] = await Promise.all([
      http.get('/users'), http.get('/users/roles'), http.get('/base-data/colleges'),
    ])
    users.value = userRes.data
    roles.value = roleRes.data
    colleges.value = collegeRes.data
  } finally {
    loading.value = false
  }
}

function openCreate() {
  Object.assign(form, {
    userName: '', displayName: '', password: '', staffNumber: '',
    collegeId: undefined, roles: [],
  })
  dialogVisible.value = true
}

async function create() {
  try {
    await http.post('/users', form)
    ElMessage.success('账号已创建')
    dialogVisible.value = false
    await load()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

async function setStatus(row: any) {
  try {
    await http.put(`/users/${row.id}/status`, { isEnabled: !row.isEnabled })
    ElMessage.success(row.isEnabled ? '账号已停用' : '账号已启用')
    await load()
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
        <h2>用户与权限</h2>
        <p>账号决定谁能进入系统，角色与学院范围决定能看到哪些数据。</p>
      </div>
      <el-button type="primary" :icon="Plus" @click="openCreate">创建账号</el-button>
    </section>

    <section class="data-card">
      <div class="table-toolbar">
        <el-input v-model="keyword" :prefix-icon="Search" clearable placeholder="搜索账号、姓名或工号" />
        <span>共 {{ users.length }} 个账号</span>
      </div>
      <el-table
        v-loading="loading"
        :data="users.filter((x) => !keyword || `${x.userName}${x.displayName}${x.staffNumber}`.includes(keyword))"
      >
        <el-table-column prop="userName" label="账号" min-width="130" />
        <el-table-column prop="displayName" label="姓名" min-width="120" />
        <el-table-column prop="staffNumber" label="工号/学号" min-width="130">
          <template #default="{ row }">{{ row.staffNumber || '—' }}</template>
        </el-table-column>
        <el-table-column label="角色" min-width="220">
          <template #default="{ row }">
            <el-tag v-for="role in row.roles" :key="role" class="role-tag" effect="plain">{{ role }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="最后登录" min-width="170">
          <template #default="{ row }">{{ row.lastLoginAt ? new Date(row.lastLoginAt).toLocaleString() : '尚未登录' }}</template>
        </el-table-column>
        <el-table-column label="状态" width="90">
          <template #default="{ row }"><span class="table-status" :class="{ off: !row.isEnabled }">{{ row.isEnabled ? '启用' : '停用' }}</span></template>
        </el-table-column>
        <el-table-column label="操作" width="100">
          <template #default="{ row }">
            <el-button link :type="row.isEnabled ? 'danger' : 'primary'" @click="setStatus(row)">
              {{ row.isEnabled ? '停用' : '启用' }}
            </el-button>
          </template>
        </el-table-column>
      </el-table>
    </section>

    <el-dialog v-model="dialogVisible" title="创建账号" width="540px">
      <el-form label-position="top" class="entity-form">
        <div class="form-grid">
          <el-form-item label="登录账号" required><el-input v-model="form.userName" /></el-form-item>
          <el-form-item label="姓名" required><el-input v-model="form.displayName" /></el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="初始密码" required><el-input v-model="form.password" type="password" show-password /></el-form-item>
          <el-form-item label="工号/学号"><el-input v-model="form.staffNumber" /></el-form-item>
        </div>
        <el-form-item label="所属学院">
          <el-select v-model="form.collegeId" clearable>
            <el-option v-for="item in colleges" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <el-form-item label="角色" required>
          <el-select v-model="form.roles" multiple>
            <el-option v-for="role in roles" :key="role.name" :label="`${role.name} · ${role.description}`" :value="role.name" />
          </el-select>
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" @click="create">创建账号</el-button>
      </template>
    </el-dialog>
  </div>
</template>
