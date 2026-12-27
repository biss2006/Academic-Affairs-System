<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'

interface Teacher {
  id: string
  name: string
  teacherNumber: string
}

const { t } = useI18n()
const emit = defineEmits<{ activated: [] }>()
const activationDialog = ref(false)
const activationLoading = ref(false)
const activatingTeacher = ref<Teacher | null>(null)
const activationForm = reactive({
  password: '',
  confirmPassword: '',
})

function clearCredentials() {
  activationForm.password = ''
  activationForm.confirmPassword = ''
}

function open(teacher: Teacher) {
  if (activationLoading.value) return
  clearCredentials()
  activatingTeacher.value = teacher
  activationDialog.value = true
}

function close() {
  clearCredentials()
  activatingTeacher.value = null
}

async function activateTeacherAccount() {
  if (!activatingTeacher.value || activationLoading.value) return
  if (!activationForm.password) {
    ElMessage.warning(t('personnel.setPassword'))
    return
  }
  if (activationForm.password.length < 8 ||
      !/[a-z]/.test(activationForm.password) ||
      !/[A-Z]/.test(activationForm.password) ||
      !/\d/.test(activationForm.password) ||
      !/[^A-Za-z0-9]/.test(activationForm.password)) {
    ElMessage.warning(t('personnel.passwordInvalid'))
    return
  }
  if (activationForm.password !== activationForm.confirmPassword) {
    ElMessage.warning(t('auth.activation.mismatch'))
    return
  }

  activationLoading.value = true
  try {
    const { data } = await http.post(
      `/personnel/teachers/${activatingTeacher.value.id}/activate-account`,
      { password: activationForm.password },
    )
    activationDialog.value = false
    ElMessage.success(t('personnel.accountActivated', { name: data.userName }))
    emit('activated')
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    activationLoading.value = false
  }
}

defineExpose({ open })
</script>

<template>
  <el-dialog
    v-model="activationDialog"
    :title="t('personnel.activationTitle')"
    width="520px"
    @closed="close"
  >
    <el-alert
      :title="t('personnel.activationHint')"
      type="info"
      :closable="false"
      show-icon
    />
    <el-form v-if="activatingTeacher" label-position="top" class="entity-form activation-account-form">
      <div class="form-grid">
        <el-form-item :label="t('businessLabels.teacher')">
          <el-input :model-value="activatingTeacher.name" disabled />
        </el-form-item>
        <el-form-item :label="t('auth.account.username')">
          <el-input :model-value="activatingTeacher.teacherNumber" disabled />
        </el-form-item>
      </div>
      <el-form-item :label="t('personnel.initialPassword')" required>
        <el-input
          v-model="activationForm.password"
          type="password"
          show-password
          autocomplete="new-password"
          :placeholder="t('personnel.passwordHint')"
        />
      </el-form-item>
      <el-form-item :label="t('personnel.confirmPassword')" required>
        <el-input
          v-model="activationForm.confirmPassword"
          type="password"
          show-password
          autocomplete="new-password"
          @keyup.enter="activateTeacherAccount"
        />
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="activationDialog = false">{{ t('businessLabels.cancel') }}</el-button>
      <el-button
        type="primary"
        :loading="activationLoading"
        @click="activateTeacherAccount"
      >
        {{ t('personnel.confirmActivate') }}
      </el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.activation-account-form {
  margin-top: 20px;
}
</style>
