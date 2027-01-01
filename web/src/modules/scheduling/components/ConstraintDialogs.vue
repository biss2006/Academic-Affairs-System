<script setup lang="ts">
import { useConstraintDialogs, type ConstraintDialogsProps } from '../composables/useConstraintDialogs'
import BatchConstraintDialog from './BatchConstraintDialog.vue'

const props = defineProps<ConstraintDialogsProps>()
const {
  t, constraintForm, constraintDialog, experimentVenueNatures, filteredBuildings,
  filteredClassrooms, filteredExperimentBuildings, filteredExperimentClassrooms, openConstraint,
  saveConstraint, openConstraintBatch, batchConstraintDialog,
} = useConstraintDialogs(props)
defineExpose({ openConstraint, openConstraintBatch });
</script>

<template>
  <el-dialog
    v-model="constraintDialog"
    :title="t('schedulesTemplate.setCourseSchedulingConstraints')"
    width="720px"
  >
    <div class="constraint-title">{{ constraintForm.title }}</div>
    <el-form label-position="top">
      <el-form-item :label="t('batchBusiness.teachingMode')">
        <el-radio-group v-model="constraintForm.schedulingMode">
          <el-radio-button value="Standard">{{
            t("workflowBatch.regularScheduling")
          }}</el-radio-button>
          <el-radio-button value="Flexible">{{
            t("workflowBatch.flexibleCourse")
          }}</el-radio-button>
        </el-radio-group>
        <small class="field-hint">{{
          t(
            "schedulesTemplate.flexibleCoursesAreExcludedFromAutomaticSchedulingAndShownSeparatelyOnClassAndPersonalTimetables",
          )
        }}</small>
      </el-form-item>
      <template v-if="constraintForm.schedulingMode === 'Standard'">
        <el-form-item>
          <el-switch
            v-model="constraintForm.requiresClassroom"
            :active-text="t('schedulesTemplate.classroomRequired2')"
            in:active-text="t('schedulesTemplate.noClassroomRequired')"
          />
        </el-form-item>
        <template v-if="constraintForm.requiresClassroom">
          <div class="form-grid">
            <el-form-item :label="t('schedulesTemplate.restrictCampus')">
              <el-select
                v-model="constraintForm.requiredCampusId"
                clearable
                @change="
                  constraintForm.requiredBuildingId = undefined;
                  constraintForm.allowedClassroomIds = [];
                "
              >
                <el-option
                  v-for="item in campuses"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
            </el-form-item>
            <el-form-item :label="t('schedulesTemplate.restrictBuilding')">
              <el-select
                v-model="constraintForm.requiredBuildingId"
                clearable
                @change="constraintForm.allowedClassroomIds = []"
              >
                <el-option
                  v-for="item in filteredBuildings"
                  :key="item.id"
                  :label="item.name"
                  :value="item.id"
                />
              </el-select>
            </el-form-item>
          </div>
          <el-form-item
            :label="t('schedulesTemplate.selectAvailableClassrooms')"
          >
            <el-select
              v-model="constraintForm.allowedClassroomIds"
              multiple
              filterable
              collapse-tags
            >
              <el-option
                v-for="item in filteredClassrooms"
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
          <el-form-item :label="t('schedulesTemplate.allowedLabVenueTypes')">
            <el-checkbox-group
              v-model="constraintForm.allowedExperimentVenueNatures"
            >
              <el-checkbox
                v-for="nature in experimentVenueNatures"
                :key="nature.value"
                :value="nature.value"
                >{{ nature.label }}</el-checkbox
              >
            </el-checkbox-group>
            <small class="field-hint">{{
              t(
                "schedulesTemplate.appliesOnlyToLabSessionsIfNoneAreSelectedAllLabTeachingVenuesAreAllowed",
              )
            }}</small>
          </el-form-item>
          <section
            v-if="constraintForm.coursePracticeHours"
            class="experiment-classroom-scope"
          >
            <div class="experiment-classroom-scope__title">
              {{ t("schedulesTemplate.selectAvailableLabVenues") }}
            </div>
            <div class="form-grid">
              <el-form-item :label="t('schedulesTemplate.restrictLabCampus')">
                <el-select
                  v-model="constraintForm.experimentRequiredCampusId"
                  clearable
                  @change="
                    constraintForm.experimentRequiredBuildingId = undefined;
                    constraintForm.allowedExperimentClassroomIds = [];
                  "
                >
                  <el-option
                    v-for="item in campuses"
                    :key="item.id"
                    :label="item.name"
                    :value="item.id"
                  />
                </el-select>
              </el-form-item>
              <el-form-item
                :label="t('schedulesTemplate.restrictLabBuilding')"
              >
                <el-select
                  v-model="constraintForm.experimentRequiredBuildingId"
                  clearable
                  @change="constraintForm.allowedExperimentClassroomIds = []"
                >
                  <el-option
                    v-for="item in filteredExperimentBuildings"
                    :key="item.id"
                    :label="item.name"
                    :value="item.id"
                  />
                </el-select>
              </el-form-item>
            </div>
            <el-form-item
              :label="t('schedulesTemplate.selectAvailableLabVenues')"
            >
              <el-select
                v-model="constraintForm.allowedExperimentClassroomIds"
                multiple
                filterable
                collapse-tags
              >
                <el-option
                  v-for="item in filteredExperimentClassrooms"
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
              <small class="field-hint">{{
                t(
                  "schedulesTemplate.chooseLabsWithinTheAllowedVenueTypesLeaveEmptyToFilterAutomaticallyByType",
                )
              }}</small>
            </el-form-item>
          </section>
        </template>
        <el-form-item :label="t('schedulesTemplate.allowedTeachingDays')">
          <el-checkbox-group v-model="constraintForm.allowedDayOfWeeks">
            <el-checkbox
              v-for="day in weekdays"
              :key="day.value"
              :value="day.value"
              >{{ day.label }}</el-checkbox
            >
          </el-checkbox-group>
        </el-form-item>
        <div class="form-grid">
          <el-form-item :label="t('schedulesTemplate.earliestStartPeriod')">
            <el-select v-model="constraintForm.earliestPeriod" clearable>
              <el-option
                v-for="period in periods"
                :key="period"
                :label="
                  t('schedulesDynamic.periodTime', {
                    period,
                    time: timeLabel(period),
                  })
                "
                :value="period"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('schedulesTemplate.latestEndPeriod')">
            <el-select v-model="constraintForm.latestPeriod" clearable>
              <el-option
                v-for="period in periods"
                :key="period"
                :label="
                  t('schedulesDynamic.periodTime', {
                    period,
                    time: timeLabel(period),
                  })
                "
                :value="period"
              />
            </el-select>
          </el-form-item>
        </div>
        <el-divider content-position="left">{{
          t("schedulesTemplate.schedulingPreferencesOptional")
        }}</el-divider>
        <el-form-item :label="t('schedulesTemplate.preferredDays')">
          <el-checkbox-group v-model="constraintForm.preferredDayOfWeeks">
            <el-checkbox
              v-for="day in weekdays"
              :key="day.value"
              :value="day.value"
              >{{ day.label }}</el-checkbox
            >
          </el-checkbox-group>
          <small class="field-hint">{{
            t(
              "schedulesTemplate.notAHardConstraintTheAlgorithmPrefersTheseDaysWhenConflictFree",
            )
          }}</small>
        </el-form-item>
        <div class="form-grid">
          <el-form-item
            :label="t('schedulesTemplate.preferredEarliestStart')"
          >
            <el-select
              v-model="constraintForm.preferredEarliestPeriod"
              clearable
            >
              <el-option
                v-for="period in periods"
                :key="period"
                :label="
                  t('schedulesDynamic.periodTime', {
                    period,
                    time: timeLabel(period),
                  })
                "
                :value="period"
              />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('schedulesTemplate.preferredLatestEnd')">
            <el-select
              v-model="constraintForm.preferredLatestPeriod"
              clearable
            >
              <el-option
                v-for="period in periods"
                :key="period"
                :label="
                  t('schedulesDynamic.periodTime', {
                    period,
                    time: timeLabel(period),
                  })
                "
                :value="period"
              />
            </el-select>
          </el-form-item>
        </div>
      </template>
    </el-form>
    <template #footer>
      <el-button @click="constraintDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button>
      <el-button type="primary" @click="saveConstraint">{{
        t("schedulesTemplate.saveConstraints")
      }}</el-button>
    </template>
  </el-dialog>

  <BatchConstraintDialog :state="batchConstraintDialog" />
</template>
