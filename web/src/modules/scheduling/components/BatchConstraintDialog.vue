<script setup lang="ts">
import type { useConstraintDialogs } from '../composables/useConstraintDialogs'

const { state } = defineProps<{ state: ReturnType<typeof useConstraintDialogs>['batchConstraintDialog'] }>()
const {
  filteredConstraints, t, constraintBatchForm, constraintBatchDialog, constraintBatchSaving,
  experimentVenueNatures, batchFilteredBuildings, batchFilteredClassrooms,
  batchFilteredExperimentBuildings, batchFilteredExperimentClassrooms, saveConstraintBatch, props,
} = state
</script>

<template>
  <el-dialog
    v-model="constraintBatchDialog"
    :title="t('schedulesTemplate.bulkEditFilteredResults')"
    width="720px"
  >
    <div class="constraint-title">
      {{
        t("schedulesDynamic.affects", { count: filteredConstraints.length })
      }}
    </div>
    <el-alert
      :title="
        t(
          'schedulesTemplate.selectOnlySettingsToChangeUnselectedSettingsKeepTheirValues',
        )
      "
      type="info"
      :closable="false"
      show-icon
    />
    <el-form label-position="top" class="constraint-batch-form">
      <el-checkbox v-model="constraintBatchForm.updateSchedulingMode">{{
        t("schedulesTemplate.changeTeachingMode")
      }}</el-checkbox>
      <el-form-item
        v-if="constraintBatchForm.updateSchedulingMode"
        :label="t('schedulesTemplate.setTeachingMode')"
      >
        <el-radio-group v-model="constraintBatchForm.schedulingMode">
          <el-radio-button value="Standard">{{
            t("workflowBatch.regularScheduling")
          }}</el-radio-button>
          <el-radio-button value="Flexible">{{
            t("workflowBatch.flexibleCourse")
          }}</el-radio-button>
        </el-radio-group>
      </el-form-item>
      <template
        v-if="
          !(
            constraintBatchForm.updateSchedulingMode &&
            constraintBatchForm.schedulingMode === 'Flexible'
          )
        "
      >
        <el-checkbox v-model="constraintBatchForm.updateRequiresClassroom">{{
          t("schedulesTemplate.changeVenueRequirement")
        }}</el-checkbox>
        <el-form-item
          v-if="constraintBatchForm.updateRequiresClassroom"
          :label="t('schedulesTemplate.setVenueRequirement')"
        >
          <el-switch
            v-model="constraintBatchForm.requiresClassroom"
            :active-text="t('schedulesTemplate.classroomRequired2')"
            in:active-text="t('schedulesTemplate.noClassroomRequired')"
            @change="
              !constraintBatchForm.requiresClassroom &&
              (constraintBatchForm.updateClassroomScope = false)
            "
          />
        </el-form-item>
        <template
          v-if="
            !(
              constraintBatchForm.updateRequiresClassroom &&
              !constraintBatchForm.requiresClassroom
            )
          "
        >
          <el-checkbox v-model="constraintBatchForm.updateClassroomScope">
            {{ t("schedulesTemplate.setClassroomScopeInBulk") }}
          </el-checkbox>
          <div
            v-if="constraintBatchForm.updateClassroomScope"
            class="batch-classroom-scope"
          >
            <el-alert
              :title="
                t(
                  'schedulesTemplate.setsClassroomRequiredLeavingCampusBuildingAndClassroomsEmptyClearsExistingRestrictionsAndPermitsAutomaticAssignment',
                )
              "
              type="warning"
              :closable="false"
              show-icon
            />
            <div class="form-grid">
              <el-form-item
                :label="t('schedulesTemplate.setCampusRestriction')"
              >
                <el-select
                  v-model="constraintBatchForm.requiredCampusId"
                  clearable
                  @change="
                    constraintBatchForm.requiredBuildingId = undefined;
                    constraintBatchForm.allowedClassroomIds = [];
                  "
                >
                  <el-option
                    v-for="item in props.campuses"
                    :key="item.id"
                    :label="item.name"
                    :value="item.id"
                  />
                </el-select>
              </el-form-item>
              <el-form-item
                :label="t('schedulesTemplate.setBuildingRestriction')"
              >
                <el-select
                  v-model="constraintBatchForm.requiredBuildingId"
                  clearable
                  @change="constraintBatchForm.allowedClassroomIds = []"
                >
                  <el-option
                    v-for="item in batchFilteredBuildings"
                    :key="item.id"
                    :label="item.name"
                    :value="item.id"
                  />
                </el-select>
              </el-form-item>
            </div>
            <el-form-item
              :label="t('schedulesTemplate.setAvailableClassrooms')"
            >
              <el-select
                v-model="constraintBatchForm.allowedClassroomIds"
                multiple
                filterable
                collapse-tags
                collapse-tags-tooltip
                :placeholder="
                  t('schedulesTemplate.leaveEmptyToAllowAnyClassroomInScope')
                "
              >
                <el-option
                  v-for="item in batchFilteredClassrooms"
                  :key="item.id"
                  :label="
                    t('schedulesDynamic.room', {
                      building: item.buildingName,
                      name: item.name,
                      capacity: item.capacity,
                    })
                  "
                  :value="item.id"
                />
              </el-select>
            </el-form-item>
          </div>
        </template>
        <el-checkbox
          v-model="constraintBatchForm.updateExperimentClassroomScope"
        >
          {{ t("schedulesTemplate.setLabVenuesInBulk") }}
        </el-checkbox>
        <div
          v-if="constraintBatchForm.updateExperimentClassroomScope"
          class="batch-classroom-scope"
        >
          <el-alert
            :title="
              t(
                'schedulesTemplate.appliesOnlyToTasksWithLabHoursWithoutSpecificVenuesAssignmentUsesVenueTypes',
              )
            "
            type="warning"
            :closable="false"
            show-icon
          />
          <el-form-item
            :label="t('schedulesTemplate.setAllowedLabVenueTypes')"
          >
            <el-checkbox-group
              v-model="constraintBatchForm.allowedExperimentVenueNatures"
            >
              <el-checkbox
                v-for="nature in experimentVenueNatures"
                :key="nature.value"
                :value="nature.value"
                >{{ nature.label }}</el-checkbox
              >
            </el-checkbox-group>
          </el-form-item>
          <div class="form-grid">
            <el-form-item
              :label="t('schedulesTemplate.setLabCampusRestriction')"
            >
              <el-select
                v-model="constraintBatchForm.experimentRequiredCampusId"
                clearable
                @change="
                  constraintBatchForm.experimentRequiredBuildingId =
                    undefined;
                  constraintBatchForm.allowedExperimentClassroomIds = [];
                "
              >
                <el-option
                  v-for="item in props.campuses"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
            </el-form-item>
            <el-form-item
              :label="t('schedulesTemplate.setLabBuildingRestriction')"
            >
              <el-select
                v-model="constraintBatchForm.experimentRequiredBuildingId"
                clearable
                @change="
                  constraintBatchForm.allowedExperimentClassroomIds = []
                "
              >
                <el-option
                  v-for="item in batchFilteredExperimentBuildings"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
            </el-form-item>
          </div>
          <el-form-item :label="t('schedulesTemplate.setAvailableLabVenues')">
            <el-select
              v-model="constraintBatchForm.allowedExperimentClassroomIds"
              multiple
              filterable
              collapse-tags
              :placeholder="
                t(
                  'schedulesTemplate.leaveEmptyToAllowAnyLabVenueOfAnAllowedType',
                )
              "
            >
              <el-option
                v-for="item in batchFilteredExperimentClassrooms"
                :key="item.id"
                :label="
                  t('schedulesDynamic.roomType', {
                    building: item.buildingName,
                    name: item.name,
                    type: item.roomType,
                    capacity: item.capacity,
                  })
                "
                :value="item.id"
              />
            </el-select>
          </el-form-item>
        </div>
        <el-checkbox v-model="constraintBatchForm.updateDays">{{
          t("schedulesTemplate.changeAllowedDays")
        }}</el-checkbox>
        <el-form-item
          v-if="constraintBatchForm.updateDays"
          :label="t('schedulesTemplate.setAllowedTeachingDays')"
        >
          <el-checkbox-group v-model="constraintBatchForm.allowedDayOfWeeks">
            <el-checkbox
              v-for="day in props.weekdays"
              :key="day.value"
              :value="day.value"
              >{{ day.label }}</el-checkbox
            >
          </el-checkbox-group>
        </el-form-item>
        <el-checkbox v-model="constraintBatchForm.updatePeriodRange">{{
          t("schedulesTemplate.changePeriodRange")
        }}</el-checkbox>
        <div v-if="constraintBatchForm.updatePeriodRange" class="form-grid">
          <el-form-item
            :label="t('schedulesTemplate.setEarliestStartPeriod')"
          >
            <el-select v-model="constraintBatchForm.earliestPeriod" clearable>
              <el-option
                v-for="period in props.periods"
                :key="period"
                :label="t('schedulesDynamic.period', { period })"
                :value="period"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('schedulesTemplate.setLatestEndPeriod')">
            <el-select v-model="constraintBatchForm.latestPeriod" clearable>
              <el-option
                v-for="period in props.periods"
                :key="period"
                :label="t('schedulesDynamic.period', { period })"
                :value="period"
              />
            </el-select>
          </el-form-item>
        </div>
      </template>
    </el-form>
    <template #footer>
      <el-button @click="constraintBatchDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button
        type="primary"
        :loading="constraintBatchSaving"
        @click="saveConstraintBatch"
      >
        {{ t("schedulesTemplate.updateFilteredResults") }}
      </el-button>
    </template>
  </el-dialog>
</template>
