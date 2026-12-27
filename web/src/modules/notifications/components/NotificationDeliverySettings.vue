<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { Bell, Delete, Message, Refresh } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../../../api/http'
import { localeSettings, supportedLocales, type AppLocale } from '../../../i18n'

const loading = ref(false)
const saving = ref(false)
const subscribing = ref(false)
const preferences = ref<any>()
const deliveries = ref<any[]>([])
const deliveryTotal = ref(0)
const form = reactive({
  emailEnabled: false,
  webPushEnabled: false,
  quietHoursEnabled: false,
  quietStart: '22:00',
  quietEnd: '07:00',
  timeZoneId: 'Asia/Shanghai',
  deliveryCulture: 'zh-CN' as AppLocale,
})
const { locale, t } = useI18n()

const canUseBrowserPush = computed(() =>
  window.isSecureContext &&
  'Notification' in window &&
  'serviceWorker' in navigator &&
  'PushManager' in window)

const timeZoneValues = ['Asia/Shanghai', 'Asia/Hong_Kong', 'Asia/Tokyo', 'Europe/London', 'America/New_York', 'UTC']
const timeZones = computed(() => timeZoneValues.map((value, index) => ({ value, label: t(`notificationDelivery.timeZones.${index}`) })))

function minuteToTime(value: number) {
  return `${String(Math.floor(value / 60)).padStart(2, '0')}:${String(value % 60).padStart(2, '0')}`
}

function timeToMinute(value: string) {
  const [hour, minute] = value.split(':').map(Number)
  return hour * 60 + minute
}

function base64UrlToUint8Array(value: string) {
  const padding = '='.repeat((4 - value.length % 4) % 4)
  const raw = atob((value + padding).replaceAll('-', '+').replaceAll('_', '/'))
  return Uint8Array.from(raw, char => char.charCodeAt(0))
}

function channelLabel(value: string) {
  return t(value === 'Email' ? 'notificationDelivery.email' : 'notificationDelivery.webPush')
}

function stateLabel(value: string) {
  return t(`notificationDelivery.states.${value}`)
}

function stateType(value: string): 'success' | 'info' | 'warning' | 'primary' | 'danger' {
  const types: Record<string, 'success' | 'info' | 'warning' | 'primary' | 'danger'> = {
    Pending: 'warning',
    Processing: 'primary',
    Delivered: 'success',
    Failed: 'danger',
    Suppressed: 'info',
  }
  return types[value] ?? 'info'
}

async function load() {
  loading.value = true
  try {
    const [preferenceResponse, deliveryResponse] = await Promise.all([
      http.get('/notifications/preferences'),
      http.get('/notifications/deliveries', { params: { page: 1, pageSize: 20 } }),
    ])
    preferences.value = preferenceResponse.data
    form.emailEnabled = preferenceResponse.data.emailEnabled
    form.webPushEnabled = preferenceResponse.data.webPushEnabled
    form.quietHoursEnabled = preferenceResponse.data.quietHoursEnabled
    form.quietStart = minuteToTime(preferenceResponse.data.quietStartMinute)
    form.quietEnd = minuteToTime(preferenceResponse.data.quietEndMinute)
    form.timeZoneId = preferenceResponse.data.timeZoneId
    form.deliveryCulture = preferenceResponse.data.deliveryCulture ?? 'zh-CN'
    deliveries.value = deliveryResponse.data.items
    deliveryTotal.value = deliveryResponse.data.total
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function save(showMessage = true) {
  saving.value = true
  try {
    await http.put('/notifications/preferences', {
      emailEnabled: form.emailEnabled,
      webPushEnabled: form.webPushEnabled,
      quietHoursEnabled: form.quietHoursEnabled,
      quietStartMinute: timeToMinute(form.quietStart),
      quietEndMinute: timeToMinute(form.quietEnd),
      timeZoneId: form.timeZoneId,
      deliveryCulture: form.deliveryCulture,
    })
    if (showMessage) ElMessage.success(t('notificationDelivery.messages.saved'))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
    throw error
  } finally {
    saving.value = false
  }
}

async function subscribeBrowser() {
  if (!canUseBrowserPush.value) {
    ElMessage.warning(t('notificationDelivery.messages.unsupported'))
    return
  }
  if (!preferences.value?.webPushProviderEnabled || !preferences.value?.webPushPublicKey) {
    ElMessage.warning(t('notificationDelivery.messages.notConfigured'))
    return
  }
  subscribing.value = true
  try {
    const permission = await Notification.requestPermission()
    if (permission !== 'granted') throw new Error(t('notificationDelivery.messages.permissionDenied'))
    const registration = await navigator.serviceWorker.ready
    const existing = await registration.pushManager.getSubscription()
    const subscription = existing ?? await registration.pushManager.subscribe({
      userVisibleOnly: true,
      applicationServerKey: base64UrlToUint8Array(preferences.value.webPushPublicKey),
    })
    const json = subscription.toJSON()
    await http.post('/notifications/push-subscriptions', {
      endpoint: subscription.endpoint,
      p256dh: json.keys?.p256dh,
      auth: json.keys?.auth,
      expiresAt: subscription.expirationTime
        ? new Date(subscription.expirationTime).toISOString()
        : null,
    })
    form.webPushEnabled = true
    await save(false)
    await load()
    ElMessage.success(t('notificationDelivery.messages.enabled'))
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : apiErrorMessage(error))
  } finally {
    subscribing.value = false
  }
}

async function removeSubscription(id: string) {
  try {
    await http.delete(`/notifications/push-subscriptions/${id}`)
    await load()
    ElMessage.success(t('notificationDelivery.messages.revoked'))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

onMounted(load)
</script>

<template>
  <section v-loading="loading" class="delivery-settings">
    <header class="settings-heading">
      <div>
        <span>{{ t('displayLabels.deliveryPreferences') }}</span>
        <h3>{{ t('notificationDelivery.title') }}</h3>
        <p>{{ t('notificationDelivery.description') }}</p>
      </div>
      <el-button :icon="Refresh" @click="load">{{ t('notificationDelivery.refresh') }}</el-button>
    </header>

    <div class="settings-grid">
      <article class="channel-card">
        <div class="channel-icon email"><el-icon><Message /></el-icon></div>
        <div>
          <h4>{{ t('notificationDelivery.emailNotifications') }}</h4>
          <p v-if="preferences?.emailConfirmed">{{ t('notificationDelivery.sendTo', { email: preferences.email }) }}</p>
          <p v-else>{{ t('notificationDelivery.emailMissing') }}</p>
          <small v-if="!preferences?.emailProviderEnabled">{{ t('notificationDelivery.smtpDisabled') }}</small>
        </div>
        <el-switch
          v-model="form.emailEnabled"
          :disabled="!preferences?.emailProviderEnabled || !preferences?.emailConfirmed"
        />
      </article>

      <article class="channel-card">
        <div class="channel-icon push"><el-icon><Bell /></el-icon></div>
        <div>
          <h4>{{ t('notificationDelivery.browserPush') }}</h4>
          <p>{{ t('notificationDelivery.subscriptionCount', { count: preferences?.subscriptions?.length ?? 0 }) }}</p>
          <small v-if="!preferences?.webPushProviderEnabled">{{ t('notificationDelivery.vapidDisabled') }}</small>
          <small v-else-if="!canUseBrowserPush">{{ t('notificationDelivery.environmentUnsupported') }}</small>
        </div>
        <el-switch
          v-model="form.webPushEnabled"
          :disabled="!preferences?.webPushProviderEnabled"
        />
      </article>
    </div>

    <div class="quiet-panel">
      <h4>{{ t('notificationDelivery.deliveryLanguage') }}</h4>
      <div class="quiet-controls">
        <el-select v-model="form.deliveryCulture" :aria-label="t('notificationDelivery.deliveryLanguage')">
          <el-option v-for="item in supportedLocales" :key="item" :value="item" :label="t(localeSettings[item].labelKey)" />
        </el-select>
      </div>
    </div>

    <div class="quiet-panel">
      <div class="quiet-copy">
        <el-switch v-model="form.quietHoursEnabled" />
        <div>
          <h4>{{ t('notificationDelivery.quietHours') }}</h4>
          <p>{{ t('notificationDelivery.quietDescription') }}</p>
        </div>
      </div>
      <div class="quiet-controls">
        <el-time-select v-model="form.quietStart" start="00:00" step="00:30" end="23:30" :disabled="!form.quietHoursEnabled" />
        <span>{{ t('notificationDelivery.to') }}</span>
        <el-time-select v-model="form.quietEnd" start="00:00" step="00:30" end="23:30" :disabled="!form.quietHoursEnabled" />
        <el-select v-model="form.timeZoneId" filterable :disabled="!form.quietHoursEnabled">
          <el-option v-for="item in timeZones" :key="item.value" :value="item.value" :label="item.label" />
        </el-select>
      </div>
    </div>

    <div class="settings-actions">
      <el-button
        type="primary"
        :loading="subscribing"
        :disabled="!preferences?.webPushProviderEnabled || !canUseBrowserPush"
        @click="subscribeBrowser"
      >
        {{ t('notificationDelivery.enableBrowser') }}
      </el-button>
      <el-button type="success" :loading="saving" @click="save()">{{ t('notificationDelivery.save') }}</el-button>
    </div>

    <div v-if="preferences?.subscriptions?.length" class="subscription-list">
      <h4>{{ t('notificationDelivery.registeredBrowsers') }}</h4>
      <div v-for="item in preferences.subscriptions" :key="item.id" class="subscription-row">
        <div>
          <b>{{ item.userAgent || t('notificationDelivery.unknownBrowser') }}</b>
          <small>{{ t('notificationDelivery.lastSeen', { date: new Date(item.lastSeenAt).toLocaleString(locale) }) }}</small>
        </div>
        <el-button type="danger" plain :icon="Delete" @click="removeSubscription(item.id)">{{ t('notificationDelivery.revoke') }}</el-button>
      </div>
    </div>

    <div class="delivery-log">
      <header>
        <div><h4>{{ t('notificationDelivery.recentDeliveries') }}</h4><p>{{ t('notificationDelivery.deliveryDescription') }}</p></div>
        <span>{{ t('notificationDelivery.deliveryCount', { count: deliveryTotal }) }}</span>
      </header>
      <el-table :data="deliveries" :empty-text="t('notificationDelivery.empty')">
        <el-table-column prop="title" :label="t('notificationDelivery.notification')" min-width="220" show-overflow-tooltip />
        <el-table-column :label="t('notificationDelivery.channel')" width="110"><template #default="{ row }">{{ channelLabel(row.channel) }}</template></el-table-column>
        <el-table-column :label="t('notificationDelivery.status')" width="120"><template #default="{ row }"><el-tag :type="stateType(row.state)">{{ stateLabel(row.state) }}</el-tag></template></el-table-column>
        <el-table-column prop="attemptCount" :label="t('notificationDelivery.attempts')" width="80" />
        <el-table-column :label="t('notificationDelivery.time')" width="190"><template #default="{ row }">{{ new Date(row.deliveredAt || row.nextAttemptAt).toLocaleString(locale) }}</template></el-table-column>
        <el-table-column prop="lastError" :label="t('notificationDelivery.details')" min-width="220" show-overflow-tooltip />
      </el-table>
    </div>
  </section>
</template>

<style scoped>
.delivery-settings{display:grid;gap:20px}.settings-heading,.delivery-log>header{display:flex;justify-content:space-between;align-items:flex-start;gap:20px}.settings-heading span{font-size:12px;font-weight:800;letter-spacing:.14em;color:#4468a8}.settings-heading h3,.delivery-log h4{margin:5px 0 4px;color:#17233f}.settings-heading p,.delivery-log p,.channel-card p,.quiet-panel p{margin:0;color:#68748a}.settings-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px}.channel-card{display:grid;grid-template-columns:auto 1fr auto;align-items:center;gap:15px;padding:20px;border:1px solid #e1e7f1;border-radius:var(--radius-card);background:var(--surface)}.channel-card h4,.quiet-panel h4,.subscription-list h4{margin:0 0 5px;color:#1b2945}.channel-card small{display:block;margin-top:5px;color:#a06a24}.channel-icon{display:grid;place-items:center;width:44px;height:44px;border-radius:var(--radius-2xl);font-size:21px}.channel-icon.email{color:#3068ad;background:#eaf2ff}.channel-icon.push{color:#7a4cab;background:#f2eafe}.quiet-panel{display:flex;justify-content:space-between;align-items:center;gap:20px;padding:20px;border-radius:var(--radius-card);background:#f6f8fc}.quiet-copy,.quiet-controls{display:flex;align-items:center;gap:12px}.quiet-controls .el-select{width:230px}.settings-actions{display:flex;justify-content:flex-end;gap:10px}.subscription-list{display:grid;gap:10px;padding-top:4px}.subscription-row{display:flex;justify-content:space-between;align-items:center;gap:16px;padding:13px 15px;border:1px solid #e4e9f2;border-radius:var(--radius-xl)}.subscription-row div{display:grid;gap:4px;min-width:0}.subscription-row b{overflow:hidden;text-overflow:ellipsis;white-space:nowrap;color:#27344c}.subscription-row small{color:var(--muted)}.delivery-log{display:grid;gap:14px;padding-top:6px}.delivery-log>header>span{padding:6px 10px;border-radius: 999px;background:#eef3fa;color:#466087;font-size:13px}@media(max-width:900px){.settings-grid{grid-template-columns:1fr}.quiet-panel,.settings-heading,.delivery-log>header{align-items:stretch;flex-direction:column}.quiet-controls{flex-wrap:wrap}.quiet-controls .el-select{width:100%}.settings-actions{justify-content:stretch;flex-wrap:wrap}.settings-actions .el-button{flex:1}}
@media (max-width: 1100px) {
  .quiet-panel { align-items: stretch; flex-direction: column; }
  .quiet-controls { flex-wrap: wrap; }
}
</style>
