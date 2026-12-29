<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { computed, ref } from "vue";
import { ElMessage, ElMessageBox } from "element-plus";
import { fetchClassOptions, type AdministrativeClassOption, type DataScope, type Role, type UserRow } from "../userRoles";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();

const props = defineProps<{
  roles: Role[];
  colleges: { id: string; name: string }[];
  scopeNames: Record<DataScope, string>;
  classOptionLabel: (item: AdministrativeClassOption, assigned: boolean) => string;
  permissionsFor: (names: string[]) => Role["permissions"];
}>();
const emit = defineEmits<{ saved: [] }>();
const ready = ref(false);
const saving = ref(false);
let request = 0;
const administrativeClasses = ref<AdministrativeClassOption[]>([]);
const selectedCounselorClasses = ref<AdministrativeClassOption[]>([]);
const classOptionsLoading = ref(false);
const roleDialogVisible = ref(false);
const editingUser = ref<UserRow | null>(null);
const editingRoles = ref<string[]>([]);
const editingStaffNumber = ref("");
const editingCollegeId = ref<string>();
const editingCounselorClassIds = ref<string[]>([]);
const isEditingCounselor = computed(() =>
  editingRoles.value.includes("Counselor"),
);
const scopePriority: Record<DataScope, number> = {
  Self: 0,
  Class: 1,
  College: 2,
  All: 3,
};
const editingScope = computed(() => {
  const values = props.roles
    .filter((role) => editingRoles.value.includes(role.name))
    .map((role) => role.dataScope);
  const effective = values.reduce<DataScope>(
    (current, value) =>
      scopePriority[value] > scopePriority[current] ? value : current,
    "Self",
  );
  return props.scopeNames[effective];
});
const editingPermissions = computed(() => props.permissionsFor(editingRoles.value));

const editingHasPrivilegedRole = computed(() =>
  props.roles.some(role => role.privileged && editingRoles.value.includes(role.name)),
);

function mergeOptions(options: AdministrativeClassOption[]) {
  const assigned = new Set(selectedCounselorClasses.value.map(item => item.id));
  administrativeClasses.value = [
    ...selectedCounselorClasses.value,
    ...options.filter(item => !assigned.has(item.id)),
  ];
}

async function loadEditClassOptions(keyword = "") {
  const current = ++request;
  classOptionsLoading.value = true;
  try {
    const options = await fetchClassOptions(editingCollegeId.value, keyword);
    if (current === request) mergeOptions(options);
  } catch (error) {
    if (current === request) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (current === request) classOptionsLoading.value = false;
  }
}

function changeEditCollege() {
  editingCounselorClassIds.value = [];
  selectedCounselorClasses.value = [];
  administrativeClasses.value = [];
  void loadEditClassOptions();
}

async function openRoleEditor(row: UserRow) {
  if (saving.value) return;
  const current = ++request;
  ready.value = false;
  classOptionsLoading.value = false;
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
    if (current !== request) return;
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
    mergeOptions(options);
    ready.value = true;
  } catch (error) {
    if (current === request) ElMessage.error(apiErrorMessage(error));
  }
}

async function saveRoles() {
  if (!editingUser.value || !ready.value || saving.value || !editingRoles.value.length) return;
  saving.value = true;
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
    emit("saved");
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ open: openRoleEditor });
</script>

<template>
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
    <el-form :disabled="!ready || saving" label-position="top" class="entity-form">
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
        :loading="saving"
        :disabled="!ready || !editingRoles.length"
        @click="saveRoles"
      >
        {{ t("usersBatch.saveRoles") }}
      </el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.permission-preview {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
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
