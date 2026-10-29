<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { apiErrorMessage } from '../api/http'
import { useAuthStore } from '../stores/auth'
import http from '../api/http'
import { isNativeApp } from '../auth/session'
import { beginNativeSsoLogin, openSsoLogin } from '../services/nativeAppLinks'
import { safeAuthRedirect } from '../utils/navigate'
import LoginCaptcha from '../components/LoginCaptcha.vue'
import { branding } from '../config/branding'
import { isPasskeyCancellation, passkeysSupported } from '../services/passkeys'

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()
const loading = ref(false)
const twoFactorTicket = ref('')
const captchaId = ref('')
const captchaCode = ref('')
const captcha = ref<{ refresh: () => Promise<void> } | null>(null)
const ssoLoading = ref(false)
const passkeyLoading = ref(false)
const passkey = reactive({ enabled: false, supported: passkeysSupported() })
const sso = reactive({ enabled: false, displayName: '学校统一身份认证' })
const form = reactive({
  userName: String(route.query.userName ?? ''),
  password: '',
  totpCode: '',
})

async function submit() {
  loading.value = true
  try {
    const result = await auth.login(form.userName, form.password, captchaId.value, captchaCode.value)
    if (result.twoFactorTicket) {
      twoFactorTicket.value = result.twoFactorTicket
      return
    }
    await router.replace(safeAuthRedirect(route.query.redirect))
  } catch (error) {
    captchaCode.value = ''
    await captcha.value?.refresh()
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function submitTotp() {
  loading.value = true
  try {
    await auth.completeTotpLogin(twoFactorTicket.value, form.totpCode)
    await router.replace(safeAuthRedirect(route.query.redirect))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function startSso() {
  ssoLoading.value = true
  const apiBaseUrl = String(import.meta.env.VITE_API_BASE_URL ?? '/api').replace(/\/$/, '')
  const redirect = safeAuthRedirect(route.query.redirect)
  const nativeState = beginNativeSsoLogin()
  try {
    if (!captchaId.value || !captchaCode.value) return
    await openSsoLogin(
      `${apiBaseUrl}/auth/sso/login?returnUrl=${encodeURIComponent(redirect)}&nativeApp=${isNativeApp()}&captchaId=${encodeURIComponent(captchaId.value)}&captchaCode=${encodeURIComponent(captchaCode.value)}${nativeState ? `&nativeState=${encodeURIComponent(nativeState)}` : ''}`,
    )
  } catch (error) {
    ssoLoading.value = false
    ElMessage.error(apiErrorMessage(error))
  }
}

async function submitPasskey() {
  passkeyLoading.value = true
  try {
    await auth.loginWithPasskey()
    await router.replace(safeAuthRedirect(route.query.redirect))
  } catch (error) {
    if (!isPasskeyCancellation(error)) ElMessage.error(apiErrorMessage(error))
  } finally {
    passkeyLoading.value = false
  }
}

const ssoErrors: Record<string, string> = {
  authentication_failed: '统一身份认证未完成，请重新尝试。',
  missing_subject: 'Keycloak 未返回用户唯一标识，请联系管理员检查客户端映射。',
  account_disabled: '平台账号已停用或锁定，请联系管理员。',
  account_link_failed: '统一身份账号绑定失败，请联系管理员。',
  account_update_failed: '登录状态更新失败，请稍后重试。',
  binding_expired: '账户绑定请求已失效，请重新使用统一身份认证登录。',
  configuration_error: '统一身份认证回调地址配置不正确，请联系管理员。',
}

onMounted(async () => {
  const ssoError = String(route.query.ssoError ?? '')
  if (ssoError) ElMessage.error(ssoErrors[ssoError] ?? '统一身份认证失败，请重新尝试。')
  try {
    const passkeyResult = await http.get('/auth/passkeys/settings')
    passkey.enabled = Boolean(passkeyResult.data.enabled)
    const { data } = await http.get('/auth/sso/settings')
    sso.enabled = Boolean(data.enabled)
    sso.displayName = String(data.displayName || sso.displayName)
  } catch {
    sso.enabled = false
  }
})
</script>

<template>
  <main class="login-page">
    <section class="login-story">
      <div class="story-brand">
        <div class="brand-mark large" aria-hidden="true">
          <span v-for="index in 9" :key="index" />
        </div>
        <div>
          <strong>{{ branding.shortName }}</strong>
          <small>{{ branding.tagline }}</small>
        </div>
      </div>
      <div class="story-copy">
        <span class="eyebrow">{{ branding.productName }}</span>
        <h1>让每一项校园事务，<br />都有清晰的来处与去向。</h1>
        <p>连接教学运行、学业发展与校园生活，为师生提供一体化服务。</p>
      </div>
      <div class="schedule-signature" aria-hidden="true">
        <div v-for="item in 20" :key="item" :class="{ active: [3, 8, 9, 14, 18].includes(item) }">
          <span v-if="[3, 8, 9, 14, 18].includes(item)">教学</span>
        </div>
      </div>
    </section>

    <section class="login-panel">
      <form v-if="!twoFactorTicket" class="login-form" @submit.prevent="submit">
        <div class="form-intro">
          <span>欢迎回来</span>
          <h2>登录教务工作台</h2>
          <p>学生使用学号、教师使用工号登录；管理人员使用学校分配的账号。</p>
        </div>
        <label>
          <span>账号</span>
          <el-input v-model="form.userName" size="large" autocomplete="username" />
        </label>
        <label>
          <span>密码</span>
          <el-input
            v-model="form.password"
            size="large"
            type="password"
            show-password
            autocomplete="current-password"
            @keyup.enter="submit"
          />
        </label>
        <LoginCaptcha
          ref="captcha"
          @change="(id, code) => { captchaId = id; captchaCode = code }"
        />
        <el-button
          class="login-submit"
          type="primary"
          size="large"
          native-type="submit"
          :loading="loading"
          :disabled="!captchaId || !captchaCode"
        >
          进入工作台
        </el-button>
        <div v-if="passkey.enabled && passkey.supported" class="login-divider"><span>或</span></div>
        <el-button
          v-if="passkey.enabled && passkey.supported"
          class="sso-login-submit"
          size="large"
          :loading="passkeyLoading"
          @click="submitPasskey"
        >
          使用 Passkey 登录
        </el-button>
        <div v-if="sso.enabled" class="login-divider"><span>或</span></div>
        <el-button
          v-if="sso.enabled"
          class="sso-login-submit"
          size="large"
          :loading="ssoLoading"
          :disabled="!captchaId || !captchaCode"
          @click="startSso"
        >
          使用{{ sso.displayName }}登录
        </el-button>
        <router-link class="public-timetable-link" to="/timetable">无需登录，查询班级课表 →</router-link>
        <router-link class="account-activation-link" to="/activate">学生首次登录？自助激活账号 →</router-link>
      </form>
      <form v-else class="login-form" @submit.prevent="submitTotp">
        <div class="form-intro">
          <span>二次验证</span><h2>输入验证码</h2>
          <p>请输入认证器应用中的 6 位验证码，也可以使用恢复码。</p>
        </div>
        <label><span>验证码</span><el-input v-model="form.totpCode" size="large" inputmode="numeric" autocomplete="one-time-code" /></label>
        <el-button class="login-submit" type="primary" size="large" native-type="submit" :loading="loading">验证并登录</el-button>
        <el-button text @click="twoFactorTicket = ''">返回密码登录</el-button>
      </form>
    </section>
  </main>
</template>
