<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute } from 'vue-router'
import SiteFooter from './components/SiteFooter.vue'
import SmartLaunchScreen from './components/SmartLaunchScreen.vue'
import { currentLocale, localeSettings } from './i18n'
import http from './api/http'
const route = useRoute()
const { t } = useI18n()
const licenseNotice = ref<'unlicensed' | 'expired' | 'machineMismatch' | null>(null)
let licenseTimer: ReturnType<typeof setInterval> | undefined
async function refreshLicenseStatus() {
  try {
    const { data } = await http.get('/licenses/status')
    if (data.isExpired) licenseNotice.value = 'expired'
    else if (!data.isLicensed) licenseNotice.value = data.expiresAt ? 'machineMismatch' : 'unlicensed'
    else licenseNotice.value = null
  } catch { /* preserve the app when status is temporarily unavailable */ }
}
onMounted(() => {
  refreshLicenseStatus()
  licenseTimer = setInterval(refreshLicenseStatus, 300000)
})
onUnmounted(() => { if (licenseTimer) clearInterval(licenseTimer) })
const isVenueDisplay = computed(() => route.name === 'venue-display')
const elementLocale = computed(() => localeSettings[currentLocale.value].components)
</script>

<template>
  <el-config-provider :locale="elementLocale">
    <SmartLaunchScreen />
    <RouterView />
    <div v-if="licenseNotice" class="license-expired-notice" role="status">
      {{ t(`licenses.notice.${licenseNotice}`) }}
    </div>
    <SiteFooter v-if="!isVenueDisplay" />
  </el-config-provider>
</template>

<style scoped>
.license-expired-notice {
  position: fixed;
  right: 20px;
  bottom: 20px;
  z-index: 3000;
  max-width: min(420px, calc(100vw - 40px));
  padding: 12px 16px;
  border: 1px solid #f0b6ad;
  border-radius: 10px;
  background: #fff5f2;
  color: #9b2c1d;
  box-shadow: 0 8px 28px rgb(32 48 58 / 18%);
  font-size: 14px;
}
@media (max-width: 600px) {
  .license-expired-notice {
    position: static;
    max-width: none;
    margin: 12px 14px;
  }
}
</style>
