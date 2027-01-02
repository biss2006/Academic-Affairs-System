<script setup lang="ts">
import { useI18n } from "vue-i18n"
import type { useStudentSelection } from "../composables/useStudentSelection"

type Selection = ReturnType<typeof useStudentSelection>
defineProps<{
  plan: Selection["plan"]
  detailLoading: boolean
  formatSchedule: Selection["formatSchedule"]
  offeringBlockReason: Selection["offeringBlockReason"]
}>()
const { t } = useI18n()
const emit = defineEmits<{
  toggle: []
  filter: []
  retry: []
  choose: [id: string, value: string]
}>()
</script>

<template>
  <section v-if="plan.enabled" class="data-card plan-trial">
    <div class="plan-controls">
      <el-switch :model-value="plan.active" @change="emit('toggle')" :active-text="t('planTrial.title')" />
      <el-checkbox v-if="plan.active && plan.rows.length" :model-value="plan.onlyPlan" @change="emit('filter')">{{ t('planTrial.filter') }}</el-checkbox>
    </div>
    <div v-if="plan.active" v-loading="plan.busy || detailLoading">
      <el-alert v-if="plan.missingDraft" type="warning" :closable="false" :title="t('planTrial.changed', { count: plan.missingDraft })" />
      <el-alert v-if="plan.error" type="warning" :closable="false" :title="plan.error">
        <el-button link type="primary" @click="emit('retry')">{{ t('businessLabels.refresh') }}</el-button>
      </el-alert>
      <p v-else-if="!plan.rows.length && !plan.busy">{{ t('planTrial.empty') }}</p>
      <template v-else-if="plan.rows.length">
        <p>{{ plan.summary }}</p>
        <small>{{ t('planTrial.notice') }}</small>
        <el-alert v-if="plan.exceeds" type="warning" :closable="false" :title="t('planTrial.limit')" />
        <article v-for="row in plan.rows" :key="row.course.courseId">
          <div>
            <strong>{{ row.course.courseName }}</strong> · {{ row.course.moduleName }}
            <el-tag v-if="row.retake" size="small" type="warning">{{ t('selectionTemplate.retakeEligible') }}</el-tag>
            <el-tag v-if="row.required" size="small">{{ t(row.course.recommendedSemester < (plan.semester ?? 0) ? 'planTrial.late' : 'academicPlanning.required') }}</el-tag>
            <small v-if="row.missing.length">{{ t('planTrial.prerequisite', { names: row.missing.join(t('academicPlanning.separator')) }) }}</small>
          </div>
          <div>
            <span v-if="row.enrolled">{{ t('selectionTemplate.selected') }}</span>
            <span v-else-if="row.course.status === 'Completed'">{{ t('planTrial.completed') }}</span>
            <span v-else-if="!row.options.length">{{ t('planTrial.unavailable') }}</span>
            <template v-else>
              <el-select :model-value="row.pick?.id" clearable :aria-label="row.course.courseName"
                :placeholder="t('planTrial.choose')" @change="(value: string | undefined) => emit('choose', row.course.courseId, value || '')">
                <el-option v-for="item in row.options" :key="item.id" :value="item.id"
                  :label="[item.courseName, item.taskNumber, ...item.teacherNames].join(' · ')" />
              </el-select>
              <template v-if="row.pick">
                <small v-if="row.pick.courseId !== row.course.courseId">{{ t('planTrial.substitute') }}</small>
                <small v-if="row.pick.isFlexible">{{ t('selectionTemplate.flexibleCourseNoFixedTimeOrRoom') }}</small>
                <small v-for="(entry, i) in row.pick.schedules" :key="i">{{ formatSchedule(entry) }}</small>
                <small v-if="plan.conflicts(row.pick).length" class="trial-warning">{{ t('planTrial.overlap', { names: plan.conflicts(row.pick).join(t('academicPlanning.separator')) }) }}</small>
                <small v-if="row.pick.enrollmentStatus === 'Waitlisted'">{{ t('selectionTemplate.waitlist') }}</small>
                <small v-else-if="offeringBlockReason(row.pick)" class="trial-warning">{{ offeringBlockReason(row.pick) }}</small>
              </template>
            </template>
          </div>
        </article>
      </template>
    </div>
  </section>
</template>

<style scoped>
.plan-trial { padding: 18px; line-height: 1.6; }
.plan-controls { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; }
.plan-trial article { display: grid; grid-template-columns: 1fr 1.4fr; gap: 12px; padding-block: 12px; border-top: 1px solid var(--el-border-color-lighter); }
.plan-trial article > div { min-width: 0; overflow-wrap: anywhere; }
.plan-trial small { display: block; color: var(--el-text-color-regular); }
.plan-trial .trial-warning { color: var(--el-color-danger); }
@media (max-width: 640px) { .plan-trial article { grid-template-columns: 1fr; } }
</style>
