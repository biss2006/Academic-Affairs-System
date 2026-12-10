<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../api/http'

type Mode = 'KkFileView' | 'Wopi' | 'CustomUrl'
const { t } = useI18n()
const form = reactive({ enabled: false, mode: 'KkFileView' as Mode, endpoint: '', publicBaseUrl: '' })
const loading = ref(true)
const saving = ref(false)
const loadError = ref('')
const endpoints: Record<Mode, string> = { KkFileView: '', Wopi: '', CustomUrl: '' }
let previousMode: Mode = 'KkFileView'

async function load() {
  loading.value = true
  loadError.value = ''
  try {
    Object.assign(form, (await http.get('/file-preview/settings')).data)
    previousMode = form.mode
    endpoints[form.mode] = form.endpoint
  } catch (error) {
    loadError.value = apiErrorMessage(error)
  } finally {
    loading.value = false
  }
}

function changeMode() {
  endpoints[previousMode] = form.endpoint
  form.endpoint = endpoints[form.mode]
  previousMode = form.mode
}

async function save() {
  saving.value = true
  try {
    await http.put('/file-preview/settings', form)
    ElMessage.success(t('filePreview.saved'))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}

onMounted(load)
</script>

<template>
  <el-form v-loading="loading" class="settings-form surface-card" label-position="top" @submit.prevent="save">
    <h2>{{ t('filePreview.settings') }}</h2>
    <p>{{ t('filePreview.description') }}</p>
    <el-alert v-if="loadError" :title="loadError" type="error" :closable="false">
      <el-button link @click="load">{{ t('common.reload') }}</el-button>
    </el-alert>
    <template v-else>
      <el-form-item :label="t('filePreview.enabled')"><el-switch v-model="form.enabled" /></el-form-item>
      <el-form-item :label="t('filePreview.provider')">
        <el-select v-model="form.mode" @change="changeMode">
          <el-option :label="t('displayLabels.kkfileview')" value="KkFileView" />
          <el-option :label="t('filePreview.wopi')" value="Wopi" />
          <el-option :label="t('filePreview.custom')" value="CustomUrl" />
        </el-select>
      </el-form-item>
      <el-form-item :label="t('filePreview.endpoint')">
        <el-input v-model="form.endpoint" maxlength="2048" />
        <small>{{ t(`filePreview.hint.${form.mode}`) }}</small>
      </el-form-item>
      <el-form-item :label="t('filePreview.baseUrl')">
        <el-input v-model="form.publicBaseUrl" maxlength="512" :placeholder="t('displayLabels.httpsPlaceholder')" />
        <small>{{ t('filePreview.baseUrlHint') }}</small>
      </el-form-item>
      <el-button type="primary" native-type="submit" :loading="saving">{{ t('filePreview.save') }}</el-button>
    </template>
  </el-form>
</template>

<style scoped>
.settings-form { padding: 20px; }
.settings-form h2 { margin-top: 0; font-size: 18px; }
.settings-form p, .settings-form small { color: var(--el-text-color-secondary); }
</style>
