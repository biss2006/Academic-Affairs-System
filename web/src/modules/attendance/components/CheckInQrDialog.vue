<script setup lang="ts">
import { useI18n } from "vue-i18n";
import * as QRCode from "qrcode";
import http, { apiErrorMessage } from "../../../api/http";
import { ElMessage } from "element-plus";
import { onUnmounted, ref, watch } from "vue";
import { serverUtcTime } from "../composables/useCheckInClock";

const { t } = useI18n();
const props = defineProps<{
  sheet?: { id: string; courseCode: string; taskNumber: string; name: string; courseName: string };
  open: boolean;
  now: number;
}>();
const emit = defineEmits<{ end: [] }>();
const qrDialog = ref(false);
const qrDataUrl = ref("");
const qrChallengeExpiresAt = ref(0);
const refreshInterval = 10_000;
let timer: number | undefined;
let request: AbortController | undefined;

function stop() {
  window.clearTimeout(timer);
  request?.abort();
}

async function refreshQrCode(initial: boolean) {
  const sheet = props.sheet;
  if (!sheet || !props.open) return;
  const controller = new AbortController();
  const { signal } = controller;
  request = controller;
  try {
    const { data } = await http.get(
      `/attendance/sheets/${sheet.id}/qr-challenge`, { signal },
    );
    if (signal.aborted || !props.open) return;
    const publicBase =
      import.meta.env.VITE_PUBLIC_BASE_URL ?? window.location.origin;
    const url = `${publicBase}/my-attendance?token=${encodeURIComponent(data.token)}`;
    const image = await QRCode.toDataURL(url, {
      width: 360,
      margin: 2,
      errorCorrectionLevel: "M",
      color: { dark: "#172b4d", light: "#ffffff" },
    });
    if (signal.aborted || !props.open) return;
    qrDataUrl.value = image;
    qrChallengeExpiresAt.value = serverUtcTime(data.expiresAt);
    qrDialog.value = true;
  } catch (error) {
    if (!signal.aborted && initial) ElMessage.error(apiErrorMessage(error));
  }
  if (!signal.aborted && qrDialog.value && props.open)
    timer = window.setTimeout(() => refreshQrCode(false), refreshInterval);
}

function close() {
  stop();
  qrDialog.value = false;
}

async function show() {
  stop();
  await refreshQrCode(true);
}

watch(() => props.sheet?.id, close);
watch(() => props.open, (open) => { if (!open) stop(); });
watch(qrDialog, (visible) => { if (!visible) stop(); });
onUnmounted(stop);
defineExpose({ show, close });

function qrChallengeRemainingLabel() {
  const seconds = Math.max(
    0,
    Math.ceil((qrChallengeExpiresAt.value - props.now) / 1000),
  );
  return t("teacherAttendanceScript.validSeconds", { seconds });
}

</script>

<template>
  <el-dialog
    v-model="qrDialog"
    class="qr-dialog"
    :title="t('batchBusiness.classroomQRCheckIn')"
    width="520px"
    align-center
  >
    <div v-if="sheet" class="qr-stage">
      <div class="qr-course">
        <span
          >{{ sheet.courseCode }} ·
          {{ sheet.taskNumber }}</span
        >
        <strong>{{ sheet.name }}</strong>
        <small>{{ sheet.courseName }}</small>
      </div>
      <img
        :src="qrDataUrl"
        :alt="t('batchBusiness.classroomCheckInQRCode')"
      />
      <div
        class="qr-status"
        :class="{ ended: !open }"
      >
        <span />
        {{
          open
            ? t("teacherAttendanceTemplate.dynamicQRCodeRemaining", {
                remaining: qrChallengeRemainingLabel(),
              })
            : t("teacherAttendanceTemplate.thisCheckInHasEnded")
        }}
      </div>
      <p>
        {{
          t(
            "teacherAttendanceTemplate.theQRCodeRefreshesEvery10SecondsExpiredScreenshotsAndOldLinksCannotBeUsed",
          )
        }}
      </p>
    </div>
    <template #footer>
      <el-button
        v-if="sheet && open"
        type="warning"
        plain
        @click="emit('end')"
        >{{ t("teacherAttendanceTemplate.endCheckInEarly") }}</el-button
      >
      <el-button type="primary" @click="qrDialog = false">{{
        t("teacherAttendanceTemplate.done")
      }}</el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.qr-status > span {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: #94a3b8;
}
.qr-status:not(.ended) > span {
  background: #4fe0b1;
  box-shadow: 0 0 0 4px rgba(79, 224, 177, 0.14);
}
.qr-stage {
  display: grid;
  justify-items: center;
  gap: 11px;
  text-align: center;
}
.qr-course {
  display: grid;
  gap: 2px;
}
.qr-course span {
  color: #176b87;
  font:
    700 10px/1.2 Consolas,
    monospace;
}
.qr-course strong {
  color:var(--ink);
  font-size: 20px;
}
.qr-course small {
  color: var(--muted);
}
.qr-stage > img {
  width: min(340px, 78vw);
  aspect-ratio: 1;
  border: 10px solid white;
  box-shadow:
    0 0 0 1px #d8dee7,
    0 12px 32px rgba(23, 43, 77, 0.12);
}
.qr-status {
  display: flex;
  align-items: center;
  gap: 8px;
  color: #247261;
  font-size: 12px;
  font-weight: 800;
}
.qr-status.ended {
  color:var(--muted);
}
.qr-stage > p {
  margin: 0;
  color: var(--muted);
  font-size: 11px;
}
.qr-stage :deep(.el-input) {
  width: 100%;
}
</style>
