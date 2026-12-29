<script setup lang="ts">
import CustomExportDialog from "../../../components/CustomExportDialog.vue";
import { useI18n } from "vue-i18n";
import { getDisplayLocale } from "../../../i18n";
const { t, te } = useI18n();
import { computed, onMounted, reactive, ref } from "vue";
import {
  Document,
  Download,
  EditPen,
  Key,
  Plus,
  Search,
  Upload,
} from "@element-plus/icons-vue";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { downloadApiFile, importExcel } from "../../../api/excel";

interface UserRow {
  id: string;
  userName: string;
  displayName: string;
  staffNumber?: string;
  collegeId?: string;
  roles: string[];
  isEnabled: boolean;
  lastLoginAt?: string;
  counselorClasses: Array<{
    id: string;
    code: string;
    name: string;
    grade: number;
  }>;
}
type DataScope = "Self" | "Class" | "College" | "All";
interface Permission {
  code: string;
  name: string;
  category: string;
  description: string;
  sensitive: boolean;
}
interface Role {
  name: string;
  displayName: string;
  description: string;
  dataScope: DataScope;
  privileged: boolean;
  permissions: Permission[];
}
interface AdministrativeClassOption {
  id: string;
  code: string;
  name: string;
  grade: number;
  majorName: string;
  collegeId?: string;
  collegeName: string;
  counselorUserId?: string;
  counselorName?: string;
}

const users = ref<UserRow[]>([]);
const roles = ref<Role[]>([]);
const colleges = ref<any[]>([]);
const administrativeClasses = ref<AdministrativeClassOption[]>([]);
const selectedCounselorClasses = ref<AdministrativeClassOption[]>([]);
const classOptionsLoading = ref(false);
const loading = ref(false);
const importing = ref(false);
const fileInput = ref<HTMLInputElement>();
const dialogVisible = ref(false);
const roleDialogVisible = ref(false);
const passwordDialogVisible = ref(false);
const editingUser = ref<UserRow | null>(null);
const passwordUser = ref<UserRow | null>(null);
const editingRoles = ref<string[]>([]);
const editingStaffNumber = ref("");
const editingCollegeId = ref<string>();
const editingCounselorClassIds = ref<string[]>([]);
const keyword = ref("");
const roleFilter = ref<string>();
const collegeFilter = ref<string>();
const enabledFilter = ref<boolean>();
const loginFilter = ref<boolean>();
const page = ref(1);
const total = ref(0);
const pageSize = 20;
const passwordForm = reactive({ newPassword: "", confirmPassword: "" });
const form = reactive({
  userName: "",
  displayName: "",
  password: "",
  staffNumber: "",
  collegeId: undefined as string | undefined,
  roles: [] as string[],
  counselorClassIds: [] as string[],
});
const isCreatingCounselor = computed(() => form.roles.includes("Counselor"));
const isEditingCounselor = computed(() =>
  editingRoles.value.includes("Counselor"),
);
const scopePriority: Record<DataScope, number> = {
  Self: 0,
  Class: 1,
  College: 2,
  All: 3,
};
const scopeNames = computed<Record<DataScope, string>>(() => ({
  Self: t("usersBatch.ownData"),
  Class: t("usersBatch.assignedClasses"),
  College: t("usersBatch.assignedCollege"),
  All: t("usersBatch.universityWideData"),
}));
const editingScope = computed(() => {
  const values = roles.value
    .filter((role) => editingRoles.value.includes(role.name))
    .map((role) => role.dataScope);
  const effective = values.reduce<DataScope>(
    (current, value) =>
      scopePriority[value] > scopePriority[current] ? value : current,
    "Self",
  );
  return scopeNames.value[effective];
});
const roleByName = computed(
  () => new Map(roles.value.map((role) => [role.name, role])),
);
const permissionsFor = (roleNames: string[]) =>
  Array.from(
    new Map(
      roleNames
        .flatMap((name) => roleByName.value.get(name)?.permissions ?? [])
        .map((permission) => [permission.code, permission]),
    ).values(),
  );
const createPermissions = computed(() => permissionsFor(form.roles));
const editingPermissions = computed(() => permissionsFor(editingRoles.value));
const createHasPrivilegedRole = computed(() =>
  form.roles.some((name) => roleByName.value.get(name)?.privileged),
);
const editingHasPrivilegedRole = computed(() =>
  editingRoles.value.some((name) => roleByName.value.get(name)?.privileged),
);
const roleLabel = (name: string) =>
  te(`calendar.roles.${name}`)
    ? t(`calendar.roles.${name}`)
    : (roleByName.value.get(name)?.displayName ?? name);
function classOptionLabel(item: AdministrativeClassOption, assigned: boolean) {
  return t("usersBatch.enrolledGradeNameMajorAssignment", {
    grade: item.grade,
    name: item.name,
    major: item.majorName,
    assignment: assigned
      ? t("usersBatch.assignedToName", { name: item.counselorName })
      : "",
  });
}

async function load(resetPage = false) {
  if (resetPage) page.value = 1;
  loading.value = true;
  try {
    const [userRes, roleRes, collegeRes] = await Promise.all([
      http.get("/users", {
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
      http.get("/users/roles"),
      http.get("/base-data/colleges"),
    ]);
    users.value = userRes.data.items;
    total.value = userRes.data.total;
    roles.value = roleRes.data;
    colleges.value = collegeRes.data;
    if (users.value.length === 0 && page.value > 1) {
      page.value--;
      await load();
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    loading.value = false;
  }
}

async function downloadTemplate() {
  try {
    await downloadApiFile(
      "/users/template",
      t("usersBatch.usersAndPermissionsImportTemplateXlsx"),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

const exportDialog = ref<InstanceType<typeof CustomExportDialog>>();
async function openExportDialog() {
  try {
    const { data } = await http.get<string[]>("/users/export-columns");
    exportDialog.value?.open(data, t("usersBatch.usersAndPermissionsXlsx"));
  } catch (error) { ElMessage.error(apiErrorMessage(error)); }
}
async function exportRows(columns: number[], filename: string, format: string) {
  try {
    await downloadApiFile(
      "/users/export",
      t("usersBatch.usersAndPermissionsXlsx"),
      {
        params: {
          keyword: keyword.value.trim() || undefined,
          roleName: roleFilter.value,
          collegeId: collegeFilter.value,
          isEnabled: enabledFilter.value,
          hasLoggedIn: loginFilter.value,
          columns: columns.join(","), format,
        },
      },
      filename,
    );
    ElMessage.success(t("usersBatch.usersAndPermissionsExported"));
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function chooseImportFile() {
  fileInput.value?.click();
}

async function handleImport(event: Event) {
  const input = event.target as HTMLInputElement;
  const file = input.files?.[0];
  input.value = "";
  if (!file) return;
  importing.value = true;
  try {
    const preview = (await importExcel("/users/import", file, true)).data;
    const confirmed = await ElMessageBox.confirm(
      t(
        "usersBatch.previewPassedCreatedNewAndUpdatedUpdatedAccountsTotalTotalImportNow",
        {
          created: preview.created,
          updated: preview.updated,
          total: preview.total,
        },
      ),
      t("usersBatch.confirmAccountImport"),
      {
        type: "warning",
        confirmButtonText: t("usersBatch.import"),
        cancelButtonText: t("businessLabels.cancel"),
      },
    )
      .then(() => true)
      .catch(() => false);
    if (!confirmed) return;
    const { data } = await importExcel("/users/import", file);
    ElMessage.success(
      t("usersBatch.importCompleteCreatedAddedUpdatedUpdated", {
        created: data.created,
        updated: data.updated,
      }),
    );
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    importing.value = false;
  }
}

function openCreate() {
  Object.assign(form, {
    userName: "",
    displayName: "",
    password: "",
    staffNumber: "",
    collegeId: undefined,
    roles: [],
    counselorClassIds: [],
  });
  dialogVisible.value = true;
}

async function fetchClassOptions(collegeId: string | undefined, keyword = "") {
  if (!collegeId) return [];
  const response = await http.get("/users/counselor-class-options", {
    params: {
      collegeId,
      keyword: keyword.trim() || undefined,
      page: 1,
      pageSize: 100,
    },
  });
  return response.data.items as AdministrativeClassOption[];
}

async function loadCreateClassOptions(keyword = "") {
  classOptionsLoading.value = true;
  try {
    administrativeClasses.value = await fetchClassOptions(
      form.collegeId,
      keyword,
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    classOptionsLoading.value = false;
  }
}

async function loadEditClassOptions(keyword = "") {
  classOptionsLoading.value = true;
  try {
    const options = await fetchClassOptions(editingCollegeId.value, keyword);
    administrativeClasses.value = [
      ...selectedCounselorClasses.value,
      ...options.filter(
        (item) =>
          !selectedCounselorClasses.value.some(
            (selected) => selected.id === item.id,
          ),
      ),
    ];
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    classOptionsLoading.value = false;
  }
}

function changeCreateCollege() {
  form.counselorClassIds = [];
  administrativeClasses.value = [];
  void loadCreateClassOptions();
}

function changeEditCollege() {
  editingCounselorClassIds.value = [];
  selectedCounselorClasses.value = [];
  administrativeClasses.value = [];
  void loadEditClassOptions();
}

async function create() {
  try {
    if (createHasPrivilegedRole.value) {
      const confirmed = await ElMessageBox.confirm(
        t(
          "usersBatch.aPrivilegedAccountForNameWillBeCreatedConfirmThePersonAndResponsibilities",
          { name: form.displayName || form.userName },
        ),
        t("usersBatch.confirmPrivilegedAccountCreation"),
        {
          type: "warning",
          confirmButtonText: t("usersBatch.confirmCreation"),
          cancelButtonText: t("businessLabels.cancel"),
        },
      )
        .then(() => true)
        .catch(() => false);
      if (!confirmed) return;
    }
    await http.post("/users", form);
    ElMessage.success(t("usersBatch.accountCreated"));
    dialogVisible.value = false;
    administrativeClasses.value = [];
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function setStatus(row: any) {
  try {
    if (row.isEnabled) {
      const confirmed = await ElMessageBox.confirm(
        t(
          "usersBatch.deactivatingNameInvalidatesTheirAccessTokensAndSessions",
          { name: row.displayName },
        ),
        t("usersBatch.confirmAccountDeactivation"),
        {
          type: "warning",
          confirmButtonText: t("usersBatch.confirmDeactivation"),
          cancelButtonText: t("businessLabels.cancel"),
        },
      )
        .then(() => true)
        .catch(() => false);
      if (!confirmed) return;
    }
    await http.put(`/users/${row.id}/status`, { isEnabled: !row.isEnabled });
    ElMessage.success(
      row.isEnabled
        ? t("usersBatch.accountDeactivated")
        : t("usersBatch.accountActivated"),
    );
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function openRoleEditor(row: any) {
  editingUser.value = row;
  editingRoles.value = [...row.roles];
  editingStaffNumber.value = row.staffNumber ?? "";
  editingCollegeId.value = row.collegeId;
  editingCounselorClassIds.value = [];
  selectedCounselorClasses.value = [];
  administrativeClasses.value = [];
  roleDialogVisible.value = true;
  try {
    const [assignments, options] = await Promise.all([
      http.get(`/users/${row.id}/counselor-classes`),
      fetchClassOptions(row.collegeId),
    ]);
    selectedCounselorClasses.value = assignments.data.map(
      (item: AdministrativeClassOption) => ({
        ...item,
        counselorUserId: row.id,
        counselorName: row.displayName,
      }),
    );
    editingCounselorClassIds.value = selectedCounselorClasses.value.map(
      (item) => item.id,
    );
    administrativeClasses.value = [
      ...selectedCounselorClasses.value,
      ...options.filter(
        (item) =>
          !selectedCounselorClasses.value.some(
            (selected) => selected.id === item.id,
          ),
      ),
    ];
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function saveRoles() {
  if (!editingUser.value) return;
  try {
    if (editingHasPrivilegedRole.value) {
      const confirmed = await ElMessageBox.confirm(
        t(
          "usersBatch.highRiskPlatformPermissionsWillBeGrantedToNameConfirmThePersonAndResponsibilities",
          { name: editingUser.value.displayName },
        ),
        t("usersBatch.confirmPrivilegedRole"),
        {
          type: "warning",
          confirmButtonText: t("usersBatch.confirmAuthorization"),
          cancelButtonText: t("businessLabels.cancel"),
        },
      )
        .then(() => true)
        .catch(() => false);
      if (!confirmed) return;
    }
    await http.put(`/users/${editingUser.value.id}/roles`, {
      staffNumber: editingStaffNumber.value,
      collegeId: editingCollegeId.value,
      roles: editingRoles.value,
      counselorClassIds: isEditingCounselor.value
        ? editingCounselorClassIds.value
        : [],
    });
    ElMessage.success(t("usersBatch.rolesAndDataScopeUpdated"));
    roleDialogVisible.value = false;
    administrativeClasses.value = [];
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function openPasswordReset(row: any) {
  passwordUser.value = row;
  Object.assign(passwordForm, { newPassword: "", confirmPassword: "" });
  passwordDialogVisible.value = true;
}

async function resetPassword() {
  if (!passwordUser.value) return;
  if (passwordForm.newPassword.length < 8) {
    ElMessage.warning(t("usersBatch.theNewPasswordMustHaveAtLeast8Characters"));
    return;
  }
  if (passwordForm.newPassword !== passwordForm.confirmPassword) {
    ElMessage.warning(t("auth.activation.mismatch"));
    return;
  }
  try {
    await http.put(`/users/${passwordUser.value.id}/password`, {
      newPassword: passwordForm.newPassword,
    });
    ElMessage.success(
      t("usersBatch.passwordResetForName", {
        name: passwordUser.value.displayName,
      }),
    );
    passwordDialogVisible.value = false;
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

onMounted(load);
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
              @click="openRoleEditor(row)"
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

    <el-dialog
      v-model="roleDialogVisible"
      :title="t('usersBatch.editRolesAndDataScope')"
      width="540px"
    >
      <div v-if="editingUser" class="role-editor-summary">
        <strong>{{ editingUser.displayName }}</strong>
        <span
          >{{ editingUser.userName }} ·
          {{
            editingUser.staffNumber ||
            t("usersBatch.noEmployeeOrStudentNumberLinked")
          }}</span
        >
      </div>
      <el-form label-position="top" class="entity-form">
        <div class="form-grid">
          <el-form-item :label="t('usersBatch.employeeStudentNumber')">
            <el-input v-model="editingStaffNumber" />
          </el-form-item>
          <el-form-item :label="t('usersBatch.assignedCollege')">
            <el-select
              v-model="editingCollegeId"
              clearable
              @change="changeEditCollege"
            >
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
          <span>{{ t("usersBatch.combinedPermissions") }}</span>
          <el-tag
            v-for="permission in editingPermissions"
            :key="permission.code"
            :type="permission.sensitive ? 'danger' : 'info'"
            effect="plain"
            >{{ permission.name }}</el-tag
          >
        </div>
        <el-form-item
          v-if="isEditingCounselor"
          :label="t('usersBatch.assignedAdministrativeClasses')"
        >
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
            :placeholder="t('usersBatch.searchByClassCodeNameOrMajor')"
          >
            <el-option
              v-for="item in administrativeClasses"
              :key="item.id"
              :disabled="
                Boolean(
                  item.counselorUserId &&
                  item.counselorUserId !== editingUser?.id,
                )
              "
              :label="
                classOptionLabel(
                  item,
                  Boolean(
                    item.counselorName &&
                    item.counselorUserId !== editingUser?.id,
                  ),
                )
              "
              :value="item.id"
            />
          </el-select>
          <span class="field-help">{{
            t(
              "usersBatch.deselectingAClassRemovesItsAssignmentTransferAClassAssignedToAnotherCounselorInAdministrativeClassManagementFirst",
            )
          }}</span>
        </el-form-item>
        <el-alert
          :closable="false"
          type="info"
          show-icon
          :title="
            t('usersBatch.effectiveScopeAfterSavingScope', {
              scope: editingScope,
            })
          "
          :description="
            t(
              'usersBatch.collegeIndicatesOrganizationalAffiliationCounselorAccessFollowsAssignedClassesRemovingTheCounselorRoleAlsoRemovesAllClassAssignments',
            )
          "
        />
      </el-form>
      <template #footer>
        <el-button @click="roleDialogVisible = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button
          type="primary"
          :disabled="!editingRoles.length"
          @click="saveRoles"
        >
          {{ t("usersBatch.saveRoles") }}
        </el-button>
      </template>
    </el-dialog>
  </div>
  <CustomExportDialog ref="exportDialog" @export="exportRows" />
</template>

<style scoped>
.permission-model-card {
  padding: 18px 22px;
}
.permission-model-heading,
.role-model-title,
.permission-list,
.permission-preview {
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
.permission-preview {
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
