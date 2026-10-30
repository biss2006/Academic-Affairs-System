<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { currentLocale, setLocale, supportedLocales, type AppLocale } from '../i18n'

const { t } = useI18n()
const options = computed(() => supportedLocales.map((value) => ({
  value,
  label: value === 'zh-CN' ? t('locale.zhCN') : t('locale.enUS'),
})))
</script>

<template>
  <el-select
    :model-value="currentLocale"
    class="locale-switcher"
    size="small"
    :aria-label="t('locale.label')"
    @update:model-value="(value: AppLocale) => setLocale(value)"
  >
    <el-option
      v-for="option in options"
      :key="option.value"
      :label="option.label"
      :value="option.value"
    />
  </el-select>
</template>

<style scoped>
.locale-switcher { width: 126px; }
</style>
