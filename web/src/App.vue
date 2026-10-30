<script setup lang="ts">
import { computed } from 'vue'
import en from 'element-plus/es/locale/lang/en'
import zhCn from 'element-plus/es/locale/lang/zh-cn'
import { useRoute } from 'vue-router'
import SiteFooter from './components/SiteFooter.vue'
import SmartLaunchScreen from './components/SmartLaunchScreen.vue'
import { currentLocale } from './i18n'
const route = useRoute()
const isVenueDisplay = computed(() => route.name === 'venue-display')
const elementLocale = computed(() => currentLocale.value === 'en-US' ? en : zhCn)
</script>

<template>
  <el-config-provider :locale="elementLocale">
    <SmartLaunchScreen />
    <RouterView />
    <SiteFooter v-if="!isVenueDisplay" />
  </el-config-provider>
</template>
