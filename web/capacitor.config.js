import { branding } from './branding.config.ts'

/** @satisfies {import('@capacitor/cli').CapacitorConfig} */
const config = {
  appId: 'edu.mingxu.jiaowu',
  appName: branding.shortName,
  webDir: 'dist',
  android: {
    allowMixedContent: true,
  },
  plugins: {
    SystemBars: {
      insetsHandling: 'disable',
      style: 'DARK',
    },
    CapacitorUpdater: {
      autoUpdate: 'off',
      // The backend selects compatible OTA releases using a separate web version.
      builtinMinimum: false,
      appReadyTimeout: 10000,
      // A 30 MB OTA package can take longer than the plugin default on a
      // mobile network. Manual checking keeps the UI responsive while this
      // timeout only governs the native request/download pipeline.
      responseTimeout: 60,
      autoDeleteFailed: true,
      autoDeletePrevious: true,
      keepUrlPathAfterReload: true,
    },
  },
}

export default config
