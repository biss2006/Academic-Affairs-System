<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import http from '../api/http'

interface CaptchaChoice {
  id: string
  label: string
}

interface CaptchaChallenge {
  captchaId: string
  type: 'TextImage' | 'MathImage' | 'Selection' | 'OneClick'
  prompt?: string
  choices?: CaptchaChoice[]
  imageData?: string
}

const emit = defineEmits<{ change: [captchaId: string, captchaCode: string] }>()
const { t } = useI18n()
const captcha = ref<CaptchaChallenge | null>(null)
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
function choose(answer: string) {
  code.value = answer
}
onMounted(refresh)
defineExpose({ refresh })
</script>

<template>
  <section class="login-captcha" :aria-label="t('auth.captcha.label')">
    <div class="captcha-heading">
      <span>{{ t('auth.captcha.label') }}</span>
      <button type="button" :disabled="loading" @click="refresh">{{ t('auth.captcha.refresh') }}</button>
    </div>
    <div v-loading="loading" class="captcha-input">
      <template v-if="captcha?.type === 'TextImage' || captcha?.type === 'MathImage'">
        <img v-if="captcha.imageData" :src="captcha.imageData" :alt="t('auth.captcha.imageAlt')" @click="refresh" />
        <el-input v-model="code" maxlength="8" autocomplete="off" :placeholder="t('auth.captcha.placeholder')" />
      </template>
      <div v-else-if="captcha" class="captcha-question">
        <p>{{ captcha.prompt }}</p>
        <img v-if="captcha.imageData" :src="captcha.imageData" :alt="t('auth.captcha.imageAlt')" @click="refresh" />
        <div v-if="captcha.type === 'Selection'" class="captcha-choices" role="group" :aria-label="t('auth.captcha.choices')">
          <el-button
            v-for="choice in captcha.choices ?? []"
            :key="choice.id"
            :type="code === choice.id ? 'primary' : 'default'"
            @click="choose(choice.id)"
          >
            {{ choice.label }}
          </el-button>
        </div>
        <el-button v-else type="primary" :plain="code !== 'CONFIRM'" @click="choose('CONFIRM')">
          {{ t('auth.captcha.confirm') }}
        </el-button>
      </div>
    </div>
  </section>
</template>

<style scoped>
.login-captcha { display: grid; gap: 8px; }
.captcha-heading { display: flex; justify-content: space-between; align-items: center; font-size: 14px; font-weight: 650; color: #233b54; }
.captcha-heading button { border: 0; background: transparent; color: var(--indigo); cursor: pointer; font: inherit; }
.captcha-input { min-height: 50px; display: grid; grid-template-columns: 150px minmax(0, 1fr); gap: 10px; align-items: center; }
.captcha-input img { width: 150px; height: 50px; object-fit: contain; border: 1px solid #d7e2ed; border-radius: var(--radius-sm); cursor: pointer; background: var(--surface-muted); }
.captcha-question { grid-column: 1 / -1; display: grid; gap: 8px; padding: 10px 12px; border: 1px solid #d7e2ed; border-radius: var(--radius-sm); background: var(--surface-muted); }
.captcha-question p { margin: 0; color: #233b54; font-size: 14px; }
.captcha-question img { width: min(100%, 220px); height: 54px; object-fit: contain; border: 1px solid #d7e2ed; border-radius: var(--radius-sm); cursor: pointer; background: var(--surface); }
.captcha-choices { display: flex; flex-wrap: wrap; gap: 8px; }
@media (max-width: 420px) { .captcha-input { grid-template-columns: 130px minmax(0, 1fr); } .captcha-input img { width: 130px; } }
</style>
