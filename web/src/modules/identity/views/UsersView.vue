<script setup lang="ts">
import UserRoleDialog from "../components/UserRoleDialog.vue"
import CustomExportDialog from "../../../components/CustomExportDialog.vue"
import { getDisplayLocale } from "../../../i18n"
import { Document, Download, EditPen, Key, Plus, Search, Upload } from "@element-plus/icons-vue"
import { useUsersPage } from '../composables/useUsersPage'
import RolePermissionsPanel from '../components/RolePermissionsPanel.vue'

const {
  t, users, roles, colleges, administrativeClasses, classOptionsLoading, loading, importing,
  dialogVisible, passwordDialogVisible, passwordUser, keyword, roleFilter,
  collegeFilter, enabledFilter, loginFilter, page, total, pageSize, passwordForm, form,
  isCreatingCounselor, scopeNames, permissionsFor, createPermissions, roleLabel, classOptionLabel,
  load, downloadTemplate, openExportDialog, exportRows, chooseImportFile,
  handleImport, openCreate, loadCreateClassOptions, changeCreateCollege, create, setStatus,
  openRoleEditor, openPasswordReset, resetPassword, rolePermissionsPanel,
} = useUsersPage()
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.identityAccess') }}</span>
        <h2>{{ t("dataQuality.modules.identity") }}</h2>
        <p>
          {{
            t(
              "usersBatch.viewRoleCapabilitiesEffectiveDataScopesAndHighRiskPermissionsAuthorizationIsEnforcedByTheServer",
            )
          }}
        </p>
      </div>
      <el-button type="primary" :icon="Plus" @click="openCreate">{{
        t("usersBatch.createAccount")
      }}</el-button>
    </section>

    <RolePermissionsPanel :state="rolePermissionsPanel" />

    <section class="data-card">
      <div class="table-toolbar">
        <el-input
          v-model="keyword"
          :prefix-icon="Search"
          clearable
          :placeholder="t('usersBatch.searchAccountNameEmployeeNumberOrRole')"
          @clear="load(true)"
          @keyup.enter="load(true)"
        />
        <el-select
          v-model="roleFilter"
          clearable
          :placeholder="t('calendar.allRoles')"
          @change="load(true)"
        >
          <el-option
            v-for="role in roles"
            :key="role.name"
            :label="role.name"
            :value="role.name"
          />
        </el-select>
        <el-select
          v-model="collegeFilter"
          clearable
          :placeholder="t('businessLabels.allColleges')"
          @change="load(true)"
        >
          <el-option
            v-for="college in colleges"
            :key="college.id"
            :label="college.name"
            :value="college.id"
          />
        </el-select>
        <el-select
          v-model="enabledFilter"
          clearable
          :placeholder="t('usersBatch.allAccountStatuses')"
          @change="load(true)"
        >
          <el-option :label="t('businessLabels.enabled')" :value="true" />
          <el-option :label="t('usersBatch.deactivate')" :value="false" />
        </el-select>
        <el-select
          v-model="loginFilter"
          clearable
          :placeholder="t('usersBatch.allLoginHistories')"
          @change="load(true)"
        >
          <el-option :label="t('usersBatch.signedInBefore')" :value="true" />
          <el-option :label="t('usersBatch.neverSignedIn')" :value="false" />
        </el-select>
        <el-button :icon="Search" @click="load(true)">{{
          t("businessLabels.search")
        }}</el-button>
        <el-button :icon="Document" @click="downloadTemplate">{{
          t("businessLabels.downloadTemplate")
        }}</el-button>
        <el-button
          :icon="Upload"
          :loading="importing"
          @click="chooseImportFile"
          >{{ t("courses.excelImport") }}</el-button
        >
        <el-button :icon="Download" @click="openExportDialog">{{
          t("businessLabels.exportAll")
        }}</el-button>
        <input
          ref="fileInput"
          class="visually-hidden"
          type="file"
          accept=".xlsx"
          @change="handleImport"
        />
        <span>{{ t("usersBatch.countAccounts", { count: total }) }}</span>
      </div>
      <el-table v-loading="loading" :data="users">
        <el-table-column
          prop="userName"
          :label="t('auth.login.username')"
          min-width="130"
        />
        <el-table-column
          prop="displayName"
          :label="t('businessLabels.name')"
          min-width="120"
        />
        <el-table-column
          prop="staffNumber"
          :label="t('usersBatch.employeeStudentNumber')"
          min-width="130"
        >
          <template #default="{ row }">{{ row.staffNumber || "—" }}</template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.role')" min-width="220">
          <template #default="{ row }">
            <el-tag
              v-for="role in row.roles"
              :key="role"
              class="role-tag"
              effect="plain"
              >{{ roleLabel(role) }}</el-tag
            >
          </template>
        </el-table-column>
        <el-table-column
          :label="t('usersBatch.assignedAdministrativeClasses')"
          min-width="230"
        >
          <template #default="{ row }">
            <template v-if="row.counselorClasses?.length">
              <el-tag
                v-for="item in row.counselorClasses.slice(0, 3)"
                :key="item.id"
                class="role-tag"
                effect="plain"
                type="success"
                >{{ item.name }}</el-tag
              >
              <span v-if="row.counselorClasses.length > 3" class="field-help">{{
                t("usersBatch.count", {
                  count: row.counselorClasses.length - 3,
                })
              }}</span>
            </template>
            <span v-else>—</span>
          </template>
        </el-table-column>
        <el-table-column :label="t('usersBatch.lastSignIn')" min-width="170">
          <template #default="{ row }">{{
            row.lastLoginAt
              ? new Date(row.lastLoginAt).toLocaleString(getDisplayLocale())
              : t("usersBatch.neverSignedIn2")
          }}</template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="90">
          <template #default="{ row }"
            ><span class="table-status" :class="{ off: !row.isEnabled }">{{
              row.isEnabled
                ? t("usersBatch.activate")
                : t("usersBatch.deactivate")
            }}</span></template
          >
        </el-table-column>
        <el-table-column
          :label="t('businessLabels.actions')"
          width="250"
          fixed="right"
        >
          <template #default="{ row }">
            <el-button
              link
              type="primary"
              :icon="EditPen"
              @click="openRoleEditor(row.id)"
            >
              {{ t("usersBatch.editRoles") }}
            </el-button>
            <el-button
              link
              type="primary"
              :icon="Key"
              @click="openPasswordReset(row)"
            >
              {{ t("usersBatch.resetPassword") }}
            </el-button>
            <el-button
              link
              :type="row.isEnabled ? 'danger' : 'primary'"
              @click="setStatus(row)"
            >
              {{
                row.isEnabled
                  ? t("usersBatch.deactivate")
                  : t("usersBatch.activate")
              }}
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

    <el-dialog
      v-model="dialogVisible"
      :title="t('usersBatch.createAccount')"
      width="540px"
    >
      <el-form label-position="top" class="entity-form">
        <div class="form-grid">
          <el-form-item :label="t('auth.account.username')" required
            ><el-input v-model="form.userName"
          /></el-form-item>
          <el-form-item :label="t('businessLabels.name')" required
            ><el-input v-model="form.displayName"
          /></el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item :label="t('usersBatch.initialPassword')" required
            ><el-input v-model="form.password" type="password" show-password
          /></el-form-item>
          <el-form-item :label="t('usersBatch.employeeStudentNumber')"
            ><el-input v-model="form.staffNumber"
          /></el-form-item>
        </div>
        <el-form-item :label="t('usersBatch.assignedCollege')">
          <el-select
            v-model="form.collegeId"
            clearable
            @change="changeCreateCollege"
          >
            <el-option
              v-for="item in colleges"
              :key="item.id"
              :label="item.name"
              :value="item.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('businessLabels.role')" required>
          <el-select v-model="form.roles" multiple>
            <el-option
              v-for="role in roles"
              :key="role.name"
              :label="`${role.name} · ${role.description}`"
              :value="role.name"
            />
          </el-select>
        </el-form-item>
        <div v-if="createPermissions.length" class="permission-preview">
          <span>{{ t("usersBatch.combinedPermissions") }}</span>
          <el-tag
            v-for="permission in createPermissions"
            :key="permission.code"
            :type="permission.sensitive ? 'danger' : 'info'"
            effect="plain"
            >{{ permission.name }}</el-tag
          >
        </div>
        <el-form-item
          v-if="isCreatingCounselor"
          :label="t('usersBatch.assignedAdministrativeClasses')"
        >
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
            :placeholder="t('usersBatch.searchByClassCodeNameOrMajor')"
          >
            <el-option
              v-for="item in administrativeClasses"
              :key="item.id"
              :disabled="Boolean(item.counselorUserId)"
              :label="classOptionLabel(item, Boolean(item.counselorName))"
              :value="item.id"
            />
          </el-select>
          <span class="field-help">{{
            t(
              "usersBatch.collegeIndicatesOrganizationalAffiliationCounselorDataAccessComesStrictlyFromTheAdministrativeClassesSelectedHere",
            )
          }}</span>
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="primary" @click="create">{{
          t("usersBatch.createAccount")
        }}</el-button>
      </template>
    </el-dialog>

    <el-dialog
      v-model="passwordDialogVisible"
      :title="t('usersBatch.resetPassword')"
      width="460px"
    >
      <div v-if="passwordUser" class="role-editor-summary">
        <strong>{{ passwordUser.displayName }}</strong>
        <span>{{ passwordUser.userName }}</span>
      </div>
      <el-alert
        :closable="false"
        type="warning"
        show-icon
        :title="
          t(
            'usersBatch.theOldPasswordStopsWorkingImmediatelyAfterSavingNotifyTheUserSecurely',
          )
        "
      />
      <el-form label-position="top" class="entity-form password-reset-form">
        <el-form-item :label="t('usersBatch.newPassword')" required>
          <el-input
            v-model="passwordForm.newPassword"
            type="password"
            show-password
          />
        </el-form-item>
        <el-form-item :label="t('usersBatch.confirmNewPassword')" required>
          <el-input
            v-model="passwordForm.confirmPassword"
            type="password"
            show-password
            @keyup.enter="resetPassword"
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="passwordDialogVisible = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="primary" @click="resetPassword">{{
          t("usersBatch.confirmReset")
        }}</el-button>
      </template>
    </el-dialog>

    <UserRoleDialog
      ref="roleEditor"
      :roles="roles"
      :colleges="colleges"
      :scope-names="scopeNames"
      :class-option-label="classOptionLabel"
      :permissions-for="permissionsFor"
      @saved="load()"
    />
  </div>
  <CustomExportDialog ref="exportDialog" @export="exportRows" />
</template>
<style scoped>
.permission-preview {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
  margin: -2px 0 16px;
  padding: 12px;
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
  background: var(--soft);
}
.permission-preview > span:first-child {
  width: 100%;
  color: var(--muted);
  font-size: 12px;
}
</style>
