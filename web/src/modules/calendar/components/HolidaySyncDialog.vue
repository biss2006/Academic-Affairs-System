<script setup lang="ts">
import { ref, watch } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
interface HolidayPreview {
  name: string;
  date: string;
  isOffDay: boolean;
}

const { t } = useI18n();
const props = defineProps<{ termId: string }>();
const emit = defineEmits<{ synced: [] }>();
const holidayDialogVisible = ref(false);
const holidayLoading = ref(false);
const holidayDays = ref<HolidayPreview[]>([]);
const holidayYear = ref(new Date().getFullYear());
const syncing = ref(false);
let request = 0;

watch(holidayYear, () => {
  request++;
  holidayDays.value = [];
  holidayLoading.value = false;
}, { flush: "sync" });

async function previewHolidays() {
  if (!holidayYear.value || syncing.value) return;
  const current = ++request;
  holidayLoading.value = true;
  holidayDays.value = [];
  try {
    const { data } = await http.get<{ days: HolidayPreview[] }>(
      `/academic-calendar/holidays/${holidayYear.value}`,
    );
    if (current === request) holidayDays.value = data.days;
  } catch (error) {
    if (current === request) ElMessage.error(apiErrorMessage(error));
  } finally {
    if (current === request) holidayLoading.value = false;
  }
}

function open() {
  holidayDialogVisible.value = true;
  void previewHolidays();
}

async function syncHolidays() {
  if (syncing.value || !holidayDays.value.length) return;
  const academicTermId = props.termId;
  const year = holidayYear.value;
  if (!academicTermId) return ElMessage.warning(t("calendar.messages.selectTerm"));
  syncing.value = true;
  try {
    await ElMessageBox.confirm(
      t("calendar.messages.syncConfirm", { year }),
      t("calendar.sync.title"),
      { type: "warning", confirmButtonText: t("calendar.sync.confirm") },
    );
    const { data } = await http.put("/academic-calendar/holidays/sync", { academicTermId, year });
    ElMessage.success(t("calendar.messages.synced", { count: data.syncedCount, days: data.sourceDayCount }));
    holidayDialogVisible.value = false;
    emit("synced");
  } catch (error) {
    if (error !== "cancel" && error !== "close") ElMessage.error(apiErrorMessage(error));
  } finally {
    syncing.value = false;
  }
}

defineExpose({ open });
</script>

<template>
  <el-dialog
    v-model="holidayDialogVisible"
    :title="t('calendar.sync.title')"
    width="620px"
    destroy-on-close
  >
    <p class="holiday-sync-intro">
      {{ t('calendar.sync.intro') }}
    </p>
    <div class="holiday-sync-controls">
      <el-input-number
        v-model="holidayYear" :disabled="syncing"
        :min="2000"
        :max="2100"
        controls-position="right"
      />
      <el-button :loading="holidayLoading" :disabled="syncing" @click="previewHolidays"
        >{{ t('calendar.sync.preview') }}</el-button
      >
    </div>
    <div v-loading="holidayLoading" class="holiday-preview">
      <el-empty
        v-if="!holidayDays.length"
        :image-size="50"
        :description="t('calendar.sync.previewHint')"
      />
      <div v-else class="holiday-preview-list">
        <span
          v-for="item in holidayDays"
          :key="`${item.date}-${item.name}`"
          :class="{ workday: !item.isOffDay }"
        >
          <b>{{ item.date }}</b
          >{{ item.name }} · {{ item.isOffDay ? t('calendar.sync.dayOff') : t('calendar.sync.workday') }}
        </span>
      </div>
    </div>
    <template #footer>
      <el-button @click="holidayDialogVisible = false">{{ t('calendar.cancel') }}</el-button>
      <el-button
        type="primary"
        :loading="holidayLoading"
        :disabled="!holidayDays.length || syncing"
        @click="syncHolidays"
        >{{ t('calendar.sync.submit') }}</el-button
      >
    </template>
  </el-dialog>
</template>

<style scoped>
.holiday-sync-intro {
  margin: 0 0 16px;
  color: #60798a;
  line-height: 1.65;
}
.holiday-sync-controls {
  display: flex;
  align-items: center;
  gap: 10px;
}
.holiday-preview {
  min-height: 130px;
  margin-top: 14px;
  padding: 10px;
  border: 1px solid #e1eaed;
  background: var(--surface-muted);
}
.holiday-preview-list {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
.holiday-preview-list span {
  padding: 5px 7px;
  color: #9c3439;
  border-left: 2px solid #c24348;
  background: #fff1f1;
  font-size: 12px;
}
.holiday-preview-list span.workday {
  color: #835d20;
  border-left-color: #c08831;
  background: #fff7e9;
}
.holiday-preview-list b {
  margin-right: 5px;
  font:
    700 11px ui-monospace,
    monospace;
}
</style>
