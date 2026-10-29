import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import http from '../api/http'
import {
  authStorageKeys,
  clearAuthSession,
  isNativeApp,
  saveAuthSession,
} from '../auth/session'
import {
  clearNativeSsoLoginState,
  nativeSsoLoginState,
} from '../services/nativeAppLinks'
import { getPasskey } from '../services/passkeys'

export interface CurrentUser {
  id: string
  userName: string
  displayName: string
  roles: string[]
  permissions: string[]
  collegeId?: string
  effectiveDataScope: 'Self' | 'Class' | 'College' | 'All'
  navigationPreference?: NavigationPreference
}

export interface NavigationPreference {
  schemaVersion: number
  isCustomized: boolean
  favoriteItemIds: string[]
}

export const useAuthStore = defineStore('auth', () => {
  const token = ref(localStorage.getItem(authStorageKeys.token) ?? '')
  const saved = localStorage.getItem(authStorageKeys.user)
  const user = ref<CurrentUser | null>(saved ? JSON.parse(saved) : null)
  const isLoggedIn = computed(() => Boolean(token.value))
  const isSuperAdmin = computed(() => user.value?.roles.includes('SuperAdmin') ?? false)
  const hasPermission = (permission: string) =>
    user.value?.permissions?.includes(permission) ?? false

  async function login(
    userName: string,
    password: string,
    captchaId: string,
    captchaCode: string,
  ): Promise<{ twoFactorTicket?: string }> {
    const { data } = await http.post('/auth/login', {
      userName,
      password,
      captchaId,
      captchaCode,
      isNativeApp: isNativeApp(),
    })
    if (data.requiresTotp) return { twoFactorTicket: String(data.twoFactorTicket) }
    token.value = data.token
    user.value = data.user
    saveAuthSession(data)
    return {}
  }

  async function completeTotpLogin(twoFactorTicket: string, code: string) {
    const { data } = await http.post('/auth/login/totp', { twoFactorTicket, code })
    token.value = data.token
    user.value = data.user
    saveAuthSession(data)
  }

  async function loginWithPasskey() {
    const start = await http.post('/auth/passkeys/login/options', {
      isNativeApp: isNativeApp(),
    })
    const credential = await getPasskey(start.data.options)
    const { data } = await http.post('/auth/passkeys/login/complete', {
      ceremonyId: start.data.ceremonyId,
      credential,
    })
    token.value = data.token
    user.value = data.user
    saveAuthSession(data)
  }

  async function exchangeSso(code: string) {
    const { data } = await http.post('/auth/sso/exchange', {
      code,
      isNativeApp: isNativeApp(),
      nativeState: nativeSsoLoginState(),
    })
    token.value = data.token
    user.value = data.user
    saveAuthSession(data)
    clearNativeSsoLoginState()
  }

  async function bindSso(code: string, userName: string, password: string) {
    const { data } = await http.post('/auth/sso/bind', {
      code,
      userName,
      password,
      isNativeApp: isNativeApp(),
      nativeState: nativeSsoLoginState(),
    })
    token.value = data.token
    user.value = data.user
    saveAuthSession(data)
    clearNativeSsoLoginState()
  }

  async function refresh() {
    if (!token.value) return
    const { data } = await http.get('/auth/me')
    user.value = data
    localStorage.setItem(authStorageKeys.user, JSON.stringify(data))
  }

  async function updateNavigationPreference(favoriteItemIds: string[]) {
    const { data } = await http.put<NavigationPreference>(
      '/account/navigation-preference',
      { favoriteItemIds },
    )
    if (user.value) {
      user.value = { ...user.value, navigationPreference: data }
      localStorage.setItem(authStorageKeys.user, JSON.stringify(user.value))
    }
    return data
  }

  async function resetNavigationPreference() {
    const { data } = await http.delete<NavigationPreference>(
      '/account/navigation-preference',
    )
    if (user.value) {
      user.value = { ...user.value, navigationPreference: data }
      localStorage.setItem(authStorageKeys.user, JSON.stringify(user.value))
    }
    return data
  }

  function logout() {
    const refreshToken = localStorage.getItem(authStorageKeys.refreshToken)
    if (refreshToken) void http.post('/auth/logout', { refreshToken }).catch(() => undefined)
    token.value = ''
    user.value = null
    clearAuthSession()
  }

  window.addEventListener('mingxu-auth-changed', () => {
    token.value = localStorage.getItem(authStorageKeys.token) ?? ''
    const currentUser = localStorage.getItem(authStorageKeys.user)
    user.value = currentUser ? JSON.parse(currentUser) : null
  })

  return {
    token,
    user,
    isLoggedIn,
    isSuperAdmin,
    hasPermission,
    login,
    completeTotpLogin,
    loginWithPasskey,
    exchangeSso,
    bindSso,
    refresh,
    updateNavigationPreference,
    resetNavigationPreference,
    logout,
  }
})
