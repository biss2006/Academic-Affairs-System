import UserRoleDialog from "../components/UserRoleDialog.vue"
import CustomExportDialog from "../../../components/CustomExportDialog.vue"
import { useI18n } from "vue-i18n"
import { computed, onMounted, reactive, ref, useTemplateRef } from "vue"
import { ElMessage, ElMessageBox } from "element-plus"
import http, { apiErrorMessage } from "../../../api/http"
import { downloadApiFile, importExcel } from "../../../api/excel"
import type { UserRow, Role, AdministrativeClassOption, DataScope } from "../userRoles"
import { fetchClassOptions } from "../userRoles"

export function useUsersPage() {
  const { t, te } = useI18n();

  const users = ref<UserRow[]>([]);
  const roles = ref<Role[]>([]);
  const colleges = ref<any[]>([]);
  const administrativeClasses = ref<AdministrativeClassOption[]>([]);
  const classOptionsLoading = ref(false);
  const loading = ref(false);
  const importing = ref(false);
  const fileInput = useTemplateRef<HTMLInputElement>("fileInput");
  const dialogVisible = ref(false);
  const roleEditor = useTemplateRef<InstanceType<typeof UserRoleDialog>>("roleEditor");
  const passwordDialogVisible = ref(false);
  const passwordUser = ref<UserRow | null>(null);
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
  const scopeNames = computed<Record<DataScope, string>>(() => ({
    Self: t("usersBatch.ownData"),
    Class: t("usersBatch.assignedClasses"),
    College: t("usersBatch.assignedCollege"),
    All: t("usersBatch.universityWideData"),
  }));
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
  const createHasPrivilegedRole = computed(() =>
    form.roles.some((name) => roleByName.value.get(name)?.privileged),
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

  const exportDialog = useTemplateRef<InstanceType<typeof CustomExportDialog>>("exportDialog");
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

  let classRequest = 0;
  function openCreate() {
    classRequest++;
    administrativeClasses.value = [];
    classOptionsLoading.value = false;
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

  async function loadCreateClassOptions(keyword = "") {
    const current = ++classRequest;
    classOptionsLoading.value = true;
    try {
      const options = await fetchClassOptions(form.collegeId, keyword);
      if (current === classRequest) administrativeClasses.value = options;
    } catch (error) {
      if (current === classRequest) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (current === classRequest) classOptionsLoading.value = false;
    }
  }

  function changeCreateCollege() {
    form.counselorClassIds = [];
    administrativeClasses.value = [];
    void loadCreateClassOptions();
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

  function openRoleEditor(id: string) {
    const user = users.value.find(item => item.id === id);
    if (user) void roleEditor.value?.open(user);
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

  const rolePermissionsPanel = { t, roles, scopeNames, roleLabel }

  return {
    t, users, roles, colleges, administrativeClasses, classOptionsLoading, loading, importing,
    dialogVisible, passwordDialogVisible, passwordUser, keyword, roleFilter,
    collegeFilter, enabledFilter, loginFilter, page, total, pageSize, passwordForm, form,
    isCreatingCounselor, scopeNames, permissionsFor, createPermissions, roleLabel, classOptionLabel,
    load, downloadTemplate, openExportDialog, exportRows, chooseImportFile,
    handleImport, openCreate, loadCreateClassOptions, changeCreateCollege, create, setStatus,
    openRoleEditor, openPasswordReset, resetPassword, rolePermissionsPanel,
  }
}
