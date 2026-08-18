<script setup lang="ts">
import { computed } from 'vue'
import { useRoute } from 'vue-router'
import SiteFooter from './components/SiteFooter.vue'
import SmartLaunchScreen from './components/SmartLaunchScreen.vue'
const route = useRoute()
const isVenueDisplay = computed(() => route.name === 'venue-display')
</script>

<template>
  <SmartLaunchScreen />
  <RouterView />
  <SiteFooter v-if="!isVenueDisplay" />
</template>
