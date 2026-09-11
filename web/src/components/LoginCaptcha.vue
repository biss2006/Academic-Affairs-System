<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import http from '../api/http'

interface CaptchaImage {
  captchaId: string
  imageData: string
}

const emit = defineEmits<{ change: [captchaId: string, captchaCode: string] }>()
const captcha = ref<CaptchaImage | null>(null)
const code = ref('')
const loading = ref(false)

async function refresh() {
  loading.value = true
  code.value = ''
  try {
    const { data } = await http.post('/auth/login/captcha', {}, { skipAuthSession: true })
    captcha.value = data
  } finally {
    loading.value = false
  }
}

watch([captcha, code], () => emit('change', captcha.value?.captchaId ?? '', code.value))
onMounted(refresh)
defineExpose({ refresh })
</script>

<template>
  <section class="login-captcha" aria-label="验证码">
    <div class="captcha-heading">
      <span>验证码</span>
      <button type="button" :disabled="loading" @click="refresh">换一张</button>
    </div>
    <div v-loading="loading" class="captcha-input">
      <img v-if="captcha" :src="captcha.imageData" alt="验证码图片，点击可更换" @click="refresh" />
      <el-input v-model="code" maxlength="8" autocomplete="off" placeholder="输入图中字符" />
    </div>
  </section>
</template>

<style scoped>
.login-captcha { display: grid; gap: 8px; }
.captcha-heading { display: flex; justify-content: space-between; align-items: center; font-size: 14px; font-weight: 650; color: #233b54; }
.captcha-heading button { border: 0; background: transparent; color: #467cae; cursor: pointer; font: inherit; }
.captcha-input { display: grid; grid-template-columns: 150px minmax(0, 1fr); gap: 10px; align-items: center; }
.captcha-input img { width: 150px; height: 50px; object-fit: contain; border: 1px solid #d7e2ed; border-radius: 6px; cursor: pointer; background: #f7fafc; }
@media (max-width: 420px) { .captcha-input { grid-template-columns: 130px minmax(0, 1fr); } .captcha-input img { width: 130px; } }
</style>
