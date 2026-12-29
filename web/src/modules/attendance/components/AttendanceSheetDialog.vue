<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { ref, onBeforeUnmount } from "vue";
import { Check, Grid, Location } from "@element-plus/icons-vue";
import http, { apiErrorMessage } from "../../../api/http";
import { Capacitor } from "@capacitor/core";
import { Geolocation } from "@capacitor/geolocation";

const { t } = useI18n();
const props = defineProps<{ taskId: string }>();
const emit = defineEmits<{ created: [sheet: { id: string; checkInMethod: string }] }>();
const createDialog = ref(false);
const createSubmitting = ref(false);
const teacherLocationLoading = ref(false);
const isNativeApp = Capacitor.isNativePlatform();
const createForm = ref({
  name: "",
  attendanceDate: "",
  periodCount: 1,
  checkInMethod: "Manual",
  checkInDurationMinutes: 15,
  targetLatitude: null as number | null,
  targetLongitude: null as number | null,
  locationRadiusMeters: 100,
  locationAccuracyMeters: null as number | null,
});
function openCreate() {
  createForm.value = {
    name: "",
    attendanceDate: new Date().toISOString().slice(0, 10),
    periodCount: 1,
    checkInMethod: "Manual",
    checkInDurationMinutes: 15,
    targetLatitude: null,
    targetLongitude: null,
    locationRadiusMeters: 100,
    locationAccuracyMeters: null,
  };
  createDialog.value = true;
}

onBeforeUnmount(() => { createDialog.value = false; });

async function captureTeacherLocation() {
  const form = createForm.value;
  const current = () => createDialog.value && createForm.value === form && form.checkInMethod === "Location";
  if (isNativeApp) {
    teacherLocationLoading.value = true;
    try {
      let permission = await Geolocation.checkPermissions();
      if (permission.location !== "granted") {
        permission = await Geolocation.requestPermissions({
          permissions: ["location"],
        });
      }
      if (permission.location !== "granted") {
        throw Object.assign(new Error("permission denied"), { code: 1 });
      }
      const position = await Geolocation.getCurrentPosition({
        enableHighAccuracy: true,
        timeout: 12000,
        maximumAge: 0,
      });
      if (!current()) return false;
      applyTeacherLocation(position);
      return true;
    } catch (error: any) {
      const message =
        error?.code === 1
          ? t(
              "teacherAttendanceScript.locationAccessWasDeniedAllowPreciseLocationForThisAppInSystemSettings",
            )
          : t(
              "teacherAttendanceScript.locationIsUnavailableCheckYourPhoneSLocationServicesAndTryAgain",
            );
      ElMessage.error(message);
      return false;
    } finally {
      teacherLocationLoading.value = false;
    }
  }
  if (!navigator.geolocation) {
    ElMessage.error(
      t(
        "teacherAttendanceScript.locationIsUnavailableOnThisComputerUseTheTeacherMobileAppToStartLocationCheckIn",
      ),
    );
    return false;
  }
  teacherLocationLoading.value = true;
  try {
    const position = await new Promise<GeolocationPosition>(
      (resolve, reject) => {
        navigator.geolocation.getCurrentPosition(resolve, reject, {
          enableHighAccuracy: true,
          timeout: 12000,
          maximumAge: 0,
        });
      },
    );
    if (!current()) return false;
    applyTeacherLocation(position);
    return true;
  } catch (error: any) {
    const message =
      error?.code === 1
        ? t(
            "teacherAttendanceScript.locationAccessWasDeniedAllowThisSiteToUseLocationInYourBrowser",
          )
        : error?.code === 3
          ? t(
              "teacherAttendanceScript.locationRequestTimedOutMoveToALocationWithABetterSignalAndTryAgain",
            )
          : t(
              "teacherAttendanceScript.locationIsUnavailableCheckYourSystemLocationServices",
            );
    ElMessage.error(message);
    return false;
  } finally {
    teacherLocationLoading.value = false;
  }
}

function applyTeacherLocation(position: {
  coords: { latitude: number; longitude: number; accuracy: number };
}) {
  createForm.value.targetLatitude = Number(position.coords.latitude.toFixed(7));
  createForm.value.targetLongitude = Number(
    position.coords.longitude.toFixed(7),
  );
  createForm.value.locationAccuracyMeters = Math.round(
    position.coords.accuracy,
  );
  ElMessage.success(t("attendanceBatch.teacherPhoneLocationObtained"));
}

async function createSheet() {
  if (createSubmitting.value || teacherLocationLoading.value) return;
  if (!createForm.value.name.trim()) {
    ElMessage.warning(t("attendanceBatch.enterAnAttendanceSheetName"));
    return;
  }
  if (
    createForm.value.checkInMethod === "Location" &&
    (createForm.value.targetLatitude === null ||
      createForm.value.targetLongitude === null) &&
    !(await captureTeacherLocation())
  )
    return;
  createSubmitting.value = true;
  try {
    const { data } = await http.post("/attendance/sheets", {
      teachingTaskId: props.taskId,
      name: createForm.value.name,
      attendanceDate: new Date(createForm.value.attendanceDate).toISOString(),
      periodCount: createForm.value.periodCount,
      checkInMethod: createForm.value.checkInMethod,
      checkInDurationMinutes:
        createForm.value.checkInMethod === "Manual"
          ? null
          : createForm.value.checkInDurationMinutes,
      targetLatitude:
        createForm.value.checkInMethod === "Location"
          ? createForm.value.targetLatitude
          : null,
      targetLongitude:
        createForm.value.checkInMethod === "Location"
          ? createForm.value.targetLongitude
          : null,
      locationRadiusMeters:
        createForm.value.checkInMethod === "Location"
          ? createForm.value.locationRadiusMeters
          : null,
    });
    createDialog.value = false;
    ElMessage.success(
      createForm.value.checkInMethod === "Manual"
        ? t("teacherAttendanceScript.attendanceSheetCreated")
        : t("teacherAttendanceScript.checkInStarted"),
    );
    emit("created", data);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    createSubmitting.value = false;
  }
}

defineExpose({ open: openCreate });
</script>

<template>
  <el-dialog
    v-model="createDialog"
    :title="t('batchBusiness.startClassroomAttendance')"
    width="620px"
  >
    <el-form label-position="top">
      <el-form-item :label="t('batchBusiness.attendanceName')" required>
        <el-input
          v-model="createForm.name"
          :placeholder="
            t('teacherAttendanceTemplate.forExampleWeek3RollCall')
          "
          maxlength="120"
        />
      </el-form-item>
      <el-form-item :label="t('batchBusiness.attendanceDate')" required>
        <el-date-picker
          v-model="createForm.attendanceDate"
          value-format="YYYY-MM-DD"
          class="full-width"
        />
      </el-form-item>
      <el-form-item :label="t('examEligibility.periods')" required>
        <el-input-number v-model="createForm.periodCount" :min="1" :max="24" />
      </el-form-item>
      <el-form-item :label="t('batchBusiness.checkInMethod')" required>
        <div class="method-options">
          <button
            v-for="method in [
              {
                value: 'Manual',
                icon: Check,
                name: t('teacherAttendanceTemplate.teacherRollCall'),
                hint: t(
                  'teacherAttendanceTemplate.confirmIndividuallyChangesAreAllowed',
                ),
              },
              {
                value: 'QrCode',
                icon: Grid,
                name: t('teacherAttendanceTemplate.qrCheckIn'),
                hint: t(
                  'teacherAttendanceTemplate.displayAQRCodeForStudentsToSignIn',
                ),
              },
              {
                value: 'Location',
                icon: Location,
                name: t('teacherAttendanceTemplate.locationCheckIn'),
                hint: t(
                  'teacherAttendanceTemplate.checkInWithinTheSpecifiedRadius',
                ),
              },
            ]"
            :key="method.value"
            type="button"
            :class="{ active: createForm.checkInMethod === method.value }"
            @click="createForm.checkInMethod = method.value"
          >
            <el-icon><component :is="method.icon" /></el-icon>
            <b>{{ method.name }}</b>
            <span>{{ method.hint }}</span>
          </button>
        </div>
      </el-form-item>
      <div
        v-if="createForm.checkInMethod !== 'Manual'"
        class="online-settings"
      >
        <el-form-item :label="t('batchBusiness.checkInDuration')" required>
          <el-input-number
            v-model="createForm.checkInDurationMinutes"
            :min="1"
            :max="180"
            :step="5"
            controls-position="right"
          />
          <span class="field-unit">{{ t("workflowBatch.minutes") }}</span>
        </el-form-item>
        <template v-if="createForm.checkInMethod === 'Location'">
          <el-form-item :label="t('batchBusiness.validRadius')" required>
            <el-input-number
              v-model="createForm.locationRadiusMeters"
              :min="20"
              :max="1000"
              :step="10"
              controls-position="right"
            />
            <span class="field-unit">{{
              t("teacherAttendanceTemplate.m")
            }}</span>
          </el-form-item>
          <div class="location-anchor">
            <div>
              <Location />
              <p>
                <b>{{
                  t(
                    "teacherAttendanceTemplate.useTheTeacherSCurrentLocationAsTheCheckInPoint",
                  )
                }}</b>
                <span v-if="createForm.targetLatitude !== null">
                  {{
                    t(
                      "teacherAttendanceTemplate.locatedAccuracyApproximatelyAccuracyM",
                      { accuracy: createForm.locationAccuracyMeters },
                    )
                  }}
                </span>
                <span v-else>
                  {{
                    isNativeApp
                      ? t(
                          "teacherAttendanceTemplate.allowPreciseLocationAccessBeforeCreating",
                        )
                      : t(
                          "teacherAttendanceTemplate.ifThisComputerHasNoLocationServiceUseTheTeacherMobileApp",
                        )
                  }}
                </span>
              </p>
            </div>
            <el-button
              :loading="teacherLocationLoading"
              @click="captureTeacherLocation"
              >{{
                createForm.targetLatitude === null
                  ? t("teacherAttendanceTemplate.getLocation")
                  : t("teacherAttendanceTemplate.refreshLocation")
              }}</el-button
            >
          </div>
        </template>
      </div>
    </el-form>
    <template #footer>
      <el-button @click="createDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        :loading="createSubmitting"
        @click="createSheet"
        >{{
          createForm.checkInMethod === "Manual"
            ? t("teacherAttendanceTemplate.createAttendanceSheet")
            : t("teacherAttendanceTemplate.startCheckInNow")
        }}</el-button
      >
    </template>
  </el-dialog>
</template>

<style scoped>
.full-width {
  width: 100%;
}
.method-options {
  width: 100%;
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 8px;
}
.method-options > button {
  min-width: 0;
  padding: 13px 10px;
  display: grid;
  grid-template-columns: 28px minmax(0, 1fr);
  gap: 2px 7px;
  color: var(--indigo);
  text-align: left;
  border: 1px solid #d8dee7;
  background: white;
  cursor: pointer;
}
.method-options > button:hover {
  border-color: #87aeb9;
}
.method-options > button.active {
  color: var(--indigo);
  border-color: var(--selection-border);
  box-shadow: inset 0 -3px var(--selection-border);
  background: var(--selection-surface);
}
.method-options .el-icon {
  grid-row: 1 / 3;
  width: 28px;
  height: 28px;
  color: #176b87;
  font-size: 19px;
  background: #e7f2f4;
}
.method-options b {
  font-size: 12px;
}
.method-options span {
  overflow: hidden;
  color: var(--text-subtle);
  font-size: 9px;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.online-settings {
  padding: 13px 15px;
  display: grid;
  grid-template-columns: repeat(2, 1fr);
  gap: 0 16px;
  border: 1px solid var(--line);
  background: var(--surface-muted);
}
.online-settings :deep(.el-form-item) {
  margin-bottom: 10px;
}
.field-unit {
  margin-left: 8px;
  color: var(--muted);
  font-size: 11px;
}
.location-anchor {
  grid-column: 1 / -1;
  padding-top: 10px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 14px;
  border-top: 1px solid var(--line);
}
.location-anchor > div {
  min-width: 0;
  display: flex;
  align-items: center;
  gap: 9px;
}
.location-anchor svg {
  width: 22px;
  color: #176b87;
  flex: 0 0 auto;
}
.location-anchor p {
  margin: 0;
  display: grid;
}
.location-anchor b {
  color: var(--text-secondary);
  font-size: 11px;
}
.location-anchor span {
  color: var(--muted);
  font-size: 9px;
}
@media (max-width: 720px) {
  .method-options {
    grid-template-columns: 1fr;
  }
  .method-options > button {
    grid-template-columns: 32px minmax(0, 1fr);
  }
  .online-settings {
    grid-template-columns: 1fr;
  }
  .location-anchor {
    align-items: flex-start;
  }
}
</style>
