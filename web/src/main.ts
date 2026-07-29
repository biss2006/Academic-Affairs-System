import { createApp } from 'vue'
import { createPinia } from 'pinia'
import './style.css'
import App from './App.vue'
import router from './router'
import { initializeAppUpdates } from './services/appUpdates'
import { initializeNativeHome } from './services/nativeHome'
import { setRouter } from './utils/navigate'

const app = createApp(App)
app.use(createPinia())
app.use(router)
setRouter(router)
app.mount('#app')
void initializeAppUpdates()
initializeNativeHome(router)
