<script setup lang="ts">
import SchedulePeriods from "../components/SchedulePeriods.vue"
import ScheduleOptimization from "../components/ScheduleOptimization.vue"
import { Search } from "@element-plus/icons-vue"
import type { useSchedulesPage } from '../composables/useSchedulesPage'

const { state } = defineProps<{ state: ReturnType<typeof useSchedulesPage>['scheduleSettingsDrawer'] }>()
const {
  t, timeSlots, constraints, constraintEditor, settingsDrawer, settingsTab, termId,
  optimizationSettings, settingsTermId, settingsFailed, constraintFilters, constraintColleges,
  filteredConstraints, loadSchedulingSettings, resetConstraintFilters,
} = state
</script>

<template>
  <el-drawer
    v-model="settingsDrawer"
    :title="t('schedulesTemplate.schedulingRulesAndPeriods')"
    size="760px"
    class="schedule-settings-drawer"
  >
    <el-button v-if="settingsFailed" @click="loadSchedulingSettings">{{ t("common.reload") }}</el-button>
    <el-tabs v-else v-model="settingsTab" v-loading="!!termId && settingsTermId !== termId">
      <el-tab-pane
        :label="t('schedulesTemplate.periodTimetable')"
        name="time"
      >
        <SchedulePeriods
          v-if="termId && settingsTermId === termId"
          :key="termId"
          v-model="timeSlots"
          :term-id="termId"
          :reload="loadSchedulingSettings"
        />
      </el-tab-pane>

      <el-tab-pane
        :label="t('schedulesTemplate.automaticSchedulingOptimization')"
        name="optimization"
      >
        <ScheduleOptimization
          v-if="termId && settingsTermId === termId"
          :key="termId"
          :settings="optimizationSettings"
          :term-id="termId"
        />
      </el-tab-pane>

      <el-tab-pane
        :label="t('schedulesTemplate.courseSchedulingConstraints')"
        name="constraints"
      >
        <div class="settings-lead">
          <div>
            <b>{{ t("schedulesTemplate.courseSchedulingConstraints") }}</b>
            <span>{{
              t(
                "schedulesTemplate.bulkEditFilteredResultsFlexibleCoursesDoNotOccupyRegularTimesOrVenues",
              )
            }}</span>
          </div>
          <div>
            <el-button @click="resetConstraintFilters">{{
              t("schedulesTemplate.resetFilters")
            }}</el-button>
            <el-button
              type="primary"
              :disabled="!filteredConstraints.length"
              @click="constraintEditor?.openConstraintBatch()"
              >{{
                t("schedulesDynamic.bulkTitle", {
                  count: filteredConstraints.length,
                })
              }}</el-button
            >
          </div>
        </div>
        <div class="constraint-filter-grid">
          <el-input
            v-model="constraintFilters.keyword"
            clearable
            :placeholder="t('schedulesTemplate.taskCourseOrInstructor')"
            :prefix-icon="Search"
          />
          <el-select
            v-model="constraintFilters.collegeId"
            clearable
            :placeholder="t('batchBusiness.allOfferingDepartments')"
          >
            <el-option
              v-for="item in constraintColleges"
              :key="item.id"
              :label="item.name"
              :value="item.id"
            />
          </el-select>
          <el-select
            v-model="constraintFilters.schedulingMode"
            clearable
            :placeholder="t('schedulesTemplate.allTeachingModes')"
          >
            <el-option
              :label="t('workflowBatch.regularScheduling')"
              value="Standard"
            />
            <el-option
              :label="t('workflowBatch.flexibleCourse')"
              value="Flexible"
            />
          </el-select>
          <el-select
            v-model="constraintFilters.classroomMode"
            clearable
            :placeholder="t('schedulesTemplate.allVenueRequirements')"
          >
            <el-option
              :label="t('schedulesTemplate.classroomRequired')"
              value="required"
            />
            <el-option
              :label="t('schedulesTemplate.noClassroomRequired2')"
              value="not-required"
            />
          </el-select>
          <el-select
            v-model="constraintFilters.constraintState"
            clearable
            :placeholder="t('schedulesTemplate.allConstraintStatuses')"
          >
            <el-option
              :label="t('schedulesTemplate.customConstraints')"
              value="custom"
            />
            <el-option
              :label="t('schedulesTemplate.defaultConstraints')"
              value="default"
            />
          </el-select>
        </div>
        <div class="constraint-result-summary">
          {{
            t("schedulesDynamic.taskCounts", {
              total: constraints.length,
              shown: filteredConstraints.length,
            })
          }}
        </div>
        <div class="constraint-list">
          <article v-for="item in filteredConstraints" :key="item.id">
            <div>
              <span>{{
                t("schedulesDynamic.weeklyHours", {
                  number: item.taskNumber,
                  hours: item.weeklyHours,
                })
              }}</span>
              <b>{{ item.name }} · {{ item.courseName }}</b>
              <small
                >{{ item.collegeName }} ·
                {{
                  item.teacherNames.join("、") ||
                  t("schedulesTemplate.noInstructorAssigned")
                }}
                · {{ item.capacity }}
                {{ t("graduationAudits.people") }}</small
              >
            </div>
            <div class="constraint-badges">
              <el-tag
                v-if="item.schedulingMode === 'Flexible'"
                type="success"
                >{{ t("workflowBatch.flexibleCourse") }}</el-tag
              >
              <el-tag :type="item.requiresClassroom ? 'primary' : 'info'">
                {{
                  item.requiresClassroom
                    ? t("schedulesTemplate.usesClassroom")
                    : t("schedulesTemplate.noClassroomRequired2")
                }}
              </el-tag>
              <el-tag v-if="item.requiredBuildingId" type="warning">{{
                t("schedulesTemplate.restrictBuilding")
              }}</el-tag>
              <el-tag v-if="item.allowedClassroomIds.length" type="warning">
                {{
                  t("schedulesDynamic.specifiedRooms", {
                    count: item.allowedClassroomIds.length,
                  })
                }}
              </el-tag>
            </div>
            <el-button @click="constraintEditor?.openConstraint(item)">{{
              t("schedulesTemplate.setConstraints")
            }}</el-button>
          </article>
          <el-empty
            v-if="!filteredConstraints.length"
            :description="
              t('schedulesTemplate.noTeachingTasksMatchTheFilters')
            "
          />
        </div>
      </el-tab-pane>
    </el-tabs>
  </el-drawer>
</template>
