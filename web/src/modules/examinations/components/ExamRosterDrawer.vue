<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { onBeforeUnmount, ref } from "vue";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();

const props = defineProps<{ makeup?: boolean }>();
const rosterDrawer = ref(false);
const roster = ref<{ students: object[] }>();
let pending: AbortController | undefined;
onBeforeUnmount(() => pending?.abort());

async function open(sessionId: string) {
  pending?.abort();
  pending = new AbortController();
  const { signal } = pending;
  const module = props.makeup ? "makeup-exams" : "exams";
  try {
    const { data } = await http.get(`/${module}/sessions/${sessionId}/roster`, { signal });
    if (signal.aborted) return;
    roster.value = data;
    rosterDrawer.value = true;
  } catch (error) {
    if (!signal.aborted) ElMessage.error(apiErrorMessage(error));
  }
}

defineExpose({ open });
</script>

<template>
  <el-drawer
    v-model="rosterDrawer"
    :title="t('batchBusiness.candidateList')"
    :size="makeup ? '600px' : '560px'"
  >
    <el-table v-if="roster" :data="roster.students">
      <template v-if="!makeup">
        <el-table-column
          prop="buildingName"
          :label="t('businessLabels.building')"
          width="110"
        />
        <el-table-column
          prop="classroomName"
          :label="t('batchBusiness.examRoom')"
          width="90"
        />
      </template>
      <el-table-column
        prop="seatNumber"
        :label="t('batchBusiness.seatNumber')"
        width="80"
      />
      <el-table-column
        prop="studentNumber"
        :label="t('businessLabels.studentNumber')"
        :width="makeup ? 120 : 130"
      />
      <el-table-column
        prop="name"
        :label="t('businessLabels.name')"
        :width="makeup ? 80 : 90"
      />
      <el-table-column
        prop="className"
        :width="makeup ? 130 : undefined"
        :label="t('businessLabels.administrativeClass')"
      />
      <template v-if="makeup">
        <el-table-column
          :label="t('examsTemplate.makeupExamReason')"
          width="90"
        >
          <template #default="scope">
            <span>{{
              scope.row.reason === 1
                ? t("statisticsStatuses.fail")
                : scope.row.reason === 2
                  ? t("dashboard.student.examStatus.Absent")
                  : scope.row.reason === 3
                    ? t("examsTemplate.approvedDeferral")
                    : "-"
            }}</span>
          </template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.score')" width="70">
          <template #default="scope">
            {{ scope.row.makeupScore ?? "-" }}
          </template>
        </el-table-column>
      </template>
    </el-table>
  </el-drawer>
</template>
