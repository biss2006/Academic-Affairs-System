<script setup lang="ts">
import type { useUsersPage } from '../composables/useUsersPage'

const { state } = defineProps<{ state: ReturnType<typeof useUsersPage>['rolePermissionsPanel'] }>()
const { t, roles, scopeNames, roleLabel } = state
</script>

<template>
  <section class="data-card permission-model-card">
    <div class="permission-model-heading">
      <div>
        <span class="section-kicker">{{ t('displayLabels.roleCapabilityMap') }}</span>
        <h3>{{ t("usersBatch.roleAndPermissionModel") }}</h3>
      </div>
      <el-tag effect="plain">{{
        t(
          "usersBatch.permissionsAreCombinedAcrossRolesTheBroadestDataScopeApplies",
        )
      }}</el-tag>
    </div>
    <el-collapse>
      <el-collapse-item
        v-for="role in roles"
        :key="role.name"
        :name="role.name"
      >
        <template #title>
          <div class="role-model-title">
            <strong>{{ roleLabel(role.name) }}</strong>
            <code>{{ role.name }}</code>
            <el-tag size="small" effect="plain">{{
              scopeNames[role.dataScope]
            }}</el-tag>
            <el-tag v-if="role.privileged" size="small" type="danger">{{
              t("usersBatch.highRisk")
            }}</el-tag>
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
            <el-tag
              :type="permission.sensitive ? 'danger' : 'info'"
              effect="plain"
            >
              {{ permission.name }}
            </el-tag>
          </el-tooltip>
        </div>
      </el-collapse-item>
    </el-collapse>
  </section>
</template>
<style scoped>
.permission-model-card {
  padding: 18px 22px;
}
.permission-model-heading,
.role-model-title,
.permission-list {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
}
.permission-model-heading {
  justify-content: space-between;
  margin-bottom: 8px;
}
.permission-model-heading h3 {
  margin: 4px 0 0;
}
.role-model-title {
  min-width: 0;
  padding-right: 10px;
}
.role-model-title code {
  color: var(--muted);
  font-size: 12px;
}
.role-model-title > span:last-child {
  color: var(--muted);
  font-size: 13px;
}
.permission-list {
  padding: 4px 8px 12px;
}
</style>
