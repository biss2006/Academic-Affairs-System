<script setup lang="ts">
import StudentAttendanceArchive from "../components/StudentAttendanceArchive.vue";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { Capacitor } from "@capacitor/core";
import {
  CapacitorBarcodeScanner,
  CapacitorBarcodeScannerCameraDirection,
  CapacitorBarcodeScannerScanOrientation,
  CapacitorBarcodeScannerTypeHint,
} from "@capacitor/barcode-scanner";
import { Geolocation } from "@capacitor/geolocation";
import { onMounted, ref } from "vue";
import { formatServerTime, useCheckInClock } from "../composables/useCheckInClock";
import { useRoute, useRouter } from "vue-router";
import {
  Camera,
  Check,
  Clock,
  Location,
  Refresh,
} from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";

const route = useRoute();
const router = useRouter();
const isNativeApp = Capacitor.isNativePlatform();
const attendanceDeviceId = getOrCreateAttendanceDeviceId();
const attendanceDevicePlatform = Capacitor.getPlatform();
const records = ref<any[]>([]);
const openActivities = ref<any[]>([]);
const scannedActivity = ref<any>(null);
const loading = ref(false);
const scanLoading = ref(false);
const nativeScanLoading = ref(false);
const checkInTargetId = ref("");
const { remainingTime } = useCheckInClock();
function getOrCreateAttendanceDeviceId() {
  const storageKey = "jiaowu_attendance_device_id";
  const existing = localStorage.getItem(storageKey);
  if (existing) return existing;
  const created =
    typeof crypto.randomUUID === "function"
      ? crypto.randomUUID()
      : `${Date.now().toString(36)}-${crypto.getRandomValues(new Uint32Array(4)).join("-")}`;
  localStorage.setItem(storageKey, created);
  return created;
}

function deviceAuditPayload() {
  return {
    deviceId: attendanceDeviceId,
    devicePlatform: attendanceDevicePlatform,
  };
}
async function load() {
  loading.value = true;
  try {
    const [recordResponse, activityResponse] = await Promise.all([
      http.get("/attendance/my-records"),
      http.get("/attendance/open-check-ins"),
    ]);
    records.value = recordResponse.data;
    openActivities.value = activityResponse.data;
    const token =
      typeof route.query.token === "string" ? route.query.token : "";
    if (token) await loadScannedActivity(token);
    else scannedActivity.value = null;
  } catch (e) {
    ElMessage.error(apiErrorMessage(e));
  } finally {
    loading.value = false;
  }
}

async function loadScannedActivity(token: string) {
  scanLoading.value = true;
  try {
    scannedActivity.value = (
      await http.get("/attendance/check-in-info", { params: { token } })
    ).data;
  } catch (error: any) {
    scannedActivity.value = null;
    if (error?.response?.status === 404) {
      ElMessage.error(
        t("attendanceBatch.theCheckInCodeIsInvalidOrYouAreNotOnTheClassRoster"),
      );
    } else {
      ElMessage.error(apiErrorMessage(error));
    }
  } finally {
    scanLoading.value = false;
  }
}

function extractCheckInToken(value: string) {
  const scannedValue = value.trim();
  const isToken = (token: string) => /^[a-z\d._-]{20,64}$/i.test(token);
  if (isToken(scannedValue)) return scannedValue;

  try {
    const scannedUrl = new URL(scannedValue);
    const token = scannedUrl.searchParams.get("token");
    if (token && isToken(token)) return token;

    const hashQuery = scannedUrl.hash.includes("?")
      ? scannedUrl.hash.slice(scannedUrl.hash.indexOf("?"))
      : "";
    const hashToken = new URLSearchParams(hashQuery).get("token");
    if (hashToken && isToken(hashToken)) return hashToken;
  } catch {
    // 不是网址时继续按签到参数格式解析。
  }

  const queryToken = /(?:[?&]token=)([^&#]+)/i.exec(scannedValue)?.[1];
  if (!queryToken) return "";
  try {
    const decodedToken = decodeURIComponent(queryToken);
    return isToken(decodedToken) ? decodedToken : "";
  } catch {
    return "";
  }
}

async function scanCheckInCode() {
  nativeScanLoading.value = true;
  try {
    const result = await CapacitorBarcodeScanner.scanBarcode({
      hint: CapacitorBarcodeScannerTypeHint.QR_CODE,
      scanInstructions: t(
        "studentAttendanceExtra.scanTheClassroomCheckInQRCodeShownByTheTeacher",
      ),
      cameraDirection: CapacitorBarcodeScannerCameraDirection.BACK,
      scanOrientation: CapacitorBarcodeScannerScanOrientation.ADAPTIVE,
      cancelButtonAccessibilityLabel: t("studentAttendanceExtra.cancelScan"),
      torchButtonOnAccessibilityLabel: t(
        "studentAttendanceExtra.turnOffFlashlight",
      ),
      torchButtonOffAccessibilityLabel: t(
        "studentAttendanceExtra.turnOnFlashlight",
      ),
    });
    const token = extractCheckInToken(result.ScanResult);
    if (!token) {
      ElMessage.warning(
        t("attendanceBatch.thisIsNotAValidClassroomCheckInQRCode"),
      );
      return;
    }
    await router.replace({ path: route.path, query: { token } });
    await loadScannedActivity(token);
  } catch (error: any) {
    const message = String(error?.message ?? error ?? "");
    if (!/cancel/i.test(message)) {
      ElMessage.error(
        t(
          "attendanceBatch.unableToStartScanningAllowCameraAccessForTheAppInSystemSettings",
        ),
      );
    }
  } finally {
    nativeScanLoading.value = false;
  }
}

function remainingLabel(activity: { checkInEndsAt?: string }) {
  if (!activity?.checkInEndsAt) return "";
  const time = remainingTime(activity.checkInEndsAt);
  return time
    ? t("studentAttendanceExtra.endsInMinutesMSecondsS", time)
    : t("studentAttendanceExtra.checkInEnded");
}

async function confirmQrCheckIn() {
  const token = typeof route.query.token === "string" ? route.query.token : "";
  if (!token || !scannedActivity.value) return;
  checkInTargetId.value = scannedActivity.value.sheetId;
  try {
    const { data } = await http.post("/attendance/check-in", {
      token,
      ...deviceAuditPayload(),
    });
    ElMessage.success(
      data.alreadyCheckedIn
        ? t("studentAttendanceExtra.youHaveAlreadyCheckedIn")
        : t("studentAttendanceExtra.checkInSuccessful"),
    );
    await router.replace({ path: route.path, query: {} });
    await load();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    checkInTargetId.value = "";
  }
}

async function captureLocation() {
  if (isNativeApp) {
    let permission = await Geolocation.checkPermissions();
    if (permission.location !== "granted") {
      permission = await Geolocation.requestPermissions({
        permissions: ["location"],
      });
    }
    if (permission.location !== "granted") {
      throw Object.assign(new Error("permission denied"), { code: 1 });
    }
    return await Geolocation.getCurrentPosition({
      enableHighAccuracy: true,
      timeout: 12000,
      maximumAge: 0,
    });
  }
  if (!navigator.geolocation) throw new Error("unsupported");
  return await new Promise<GeolocationPosition>((resolve, reject) => {
    navigator.geolocation.getCurrentPosition(resolve, reject, {
      enableHighAccuracy: true,
      timeout: 12000,
      maximumAge: 0,
    });
  });
}

async function locationCheckIn(activity: any) {
  checkInTargetId.value = activity.sheetId;
  try {
    const position = await captureLocation();
    const { data } = await http.post("/attendance/check-in", {
      attendanceSheetId: activity.sheetId,
      latitude: position.coords.latitude,
      longitude: position.coords.longitude,
      accuracyMeters: position.coords.accuracy,
      ...deviceAuditPayload(),
    });
    ElMessage.success(
      data.alreadyCheckedIn
        ? t("studentAttendanceExtra.youHaveAlreadyCheckedIn")
        : data.checkInDistanceMeters == null
          ? t("studentAttendanceExtra.checkInSuccessful")
          : t(
              "studentAttendanceExtra.checkInSuccessfulApproximatelyDistanceMFromTheCheckInPoint",
              { distance: Math.round(data.checkInDistanceMeters) },
            ),
    );
    await load();
  } catch (error: any) {
    if (!error?.response) {
      const message =
        error?.code === 1
          ? isNativeApp
            ? t(
                "studentAttendanceExtra.locationPermissionDeniedAllowPreciseLocationAccessInSystemSettings",
              )
            : t(
                "studentAttendanceExtra.locationPermissionDeniedAllowThisSiteToAccessYourLocationInTheBrowser",
              )
          : error?.code === 3
            ? t(
                "studentAttendanceExtra.locationRequestTimedOutMoveToAnAreaWithABetterSignalAndTryAgain",
              )
            : t(
                "studentAttendanceExtra.unableToGetYourLocationCheckYourPhoneSLocationServicesAndTryAgain",
              );
      ElMessage.error(message);
    } else {
      ElMessage.error(apiErrorMessage(error));
    }
  } finally {
    checkInTargetId.value = "";
  }
}

onMounted(load);
</script>

<template>
  <div class="page-stack att-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.attendanceRecord') }}</span>
        <h2>{{ t("attendanceBatch.myAttendance") }}</h2>
        <p>
          {{
            t(
              "attendanceBatch.checkInByQRCodeOrLocationAndViewSubmittedAttendanceRecords",
            )
          }}
        </p>
      </div>
      <div class="intro-actions">
        <el-button
          v-if="isNativeApp"
          type="primary"
          :icon="Camera"
          :loading="nativeScanLoading"
          @click="scanCheckInCode"
          >{{ t("attendanceBatch.qrCheckIn") }}</el-button
        >
        <el-button :icon="Refresh" @click="load">{{
          t("businessLabels.refresh")
        }}</el-button>
      </div>
    </section>

    <section
      v-if="route.query.token || openActivities.length"
      v-loading="loading || scanLoading"
      class="check-in-board"
    >
      <header>
        <div>
          <span>{{ t('displayLabels.liveCheckIn') }}</span>
          <strong>{{ t("attendanceBatch.awaitingCheckIn") }}</strong>
        </div>
        <small>{{
          t(
            "attendanceBatch.theServerChecksTheClassRosterValidTimeAndPermittedLocation",
          )
        }}</small>
      </header>

      <article v-if="scannedActivity" class="scan-ticket">
        <div class="ticket-mark">
          <el-icon><Check /></el-icon>
        </div>
        <div class="ticket-course">
          <span
            >{{ scannedActivity.courseCode }} ·
            {{ scannedActivity.taskNumber }}</span
          >
          <strong>{{ scannedActivity.courseName }}</strong>
          <p>
            {{ scannedActivity.sheetName }} ·
            {{ t("studentAttendanceExtra.qrCheckIn") }}
          </p>
        </div>
        <div class="ticket-time">
          <Clock />
          <b>{{ remainingLabel(scannedActivity) }}</b>
          <small v-if="scannedActivity.checkInAt">
            {{
              t("studentAttendanceExtra.checkedInAtTime", {
                time: formatServerTime(scannedActivity.checkInAt),
              })
            }}
          </small>
          <small v-else>{{
            t("attendanceBatch.confirmTheClassDetailsBeforeCheckingIn")
          }}</small>
        </div>
        <el-button
          type="primary"
          size="large"
          :disabled="
            !scannedActivity.isOpen || Boolean(scannedActivity.checkInAt)
          "
          :loading="checkInTargetId === scannedActivity.sheetId"
          @click="confirmQrCheckIn"
          >{{
            scannedActivity.checkInAt
              ? t("studentAttendanceExtra.checkedIn")
              : scannedActivity.isOpen
                ? t("studentAttendanceExtra.confirmCheckIn")
                : t("studentAttendanceExtra.checkInEnded")
          }}</el-button
        >
      </article>

      <div v-if="openActivities.length" class="location-list">
        <article v-for="activity in openActivities" :key="activity.sheetId">
          <div class="location-pin"><Location /></div>
          <div>
            <span>{{ activity.courseCode }} · {{ activity.taskNumber }}</span>
            <strong>{{ activity.courseName }}</strong>
            <p>
              {{ activity.sheetName }} ·
              {{
                t("studentAttendanceExtra.withinRadiusM", {
                  radius: activity.locationRadiusMeters,
                })
              }}
            </p>
          </div>
          <div class="location-clock">
            <b>{{ remainingLabel(activity) }}</b>
            <small v-if="activity.checkInAt">
              {{
                t("studentAttendanceExtra.checkedInAtTime", {
                  time: formatServerTime(activity.checkInAt),
                })
              }}
            </small>
            <small v-else>{{
              t(
                "attendanceBatch.yourCurrentLocationWillBeObtainedOnceForThisCheckIn",
              )
            }}</small>
          </div>
          <el-button
            type="primary"
            plain
            :disabled="Boolean(activity.checkInAt)"
            :loading="checkInTargetId === activity.sheetId"
            @click="locationCheckIn(activity)"
            >{{
              activity.checkInAt
                ? t("studentAttendanceExtra.checkedIn")
                : t("studentAttendanceExtra.checkInWithLocation")
            }}</el-button
          >
        </article>
      </div>
    </section>

    <StudentAttendanceArchive :records="records" :loading="loading" @refresh="load" />
  </div>
</template>

<style scoped>
.intro-actions {
  display: flex;
  align-items: center;
  gap: 8px;
}
.check-in-board {
  border: 1px solid #cdd9e5;
  background: #f6f9fc;
}
.check-in-board > header {
  min-height: 58px;
  padding: 10px 16px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 14px;
  color: white;
  background: #17395e;
}
.check-in-board > header > div {
  display: grid;
}
.check-in-board > header span {
  color: #6de0c0;
  font-size: 9px;
  font-weight: 800;
  letter-spacing: 0.14em;
}
.check-in-board > header strong {
  font-size: 17px;
}
.check-in-board > header small {
  font-size: 10px;
  opacity: 0.72;
}
.scan-ticket {
  margin: 14px;
  padding: 16px;
  display: grid;
  grid-template-columns: 44px minmax(180px, 1fr) minmax(150px, 0.7fr) auto;
  align-items: center;
  gap: 14px;
  border-left: 4px solid #2d8975;
  background: white;
  box-shadow: 0 4px 14px rgba(23, 43, 77, 0.07);
}
.ticket-mark {
  width: 42px;
  height: 42px;
  display: grid;
  place-items: center;
  color: #247261;
  font-size: 23px;
  background: #e8f5ef;
}
.ticket-course,
.ticket-time {
  display: grid;
  gap: 2px;
}
.ticket-course span,
.location-list article > div:nth-child(2) > span {
  color: #176b87;
  font:
    700 10px/1.2 Consolas,
    monospace;
}
.ticket-course strong,
.location-list article strong {
  color:var(--ink);
  font-size: 15px;
}
.ticket-course p,
.location-list article p {
  margin: 0;
  color: var(--muted);
  font-size: 10px;
}
.ticket-time {
  grid-template-columns: 16px minmax(0, 1fr);
}
.ticket-time svg {
  width: 14px;
  color: #176b87;
}
.ticket-time b {
  color: var(--text-secondary);
  font-size: 12px;
}
.ticket-time small {
  grid-column: 2;
  color: var(--muted);
  font-size: 9px;
}
.location-list {
  border-top: 1px solid var(--line);
}
.location-list article {
  padding: 13px 16px;
  display: grid;
  grid-template-columns: 38px minmax(180px, 1fr) minmax(160px, 0.7fr) auto;
  align-items: center;
  gap: 12px;
  border-bottom: 1px solid var(--line);
  background: white;
}
.location-list article:last-child {
  border-bottom: none;
}
.location-pin {
  width: 34px;
  height: 34px;
  display: grid;
  place-items: center;
  color: #176b87;
  background: #e9f3f5;
}
.location-pin svg {
  width: 19px;
}
.location-list article > div:nth-child(2) {
  display: grid;
  gap: 2px;
}
.location-clock {
  display: grid;
  gap: 2px;
}
.location-clock b {
  color: #247261;
  font-size: 11px;
}
.location-clock small {
  color: var(--muted);
  font-size: 9px;
}
@media (max-width: 720px) {
  .check-in-board > header {
    align-items: flex-start;
    flex-direction: column;
  }
  .scan-ticket,
  .location-list article {
    grid-template-columns: 38px minmax(0, 1fr);
  }
  .ticket-time,
  .location-clock,
  .scan-ticket > .el-button,
  .location-list article > .el-button {
    grid-column: 1 / -1;
  }
  .scan-ticket > .el-button,
  .location-list article > .el-button {
    width: 100%;
  }
  .ticket-time {
    grid-template-columns: 16px minmax(0, 1fr);
  }
}
</style>
