<script setup lang="ts">
import { ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { CircleCheckFilled, CircleCloseFilled, Search } from '@element-plus/icons-vue'
import { useRoute, useRouter } from 'vue-router'
import http, { apiErrorMessage } from '../../../api/http'
import { branding } from '../../../config/branding'

const route = useRoute()
const router = useRouter()
const code = ref('')
const loading = ref(false)
const checked = ref(false)
const error = ref('')
const result = ref<any>()
const { locale, t } = useI18n()

const typeLabel = (value: string) => t(`documentVerify.types.${value}`)
const statusLabel = (value: string) => t(`documentVerify.statuses.${value}`)

async function verify(value = code.value) {
  const normalized = value.trim()
  if (!normalized) return
  code.value = normalized
  loading.value = true
  checked.value = false
  error.value = ''
  try {
    const { data } = await http.get(`/official-documents/verify/${encodeURIComponent(normalized)}`)
    result.value = data
    checked.value = true
    if (route.params.verificationCode !== normalized) {
      await router.replace({ name: 'official-document-verification', params: { verificationCode: normalized } })
    }
  } catch (reason) {
    error.value = apiErrorMessage(reason)
  } finally {
    loading.value = false
  }
}

function formatTime(value?: string) {
  return value ? new Date(value).toLocaleString(locale.value, { hour12: false }) : '—'
}

watch(
  () => route.params.verificationCode,
  (value) => {
    if (typeof value === 'string' && value) {
      code.value = value
      verify(value)
    }
  },
  { immediate: true },
)
</script>

<template>
  <main class="verify-page">
    <section class="verify-shell">
      <header>
        <span>{{ branding.institutionName }} · {{ t('documentVerify.academicOffice') }}</span>
        <h1>{{ t('documentVerify.title') }}</h1>
        <p>{{ t('documentVerify.description') }}</p>
      </header>

      <div class="verify-search">
        <el-input v-model="code" size="large" :placeholder="t('documentVerify.placeholder')" @keyup.enter="verify()" />
        <el-button type="primary" size="large" :icon="Search" :loading="loading" @click="verify()">{{ t('documentVerify.verify') }}</el-button>
      </div>

      <el-alert v-if="error" :title="error" type="error" :closable="false" show-icon />

      <section v-if="checked" class="verify-result" :class="result?.valid ? 'valid' : 'invalid'">
        <div class="result-state">
          <el-icon><CircleCheckFilled v-if="result?.valid" /><CircleCloseFilled v-else /></el-icon>
          <div v-if="!result?.found">
            <h2>{{ t('documentVerify.notFound') }}</h2>
            <p>{{ t('documentVerify.notFoundHint') }}</p>
          </div>
          <div v-else-if="result.valid">
            <h2>{{ t('documentVerify.valid') }}</h2>
            <p>{{ t('documentVerify.validHint') }}</p>
          </div>
          <div v-else>
            <h2>{{ statusLabel(result.status) || t('documentVerify.invalid') }}</h2>
            <p>{{ t('documentVerify.invalidHint') }}</p>
          </div>
        </div>

        <dl v-if="result?.found">
          <div><dt>{{ t('documentVerify.number') }}</dt><dd>{{ result.documentNumber }}</dd></div>
          <div><dt>{{ t('documentVerify.type') }}</dt><dd>{{ typeLabel(result.type) }}</dd></div>
          <div><dt>{{ t('documentVerify.issuer') }}</dt><dd>{{ result.institutionName }}</dd></div>
          <div><dt>{{ t('documentVerify.student') }}</dt><dd>{{ result.studentName }} · {{ result.studentNumber }}</dd></div>
          <div><dt>{{ t('documentVerify.collegeMajor') }}</dt><dd>{{ result.collegeName }} · {{ result.majorName }}</dd></div>
          <div><dt>{{ t('documentVerify.issuedAt') }}</dt><dd>{{ formatTime(result.issuedAt) }}</dd></div>
          <div v-if="result.invalidatedAt"><dt>{{ t('documentVerify.invalidatedAt') }}</dt><dd>{{ formatTime(result.invalidatedAt) }}</dd></div>
          <div v-if="result.replacementDocumentNumber"><dt>{{ t('documentVerify.replacement') }}</dt><dd>{{ result.replacementDocumentNumber }}</dd></div>
          <div class="hash"><dt>{{ t('displayLabels.pdfSha256') }}</dt><dd>{{ result.pdfSha256 }}</dd></div>
        </dl>
      </section>

      <footer>
        <p>{{ t('documentVerify.footer') }}</p>
        <router-link to="/login">{{ t('documentVerify.back', { name: branding.shortName }) }}</router-link>
      </footer>
    </section>
  </main>
</template>

<style scoped>
.verify-page { min-height: 100vh; display: grid; place-items: center; padding: 28px 16px; background: radial-gradient(circle at 15% 0, #dbece7, transparent 35%), linear-gradient(145deg, #edf3f1, #f8faf9 55%, #e6eeec); }
.verify-shell { width: min(720px, 100%); overflow: hidden; border: 1px solid rgba(41, 89, 82, .18); border-radius: var(--radius-2xl); background: rgba(255, 255, 255, .94); box-shadow: 0 24px 70px rgba(31, 70, 64, .14); }
header { padding: 34px 38px 28px; color: #f5fbf9; background: #214f49; }
header span { font: 650 11px Consolas, monospace; letter-spacing: .14em; opacity: .72; }
header h1 { margin: 9px 0 7px; font: 700 29px Georgia, "Noto Serif SC", serif; }
header p { margin: 0; max-width: 540px; color: rgba(245, 251, 249, .72); font-size: 13px; line-height: 1.65; }
.verify-search { display: grid; grid-template-columns: 1fr auto; gap: 10px; padding: 26px 38px 18px; }
.verify-shell > .el-alert { width: auto; margin: 0 38px; }
.verify-result { margin: 18px 38px 30px; overflow: hidden; border: 1px solid #cce2db; border-radius: var(--radius-xl); }
.verify-result.invalid { border-color: #ecd2cf; }
.result-state { display: flex; gap: 14px; align-items: center; padding: 20px; color: #236b5b; background: #eff8f5; }
.invalid .result-state { color: #a44840; background: #fff3f1; }
.result-state .el-icon { flex: 0 0 auto; font-size: 35px; }
.result-state h2 { margin: 0 0 4px; font-size: 18px; }
.result-state p { margin: 0; color: #697a76; font-size: 12px; }
dl { display: grid; grid-template-columns: 1fr 1fr; margin: 0; padding: 10px 20px 18px; }
dl div { padding: 12px 4px; border-bottom: 1px solid #edf1f0; }
dt { margin-bottom: 4px; color: #83908d; font-size: 10px; }
dd { margin: 0; color: #263d39; font-size: 13px; font-weight: 650; }
.hash { grid-column: 1 / -1; }
.hash dd { overflow-wrap: anywhere; font: 500 11px Consolas, monospace; }
footer { display: flex; justify-content: space-between; gap: 18px; padding: 18px 38px; color: #7b8986; background: #f6f8f7; font-size: 11px; }
footer p { margin: 0; }
footer a { flex: 0 0 auto; color: #28675d; text-decoration: none; }
@media (max-width: 560px) {
  header, .verify-search { padding-left: 22px; padding-right: 22px; }
  .verify-search { grid-template-columns: 1fr; }
  .verify-result, .verify-shell > .el-alert { margin-left: 22px; margin-right: 22px; }
  dl { grid-template-columns: 1fr; }
  .hash { grid-column: auto; }
  footer { align-items: start; flex-direction: column; padding: 16px 22px; }
}
</style>
