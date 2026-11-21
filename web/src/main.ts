import { createApp } from 'vue'
import { createPinia } from 'pinia'
// 命令式调用不会经过组件自动按需引入，需显式保留其样式，避免提示退化为页面普通文本。
import 'element-plus/es/components/message/style/css'
import 'element-plus/es/components/message-box/style/css'
import 'element-plus/es/components/notification/style/css'
import './style.css'
import App from './App.vue'
import router from './router'
import { initializeAppUpdates } from './services/appUpdates'
import { initializeNativeHome } from './services/nativeHome'
import { initializePwa } from './services/pwa'
import { initializeNativeAppLinks } from './services/nativeAppLinks'
import { goLogin, setRouter } from './utils/navigate'
import { initializeAuthSession } from './auth/session'
import { i18n } from './i18n'
import { refreshBranding } from './config/branding'

const app = createApp(App)
app.use(createPinia())
app.use(router)
app.use(i18n)
setRouter(router)
window.addEventListener('mingxu-session-expired', () => {
  goLogin()
})
initializeAuthSession()
void refreshBranding().catch(() => {})
app.mount('#app')
void initializePwa()
void initializeAppUpdates()
initializeNativeHome(router)
void initializeNativeAppLinks(router)
