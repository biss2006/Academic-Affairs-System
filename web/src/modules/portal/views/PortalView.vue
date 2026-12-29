<script setup lang="ts">
import { ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { useI18n } from 'vue-i18n'
import http from '../../../api/http'
import { branding } from '../../../config/branding'
import { useAuthStore } from '../../../stores/auth'
import LocaleSwitcher from '../../../components/LocaleSwitcher.vue'
import RichMessageContent from '../../../components/RichMessageContent.vue'

interface Announcement { id: string; title: string; content?: string; isRichText?: boolean; category: string; publisher: string; createdAt: string; isPinned?: boolean }
const { t, locale } = useI18n()
const auth = useAuthStore()
const route = useRoute()
const items = ref<Announcement[]>([]), detail = ref<Announcement | null>(null)
const category = ref(''), keyword = ref(''), page = ref(1), total = ref(0)
const loading = ref(false), failed = ref(false)
let version = 0
async function load() {
  const current = ++version; loading.value = true; failed.value = false; detail.value = null
  try {
    if (route.params.id) {
      const result = await http.get<Announcement>(`/portal-announcements/${encodeURIComponent(String(route.params.id))}`)
      if (current === version) detail.value = result.data
    } else {
      const result = await http.get<{items: Announcement[]; total: number}>('/portal-announcements', { params: { category: category.value || undefined, keyword: keyword.value || undefined, page: page.value, pageSize: 10 } })
      if (current === version) { items.value = result.data.items; total.value = result.data.total }
    }
  } catch { if (current === version) failed.value = true }
  finally { if (current === version) loading.value = false }
}
watch(() => [route.params.id, category.value, page.value, locale.value], load, { immediate: true })
function search() { if (page.value !== 1) page.value = 1; else void load() }
function date(value: string) { return new Intl.DateTimeFormat(locale.value, { dateStyle: 'medium' }).format(new Date(/[zZ]|[+-]\d\d:\d\d$/.test(value) ? value : `${value}Z`)) }
</script>
<template>
  <div class="portal">
    <header class="site-header">
      <div class="header-inner">
        <router-link to="/" class="brand">
          <span class="brand-mark" aria-hidden="true"><span></span><span></span><span></span></span>
          <span class="brand-copy"><strong>{{ branding.institutionName }}</strong><span>{{ branding.productName }}</span></span>
        </router-link>
        <div class="header-tools">
          <LocaleSwitcher />
          <router-link class="account-link" :to="auth.isLoggedIn ? '/dashboard' : '/login'">{{ t(auth.isLoggedIn ? 'portal.workspace' : 'portal.login') }} <span aria-hidden="true">↗</span></router-link>
        </div>
      </div>
      <nav class="navigation" :aria-label="t('portal.home')"><div class="nav-inner"><router-link class="nav-current" to="/">{{ t('portal.home') }}</router-link><a href="#announcements">{{ t('portal.announcements') }}</a><a href="#services">{{ t('portal.services') }}</a></div></nav>
    </header>

    <div class="page-heading"><div class="page-heading-inner"><div><span class="heading-label">{{ branding.institutionName }}</span><h1>{{ t('portal.welcome') }}</h1></div><span class="heading-rule" aria-hidden="true"></span></div></div>

    <main class="main-layout">
      <section id="announcements" class="news" aria-labelledby="news-heading">
        <div class="section-heading"><div><span class="section-kicker">{{ branding.productName }}</span><h2 id="news-heading">{{ t('portal.announcements') }}</h2></div></div>
        <template v-if="!route.params.id">
          <div class="filters"><div class="tabs" :aria-label="t('portal.category')"><button v-for="key in ['', 'General', 'Teaching', 'Exams']" :key="key" :class="{ selected: category === key }" :aria-pressed="category === key" @click="category = key; page = 1">{{ t(key ? `portal.${key}` : 'portal.all') }}</button></div><form class="search" @submit.prevent="search"><input v-model="keyword" :aria-label="t('portal.search')" :placeholder="t('portal.search')"><button type="submit" :aria-label="t('portal.search')"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="10.5" cy="10.5" r="6.5"/><path d="m15.5 15.5 5 5"/></svg></button></form></div>
          <p v-if="loading" class="state-message">{{ t('portal.loading') }}</p><p v-else-if="failed" class="state-message">{{ t('portal.loadError') }} <button class="retry" @click="load">{{ t('portal.retry') }}</button></p><p v-else-if="!items.length" class="state-message">{{ t('portal.empty') }}</p>
          <ul v-else class="announcement-list"><li v-for="item in items" :key="item.id"><router-link :to="`/announcements/${item.id}`"><span class="item-category">{{ t(`portal.${item.category}`) }}</span><span class="item-title">{{ item.title }}</span><time :datetime="item.createdAt">{{ date(item.createdAt) }}</time><span class="item-arrow" aria-hidden="true">↗</span></router-link></li></ul>
          <div class="pager"><button :disabled="page <= 1" @click="page--">{{ t('portal.previous') }}</button><span>{{ page }}</span><button :disabled="page * 10 >= total" @click="page++">{{ t('portal.next') }}</button></div>
        </template>
        <template v-else><router-link class="back-link" to="/">← {{ t('portal.back') }}</router-link><p v-if="loading" class="state-message">{{ t('portal.loading') }}</p><p v-else-if="failed" class="state-message">{{ t('portal.unavailable') }}</p><article v-else-if="detail"><h1>{{ detail.title }}</h1><p class="meta">{{ t('portal.publisher') }}：{{ detail.publisher }} <span>·</span> {{ date(detail.createdAt) }}</p><RichMessageContent class="content" :content="detail.content ?? ''" :rich="detail.isRichText" /></article></template>
      </section>
      <aside id="services" class="services" aria-labelledby="services-heading"><div class="services-heading"><span class="section-kicker">{{ branding.productName }}</span><h2 id="services-heading">{{ t('portal.services') }}</h2></div><router-link class="service-primary" :to="auth.isLoggedIn ? '/dashboard' : '/login'"><span>{{ t(auth.isLoggedIn ? 'portal.workspace' : 'portal.login') }}</span><span aria-hidden="true">↗</span></router-link><div class="service-links"><router-link to="/timetable"><span>{{ t('portal.timetable') }}</span><span aria-hidden="true">→</span></router-link><router-link to="/verify"><span>{{ t('portal.verify') }}</span><span aria-hidden="true">→</span></router-link><router-link to="/activate"><span>{{ t('portal.activate') }}</span><span aria-hidden="true">→</span></router-link></div></aside>
    </main>
    <footer class="portal-footer"><div>{{ branding.institutionName }} <span></span> {{ branding.productName }}</div></footer>
  </div>
</template>
<style scoped>
.portal{min-height:100vh;background:#fff;color:#263641;font-family:"Microsoft YaHei UI","Microsoft YaHei",system-ui,sans-serif}a{color:inherit;text-decoration:none}button,input{font:inherit}button{cursor:pointer}a:focus-visible,button:focus-visible,input:focus-visible{outline:2px solid #397da0;outline-offset:3px}.site-header{background:#fff}.header-inner,.nav-inner,.page-heading-inner,.main-layout,.portal-footer>div{width:min(1180px,calc(100% - 64px));margin-inline:auto}.header-inner{min-height:92px;display:flex;align-items:center;justify-content:space-between;gap:24px}.brand{display:flex;align-items:center;gap:15px}.brand-mark{width:40px;height:40px;border:2px solid #1f5269;border-radius:50%;display:flex;align-items:center;justify-content:center;gap:3px}.brand-mark span{width:4px;height:19px;background:#1f5269;transform:skew(-10deg)}.brand-mark span:nth-child(2){height:25px}.brand-copy{display:flex;flex-direction:column;gap:5px}.brand-copy strong{font-family:"Microsoft YaHei",sans-serif;font-size:21px;letter-spacing:.06em;color:#173e51}.brand-copy>span{font-size:12px;color:#71808a;letter-spacing:.04em}.header-tools{display:flex;align-items:center;gap:20px}.account-link{font-size:13px;color:#214d61;white-space:nowrap}.account-link span{margin-left:5px}.navigation{background:#204c61;color:#fff}.nav-inner{display:flex;min-height:48px;align-items:stretch}.nav-inner a{display:flex;align-items:center;padding:0 26px;font-size:14px;color:#eaf2f4}.nav-inner a:first-child{padding-left:0;padding-right:30px}.nav-inner a:hover,.nav-current{color:#fff!important}.nav-current{font-weight:700}.page-heading{background:#edf3f4;border-bottom:1px solid #dce6e8}.page-heading-inner{min-height:150px;display:flex;align-items:center;justify-content:space-between;gap:30px}.heading-label,.section-kicker{font-size:12px;color:#718a92;letter-spacing:.04em}.page-heading h1{font-size:27px;font-weight:600;color:#1f485b;letter-spacing:.06em;margin:10px 0 0}.heading-rule{display:block;width:112px;height:30px;border-top:2px solid #7ca4ac;border-bottom:1px solid #bfd1d1;transform:skew(-28deg);margin-right:25px}.main-layout{display:grid;grid-template-columns:minmax(0,1fr) 250px;gap:72px;padding-top:48px;padding-bottom:70px}.section-heading,.services-heading{padding-bottom:18px;border-bottom:2px solid #27566b}.section-heading h2,.services-heading h2{font-size:22px;font-weight:650;margin:7px 0 0;color:#203c4b}.filters{display:flex;align-items:center;justify-content:space-between;gap:15px;border-bottom:1px solid #dce4e7}.tabs{display:flex;gap:24px;flex-wrap:wrap}.tabs button{padding:18px 0 16px;border:0;border-bottom:2px solid transparent;background:none;color:#697a82;font-size:14px}.tabs button.selected{color:#204f65;border-bottom-color:#204f65;font-weight:700}.search{display:flex;align-items:center;border-bottom:1px solid #aabdc3;min-width:160px}.search input{width:155px;border:0;outline:none;background:transparent;padding:7px 0;color:#263641;font-size:13px}.search button{border:0;background:none;padding:5px;color:#436879}.search svg{width:17px;height:17px;fill:none;stroke:currentColor;stroke-width:1.6}.announcement-list{list-style:none;margin:0;padding:0}.announcement-list li{border-bottom:1px solid #e7edef}.announcement-list a{min-height:70px;display:grid;grid-template-columns:72px minmax(0,1fr) auto 18px;align-items:center;gap:16px}.announcement-list a:hover .item-title{color:#1e6b85}.item-category{font-size:12px;color:#477482}.item-title{font-size:15px;line-height:1.6;overflow-wrap:anywhere}.announcement-list time{font-size:13px;color:#819096;white-space:nowrap}.item-arrow{color:#a4b5ba}.state-message{padding:32px 0;color:#73838a}.retry{border:0;background:none;color:#1e6b85}.pager{display:flex;align-items:center;justify-content:flex-end;gap:14px;margin-top:22px;color:#657b84;font-size:13px}.pager button{border:0;background:#f1f5f5;padding:7px 12px;color:#31596b}.pager button:disabled{opacity:.4;cursor:default}.services{align-self:start}.service-primary{display:flex;justify-content:space-between;align-items:center;gap:12px;background:#28566b;color:white;padding:23px 20px;font-size:15px;font-weight:600;margin-top:22px}.service-primary:hover{background:#1c4659}.service-links a{display:flex;justify-content:space-between;padding:18px 2px;border-bottom:1px solid #e2e9eb;font-size:14px;color:#405a65}.service-links a span:last-child{color:#839ba3}.service-links a:hover{color:#1a7891}.back-link{display:inline-block;margin-top:23px;color:#41788b;font-size:14px}article h1{font-size:25px;line-height:1.5;margin:30px 0 12px;color:#233e4b}article .meta{font-size:13px;color:#85949a;border-bottom:1px solid #e4eaec;padding-bottom:20px}.meta span{margin:0 8px}.content{margin-top:30px}.portal-footer{border-top:1px solid #e5ecee;padding:28px 0;color:#839399;font-size:12px}.portal-footer span:before{content:" / ";margin:0 5px;color:#b3c2c6}@media(max-width:760px){.header-inner,.nav-inner,.page-heading-inner,.main-layout,.portal-footer>div{width:calc(100% - 36px)}.header-inner{min-height:80px}.brand-mark{width:34px;height:34px}.brand-copy strong{font-size:17px}.brand-copy>span{font-size:11px}.header-tools{gap:8px}.account-link{font-size:12px}.nav-inner a{padding:0 18px}.page-heading-inner{min-height:115px}.page-heading h1{font-size:22px}.heading-rule{width:55px;margin-right:10px}.main-layout{grid-template-columns:1fr;gap:46px;padding-top:34px}.filters{align-items:flex-start;flex-direction:column;gap:0;padding-bottom:12px}.tabs{gap:20px}.tabs button{padding:15px 0 12px}.search{width:100%;justify-content:space-between}.search input{width:100%}.announcement-list a{grid-template-columns:64px minmax(0,1fr) auto;gap:8px;padding:15px 0}.announcement-list time{grid-column:2;font-size:12px}.item-arrow{grid-column:3;grid-row:1}.item-title{font-size:14px}.services{max-width:none}}@media(max-width:420px){.header-tools{flex-direction:column;align-items:flex-end}.header-inner{padding:10px 0}.brand-copy strong{font-size:15px}.heading-rule{display:none}}
</style>
