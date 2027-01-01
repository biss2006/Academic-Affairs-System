<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute, useRouter } from 'vue-router'
import { Bell, Operation } from '@element-plus/icons-vue'
import { ElMessage } from 'element-plus'
import http, { apiErrorMessage } from '../api/http'
import { branding } from '../config/branding'
import { useAuthStore } from '../stores/auth'
import { usePluginStore } from '../stores/plugins'
import {
  currentLocale,
  localeSettings,
  setLocale,
  supportedLocales,
  type AppLocale,
} from '../i18n'
import { navigationItemId, type NavigationItem } from './navigationItems'
import { useAdminNavigation } from './useAdminNavigation'

const { t } = useI18n()

const localeOptions = computed(() => supportedLocales.map((value) => ({
  value,
  label: t(localeSettings[value].labelKey),
})))

function changeLocale(value: AppLocale) {
  setLocale(value)
}

const unreadNotifCount = ref(0)

async function pollUnread() {
  try {
    const { data } = await http.get('/notifications/unread-count')
    unreadNotifCount.value = data.count
  } catch (_) { /* ignore */ }
}

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()
const plugins = usePluginStore()
const mobileMenu = ref(false)
const favoritesDialog = ref(false)
const savingFavorites = ref(false)
const draftFavoriteIds = ref<string[]>([])
const draggedFavoriteId = ref('')
const favoriteLimit = 12
const {
  availableNavigationGroups, allNavigationItems, favoriteItems, primaryRoleLabel,
  navigationCategories, activeCategoryKey, currentNavigationItem, isCurrentFavorite,
  workspaceLabel, pageTitle,
} = useAdminNavigation()

function signOut() {
  plugins.reset()
  auth.logout()
  router.push('/login')
}

function handleNavigationSelect(index: string) {
  const path = index.startsWith('favorite:') ? index.slice('favorite:'.length) : index
  mobileMenu.value = false
  if (path !== route.path) router.push(path)
}

function openFavoritesDialog() {
  draftFavoriteIds.value = favoriteItems.value.map(navigationItemId)
  favoritesDialog.value = true
}

function toggleDraftFavorite(item: NavigationItem) {
  const id = navigationItemId(item)
  const index = draftFavoriteIds.value.indexOf(id)
  if (index >= 0) {
    draftFavoriteIds.value.splice(index, 1)
    return
  }
  if (draftFavoriteIds.value.length >= favoriteLimit) {
    ElMessage.warning(t('shell.favoritesLimit', { count: favoriteLimit }))
    return
  }
  draftFavoriteIds.value.push(id)
}

function moveDraftFavorite(id: string, offset: number) {
  const index = draftFavoriteIds.value.indexOf(id)
  const target = index + offset
  if (index < 0 || target < 0 || target >= draftFavoriteIds.value.length) return
  const next = [...draftFavoriteIds.value]
  ;[next[index], next[target]] = [next[target], next[index]]
  draftFavoriteIds.value = next
}

function dropDraftFavorite(targetId: string) {
  const sourceId = draggedFavoriteId.value
  draggedFavoriteId.value = ''
  if (!sourceId || sourceId === targetId) return
  const next = [...draftFavoriteIds.value]
  const sourceIndex = next.indexOf(sourceId)
  const targetIndex = next.indexOf(targetId)
  if (sourceIndex < 0 || targetIndex < 0) return
  next.splice(sourceIndex, 1)
  next.splice(targetIndex, 0, sourceId)
  draftFavoriteIds.value = next
}

async function saveFavorites(ids = draftFavoriteIds.value, closeDialog = true) {
  savingFavorites.value = true
  try {
    await auth.updateNavigationPreference(ids)
    if (closeDialog) favoritesDialog.value = false
    ElMessage.success(t('shell.favoritesSaved'))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    savingFavorites.value = false
  }
}

async function toggleCurrentFavorite() {
  const item = currentNavigationItem.value
  if (!item || savingFavorites.value) return
  const id = navigationItemId(item)
  const next = favoriteItems.value.map(navigationItemId)
  const index = next.indexOf(id)
  if (index >= 0) next.splice(index, 1)
  else {
    if (next.length >= favoriteLimit) {
      ElMessage.warning(t('shell.favoritesLimit', { count: favoriteLimit }))
      return
    }
    next.push(id)
  }
  await saveFavorites(next, false)
}

async function resetFavorites() {
  savingFavorites.value = true
  try {
    await auth.resetNavigationPreference()
    draftFavoriteIds.value = favoriteItems.value.map(navigationItemId)
    favoritesDialog.value = false
    ElMessage.success(t('shell.favoritesRestored'))
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    savingFavorites.value = false
  }
}

onMounted(() => {
  auth.refresh().catch(() => undefined)
  plugins.load().catch(() => undefined)
  pollUnread()
  setInterval(pollUnread, 60000)
})
</script>

<template>
  <div class="shell">
    <header class="app-header">
      <div class="topbar">
        <button
          class="menu-toggle mobile-only"
          type="button"
          :aria-label="t('shell.openNavigation')"
          @click="mobileMenu = true"
        >
          <el-icon><Operation /></el-icon>
        </button>

        <div class="brand top-brand">
          <div class="brand-mark" aria-hidden="true">
            <span v-for="index in 9" :key="index" />
          </div>
          <div>
            <strong>{{ branding.shortName }}</strong>
            <small>{{ branding.tagline }}</small>
          </div>
        </div>

        <div class="workspace-context">
          <span>{{ workspaceLabel }}</span>
          <div class="page-title-row">
            <b>{{ pageTitle }}</b>
            <button
              v-if="currentNavigationItem"
              type="button"
              class="favorite-page-button"
              :class="{ 'is-favorite': isCurrentFavorite }"
              :title="t(isCurrentFavorite ? 'shell.favoriteRemove' : 'shell.favoriteAdd')"
              :aria-label="t(isCurrentFavorite ? 'shell.favoriteRemove' : 'shell.favoriteAdd')"
              :disabled="savingFavorites"
              @click="toggleCurrentFavorite"
            >
              {{ isCurrentFavorite ? '★' : '☆' }}
            </button>
          </div>
        </div>

        <div class="user-block">
          <el-badge :value="unreadNotifCount" :hidden="!unreadNotifCount" :max="99">
            <el-button :icon="Bell" circle text @click="router.push('/notifications')" :title="t('shell.notifications')" />
          </el-badge>
          <div class="avatar">{{ auth.user?.displayName?.slice(0, 1) ?? t('shell.avatarFallback') }}</div>
          <div class="user-copy">
            <b>{{ auth.user?.displayName ?? t('shell.adminFallback') }}</b>
            <span>{{ primaryRoleLabel }}</span>
          </div>
          <el-select
            :model-value="currentLocale"
            class="locale-select desktop-locale-select"
            size="small"
            :aria-label="t('locale.label')"
            @update:model-value="changeLocale"
          >
            <el-option
              v-for="option in localeOptions"
              :key="option.value"
              :label="option.label"
              :value="option.value"
            />
          </el-select>
          <el-button class="desktop-account-action" text @click="openFavoritesDialog">{{ t('shell.manageFavorites') }}</el-button>
          <el-button class="desktop-account-action" text @click="router.push('/account')">{{ t('shell.account') }}</el-button>
          <el-button class="desktop-account-action" text @click="signOut">{{ t('shell.signOut') }}</el-button>
        </div>
      </div>

      <nav class="desktop-navigation desktop-only" :aria-label="t('shell.mainNavigation')">
        <el-menu
          mode="horizontal"
          menu-trigger="hover"
          unique-opened
          :default-active="route.path"
          :ellipsis="false"
          class="horizontal-menu"
          @select="handleNavigationSelect"
        >
          <template v-for="category in navigationCategories" :key="category.key">
            <el-sub-menu
              :index="category.key"
              :show-timeout="80"
              :hide-timeout="180"
              :popper-class="`navigation-category-popper navigation-category-popper--${category.key}`"
            >
              <template #title>{{ category.label }}</template>
              <template v-for="group in category.groups" :key="group.key">
                <el-menu-item-group
                  v-if="!['favorites', 'system'].includes(category.key)"
                  :title="group.label"
                >
                  <el-menu-item
                    v-for="item in group.items"
                    :key="item.path"
                    :index="category.key === 'favorites' ? `favorite:${item.path}` : item.path"
                  >
                    {{ item.label }}
                  </el-menu-item>
                </el-menu-item-group>
                <template v-else>
                  <el-menu-item
                    v-for="item in group.items"
                    :key="item.path"
                    :index="category.key === 'favorites' ? `favorite:${item.path}` : item.path"
                  >
                    {{ item.label }}
                  </el-menu-item>
                </template>
              </template>
            </el-sub-menu>
          </template>
        </el-menu>
      </nav>
    </header>

    <aside class="mobile-navigation" :class="{ 'is-mobile-open': mobileMenu }">
      <div class="mobile-navigation-head">
        <div class="brand">
          <div class="brand-mark" aria-hidden="true">
            <span v-for="index in 9" :key="index" />
          </div>
          <div>
            <strong>{{ branding.shortName }}</strong>
            <small>{{ branding.tagline }}</small>
          </div>
        </div>
        <button type="button" :aria-label="t('shell.closeNavigation')" @click="mobileMenu = false">×</button>
      </div>

      <div class="term-stamp">
        <span>{{ t('shell.currentWorkspace') }}</span>
        <b>{{ workspaceLabel }}</b>
      </div>

      <el-menu
        :default-active="route.path"
        :default-openeds="activeCategoryKey ? [activeCategoryKey] : []"
        unique-opened
        class="mobile-nav-menu"
        @select="handleNavigationSelect"
      >
        <template v-for="category in navigationCategories" :key="category.key">
          <el-sub-menu :index="category.key">
            <template #title>{{ category.label }}</template>
            <template v-for="group in category.groups" :key="group.key">
              <el-menu-item-group
                v-if="!['favorites', 'system'].includes(category.key)"
                :title="group.label"
              >
                <el-menu-item
                  v-for="item in group.items"
                  :key="item.path"
                  :index="category.key === 'favorites' ? `favorite:${item.path}` : item.path"
                >
                  {{ item.label }}
                </el-menu-item>
              </el-menu-item-group>
              <template v-else>
                <el-menu-item
                  v-for="item in group.items"
                  :key="item.path"
                  :index="category.key === 'favorites' ? `favorite:${item.path}` : item.path"
                >
                  {{ item.label }}
                </el-menu-item>
              </template>
            </template>
          </el-sub-menu>
        </template>
      </el-menu>

      <div class="mobile-account-actions">
        <div class="mobile-locale-control">
          <span>{{ t('locale.label') }}</span>
          <el-select
            :model-value="currentLocale"
            class="locale-select"
            size="small"
            @update:model-value="changeLocale"
          >
            <el-option
              v-for="option in localeOptions"
              :key="option.value"
              :label="option.label"
              :value="option.value"
            />
          </el-select>
        </div>
        <button type="button" @click="openFavoritesDialog(); mobileMenu = false">
          <span>{{ t('shell.manageFavorites') }}</span>
          <small>{{ t('shell.favoritesHint') }}</small>
        </button>
        <button type="button" @click="router.push('/account'); mobileMenu = false">
          <span>{{ t('shell.account') }}</span>
          <small>{{ auth.user?.displayName ?? t('shell.currentUser') }}</small>
        </button>
        <button type="button" class="mobile-sign-out" @click="signOut">
          {{ t('shell.signOutFull') }}
        </button>
      </div>

    </aside>

    <div v-if="mobileMenu" class="mobile-mask" @click="mobileMenu = false" />

    <main class="main-area">
      <section class="content">
        <RouterView />
      </section>
    </main>

    <el-dialog
      v-model="favoritesDialog"
      :title="t('shell.favoritesDialog')"
      width="min(880px, calc(100vw - 24px))"
      class="favorites-dialog"
      :close-on-click-modal="!savingFavorites"
      :close-on-press-escape="!savingFavorites"
    >
      <p class="favorites-intro">
        {{ t('shell.favoritesIntro', { count: favoriteLimit }) }}
      </p>
      <div class="favorites-editor">
        <section class="selected-favorites" :aria-label="t('shell.selectedFavorites')">
          <header>
            <b>{{ t('shell.selected') }}</b>
            <span>{{ draftFavoriteIds.length }}/{{ favoriteLimit }}</span>
          </header>
          <div v-if="!draftFavoriteIds.length" class="favorites-empty">
            {{ t('shell.favoritesEmpty') }}
          </div>
          <div
            v-for="(id, index) in draftFavoriteIds"
            :key="id"
            class="favorite-sort-row"
            draggable="true"
            @dragstart="draggedFavoriteId = id"
            @dragend="draggedFavoriteId = ''"
            @dragover.prevent
            @drop.prevent="dropDraftFavorite(id)"
          >
            <span class="drag-handle" aria-hidden="true">⋮⋮</span>
            <span>{{ allNavigationItems.find(item => navigationItemId(item) === id)?.label ?? id }}</span>
            <div class="favorite-row-actions">
              <button type="button" :disabled="index === 0" :aria-label="t('shell.moveUp')" @click="moveDraftFavorite(id, -1)">↑</button>
              <button type="button" :disabled="index === draftFavoriteIds.length - 1" :aria-label="t('shell.moveDown')" @click="moveDraftFavorite(id, 1)">↓</button>
              <button type="button" :aria-label="t('shell.remove')" @click="draftFavoriteIds.splice(index, 1)">×</button>
            </div>
          </div>
        </section>

        <section class="available-favorites" :aria-label="t('shell.availableFavorites')">
          <header><b>{{ t('shell.allFeatures') }}</b><span>{{ t('shell.grouped') }}</span></header>
          <div v-for="group in availableNavigationGroups" :key="group.key" class="favorite-option-group">
            <strong>{{ group.label }}</strong>
            <div>
              <button
                v-for="item in group.items"
                :key="navigationItemId(item)"
                type="button"
                class="favorite-option"
                :class="{ 'is-selected': draftFavoriteIds.includes(navigationItemId(item)) }"
                @click="toggleDraftFavorite(item)"
              >
                <span>{{ draftFavoriteIds.includes(navigationItemId(item)) ? '★' : '☆' }}</span>
                {{ item.label }}
              </button>
            </div>
          </div>
        </section>
      </div>
      <template #footer>
        <el-button :disabled="savingFavorites" @click="resetFavorites">{{ t('shell.restoreDefaults') }}</el-button>
        <el-button :disabled="savingFavorites" @click="favoritesDialog = false">{{ t('shell.cancel') }}</el-button>
        <el-button type="primary" :loading="savingFavorites" @click="saveFavorites()">{{ t('shell.saveFavorites') }}</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.page-title-row { display: flex; align-items: center; gap: 7px; }
.favorite-page-button { border: 0; background: transparent; color: rgba(255, 255, 255, .7); cursor: pointer; font-size: 19px; line-height: 1; padding: 2px; }
.favorite-page-button:hover, .favorite-page-button.is-favorite { color: #ffd36a; }
.favorite-page-button:disabled { cursor: wait; color: #aeb9d8; }
.favorites-intro { margin: -4px 0 16px; color:var(--muted); font-size: 13px; }
.favorites-editor { display: grid; grid-template-columns: minmax(260px, .85fr) minmax(360px, 1.35fr); gap: 18px; min-height: 390px; }
.selected-favorites, .available-favorites { border: 1px solid #dfe6ee; border-radius: var(--radius-xl); padding: 14px; min-width: 0; }
.selected-favorites > header, .available-favorites > header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 12px; }
.selected-favorites > header span, .available-favorites > header span { color:var(--muted); font-size: 12px; }
.favorites-empty { border: 1px dashed #ccd6e0; border-radius: var(--radius-control); color:var(--muted); padding: 28px 14px; text-align: center; }
.favorite-sort-row { align-items: center; background: var(--surface-muted); border: 1px solid transparent; border-radius: var(--radius-control); cursor: grab; display: grid; gap: 8px; grid-template-columns: 20px 1fr auto; margin-bottom: 7px; padding: 8px 9px; }
.favorite-sort-row:hover { border-color: #a8b9d8; }
.drag-handle { color: #8a99aa; letter-spacing: -3px; }
.favorite-row-actions { display: flex; gap: 3px; }
.favorite-row-actions button { background: white; border: 1px solid #d6dee8; border-radius: var(--radius-sm); cursor: pointer; height: 25px; min-width: 25px; }
.favorite-row-actions button:disabled { cursor: not-allowed; color: var(--muted); background: var(--surface-muted); border-color: var(--line); }
.favorite-option-group { border-top: 1px solid var(--line); padding: 11px 0; }
.favorite-option-group:first-of-type { border-top: 0; padding-top: 0; }
.favorite-option-group > strong { color: #526174; display: block; font-size: 12px; margin-bottom: 7px; }
.favorite-option-group > div { display: flex; flex-wrap: wrap; gap: 6px; }
.favorite-option { background: var(--surface-muted); border: 1px solid #dfe6ee; border-radius: 999px; color: var(--text-secondary); cursor: pointer; padding: 6px 10px; }
.favorite-option span { color: var(--muted); margin-right: 3px; }
.favorite-option.is-selected { background: var(--selection-surface); border-color: var(--selection-border); color: var(--indigo); }
.favorite-option.is-selected span { color: #e5a629; }
.available-favorites { max-height: 520px; overflow-y: auto; }
@media (max-width: 720px) {
  .favorites-editor { grid-template-columns: 1fr; }
  .available-favorites { max-height: none; }
}
</style>
