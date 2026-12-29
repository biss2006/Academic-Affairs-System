<script setup lang="ts">
import { reactive, ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http from "../../../api/http";
import { enumCode } from "../enumCode";
import type { Building, Room } from "../types/housing";

const props = defineProps<{
  safe: (action: () => Promise<void>) => Promise<void>;
  refreshHousing: () => Promise<void>;
}>();
const { t } = useI18n();
const saving = defineModel<boolean>("saving", { required: true });
const buildingDialog = ref(false);
const roomDialog = ref(false);
const bedsDialog = ref(false);
const editingBuilding = ref<string>();
const editingRoom = ref<string>();
const bedRoom = ref<Room>();
const bedNumbers = ref<string[]>([]);
const buildingForm = reactive({
  code: "",
  name: "",
  campusId: null as string | null,
  floorCount: 6,
  genderPolicy: 0,
  isEnabled: true,
  notes: "",
});
const roomForm = reactive({
  buildingId: "",
  roomNumber: "",
  floor: 1,
  genderPolicy: 0,
  bedCount: 4,
  isEnabled: true,
  notes: "",
});

function openBuilding(x?: Building) {
  editingBuilding.value = x?.id;
  Object.assign(
    buildingForm,
    x
      ? {
          code: x.code,
          name: x.name,
          floorCount: x.floorCount,
          genderPolicy: enumCode(x.genderPolicy, {
            Any: 0,
            Male: 1,
            Female: 2,
          }),
          isEnabled: x.isEnabled,
          notes: x.notes ?? "",
        }
      : {
          code: "",
          name: "",
          floorCount: 6,
          genderPolicy: 0,
          isEnabled: true,
          notes: "",
        },
  );
  buildingDialog.value = true;
}
async function saveBuilding() {
  if (saving.value) return;
  if (!buildingForm.code.trim() || !buildingForm.name.trim())
    return ElMessage.warning(t("dormScript.enterTheBuildingCodeAndName"));
  saving.value = true;
  await props.safe(async () => {
    editingBuilding.value
      ? await http.put(
          `/dormitory-services/buildings/${editingBuilding.value}`,
          buildingForm,
        )
      : await http.post("/dormitory-services/buildings", buildingForm);
    buildingDialog.value = false;
    ElMessage.success(t("dormScript.buildingSaved"));
    await props.refreshHousing();
  });
  saving.value = false;
}
function openRoom(b: Building, roomId?: string) {
  const r = b.rooms.find(room => room.id === roomId);
  if (roomId && !r) return;
  editingRoom.value = r?.id;
  Object.assign(
    roomForm,
    r
      ? {
          buildingId: b.id,
          roomNumber: r.roomNumber,
          floor: r.floor,
          genderPolicy: enumCode(r.genderPolicy, {
            Any: 0,
            Male: 1,
            Female: 2,
          }),
          bedCount: r.capacity,
          isEnabled: r.isEnabled,
          notes: r.notes ?? "",
        }
      : {
          buildingId: b.id,
          roomNumber: "",
          floor: 1,
          genderPolicy: 0,
          bedCount: 4,
          isEnabled: true,
          notes: "",
        },
  );
  roomDialog.value = true;
}
async function saveRoom() {
  if (saving.value) return;
  if (!roomForm.roomNumber.trim())
    return ElMessage.warning(t("dormScript.enterTheRoomNumber"));
  saving.value = true;
  await props.safe(async () => {
    editingRoom.value
      ? await http.put(
          `/dormitory-services/rooms/${editingRoom.value}`,
          roomForm,
        )
      : await http.post("/dormitory-services/rooms", roomForm);
    roomDialog.value = false;
    ElMessage.success(t("dormScript.roomSaved"));
    await props.refreshHousing();
  });
  saving.value = false;
}
function openBeds(building: Building, id: string) {
  const r = building.rooms.find(room => room.id === id);
  if (!r) return;
  bedRoom.value = r;
  bedNumbers.value = r.beds.map((x) => x.bedNumber);
  bedsDialog.value = true;
}
async function saveBeds() {
  if (saving.value) return;
  const room = bedRoom.value;
  if (!room) return;
  saving.value = true;
  await props.safe(async () => {
    await http.put(`/dormitory-services/rooms/${room.id}/beds`, {
      bedNumbers: bedNumbers.value,
    });
    bedsDialog.value = false;
    ElMessage.success(t("dormScript.bedsUpdated"));
    await props.refreshHousing();
  });
  saving.value = false;
}

defineExpose({ openBuilding, openRoom, openBeds });
</script>

<template>
  <el-dialog
    v-model="buildingDialog"
    :title="
      editingBuilding
        ? t('dormTemplate.editBuilding')
        : t('dormTemplate.addBuilding')
    "
    width="min(520px, 94vw)"
    ><el-form label-position="top"
      ><div class="form-grid">
        <el-form-item :label="t('baseData.code')"
          ><el-input v-model="buildingForm.code" /></el-form-item
        ><el-form-item :label="t('baseData.name')"
          ><el-input v-model="buildingForm.name" /></el-form-item
        ><el-form-item :label="t('batchBusiness.numberOfFloors')"
          ><el-input-number
            v-model="buildingForm.floorCount"
            :min="1" /></el-form-item
        ><el-form-item :label="t('businessLabels.gender')"
          ><el-select v-model="buildingForm.genderPolicy"
            ><el-option
              :label="t('freeClassrooms.unlimited')"
              :value="0" /><el-option
              :label="t('batchBusiness.maleStudents')"
              :value="1" /><el-option
              :label="t('batchBusiness.femaleStudents')"
              :value="2" /></el-select
        ></el-form-item>
      </div>
      <el-form-item :label="t('businessLabels.enabled')"
        ><el-switch
          v-model="buildingForm.isEnabled" /></el-form-item></el-form
    ><template #footer
      ><el-button @click="buildingDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" :loading="saving" @click="saveBuilding">{{
        t("businessLabels.save")
      }}</el-button></template
    ></el-dialog
  >
  <el-dialog
    v-model="roomDialog"
    :title="
      editingRoom ? t('dormTemplate.editRoom') : t('dormTemplate.addRoom')
    "
    width="min(520px, 94vw)"
    ><el-form label-position="top"
      ><div class="form-grid">
        <el-form-item :label="t('batchBusiness.roomNumber')"
          ><el-input v-model="roomForm.roomNumber" /></el-form-item
        ><el-form-item :label="t('shared.bed.floor')"
          ><el-input-number v-model="roomForm.floor" :min="1" /></el-form-item
        ><el-form-item :label="t('businessLabels.gender')"
          ><el-select v-model="roomForm.genderPolicy"
            ><el-option
              :label="t('batchBusiness.inheritFromBuilding')"
              :value="0" /><el-option
              :label="t('batchBusiness.maleStudents')"
              :value="1" /><el-option
              :label="t('batchBusiness.femaleStudents')"
              :value="2" /></el-select></el-form-item
        ><el-form-item
          v-if="!editingRoom"
          :label="t('batchBusiness.numberOfBeds')"
          ><el-input-number v-model="roomForm.bedCount" :min="1" :max="20"
        /></el-form-item></div></el-form
    ><template #footer
      ><el-button @click="roomDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" :loading="saving" @click="saveRoom">{{
        t("businessLabels.save")
      }}</el-button></template
    ></el-dialog
  >
  <el-dialog
    v-model="bedsDialog"
    :title="t('batchBusiness.bedNumber')"
    width="min(520px, 94vw)"
    ><el-select
      v-model="bedNumbers"
      multiple
      filterable
      allow-create
      default-first-option
      ><el-option v-for="x in bedNumbers" :key="x" :label="x" :value="x"
    /></el-select>
    <p>{{ t("dormTemplate.occupiedBedsCannotBeDeleted") }}</p>
    <template #footer
      ><el-button @click="bedsDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" :loading="saving" @click="saveBeds">{{
        t("businessLabels.save")
      }}</el-button></template
    ></el-dialog
  >
</template>

<style scoped src="../formGrid.css"></style>
