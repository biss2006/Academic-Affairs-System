<script setup lang="ts">
import CourseAdjustmentDialog from "../components/CourseAdjustmentDialog.vue"
import { getDisplayLocale } from "../../../i18n"
import { Check, Plus, Refresh } from "@element-plus/icons-vue"
import { academicTermLabel, academicTermOptionClass } from "../../../utils/academicTerms"
import { useCourseAdjustmentsPage } from '../composables/useCourseAdjustmentsPage'

const {
  t, isManager, isTeacher, adjustments, pendingReviews, loading, reviewLoading, adjustmentEditor,
  rejectDialog, currentAdj, rejectComment, terms, tasks, processingId, termId, tab, minePage,
  mineCursors, mineHasMore, nextMinePage, previousMinePage, reviewPage, reviewCursors,
  reviewHasMore, nextReviewPage, previousReviewPage, targetAdjustmentId, typeLabels, statusLabels,
  statusColors, weekdayLabel, load, loadTaskOptions, processAdjustment, openReject,
  clearReviewFilter,
} = useCourseAdjustmentsPage()
</script>

<template>
  <div class="page-stack adj-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.courseAdjustment') }}</span>
        <h2>{{ t("adjustmentBatch.classAdjustments") }}</h2>
        <p>
          {{
            t(
              "adjustmentBatch.teachersRequestReschedulingCancellationMakeupClassesOrSubstitutionChangesTakeEffectAfterCollegeReviewAndRelevantPeopleAreNotified",
            )
          }}
        </p>
      </div>
      <div style="display: flex; gap: 8px; align-items: center">
        <el-button
          v-if="isTeacher"
          type="primary"
          :icon="Plus"
          @click="adjustmentEditor?.open()"
          >{{ t("statusChanges.submit") }}</el-button
        >
        <el-button :icon="Refresh" @click="() => load(true)">{{
          t("businessLabels.refresh")
        }}</el-button>
      </div>
    </section>

    <section class="adj-toolbar">
      <el-select
        v-model="termId"
        clearable
        :placeholder="t('businessLabels.allTerms')"
        @change="() => {
          if (targetAdjustmentId) clearReviewFilter();
          else load(true);
          loadTaskOptions();
        }"
      >
        <el-option
          v-for="t in terms"
          :key="t.id"
          :label="academicTermLabel(t)"
          :value="t.id"
          :class="academicTermOptionClass(t)"
        />
      </el-select>
      <el-button v-if="isManager && targetAdjustmentId" @click="clearReviewFilter">
        {{ t("adjustmentBatch.clearReviewFilter") }}
      </el-button>
      <el-segmented
        v-model="tab"
        :options="[
          ...(isTeacher
            ? [{ label: t('adjustmentBatch.myRequests'), value: 'mine' }]
            : []),
          ...(isManager
            ? [{ label: t('adjustmentBatch.pendingReview'), value: 'reviews' }]
            : []),
        ]"
      />
    </section>

    <!-- My applications -->
    <section v-if="tab === 'mine'" v-loading="loading" class="adj-list">
      <article
        v-for="adj in adjustments"
        :key="adj.id"
        class="adj-card"
        :class="adj.status.toLowerCase()"
      >
        <header>
          <div>
            <span>{{ adj.courseCode }} · {{ adj.taskNumber }}</span>
            <h3>{{ adj.courseName }}</h3>
            <p>{{ adj.teacherNames.join("、") }} · {{ adj.collegeName }}</p>
          </div>
          <div class="adj-tags">
            <el-tag
              :type="
                adj.type === 'Reschedule'
                  ? 'primary'
                  : adj.type === 'Cancel'
                    ? 'danger'
                    : adj.type === 'Makeup'
                      ? 'success'
                      : 'warning'
              "
              size="small"
            >
              {{ typeLabels[adj.type] }}
            </el-tag>
            <el-tag :type="statusColors[adj.status]" size="small">{{
              statusLabels[adj.status]
            }}</el-tag>
          </div>
        </header>
        <div class="adj-body">
          <p v-if="adj.reason">
            <b>{{ t("adjustmentBatch.reason") }}</b
            >{{ adj.reason }}
          </p>
          <div v-if="adj.sourceDate" class="adjustment-route">
            <div>
              <small>{{ t("adjustmentBatch.originalSession") }}</small
              ><b>{{
                t("adjustmentBatch.weekWeekDatePeriodsStartEnd", {
                  week: adj.sourceWeek,
                  date: adj.sourceDate,
                  start: adj.sourceStartPeriod,
                  end: adj.sourceStartPeriod + adj.sourcePeriodCount - 1,
                })
              }}</b
              ><span>{{
                adj.sourceClassroomName || t("adjustmentBatch.noFixedClassroom")
              }}</span>
            </div>
            <i>{{ adj.type === "Cancel" ? "×" : "→" }}</i>
            <div v-if="adj.type !== 'Cancel'">
              <small>{{
                adj.type === "Makeup"
                  ? t("adjustmentBatch.addMakeupClass")
                  : t("adjustmentBatch.moveTo")
              }}</small
              ><b>{{
                t("adjustmentBatch.datePeriodsStartEnd", {
                  date: adj.targetDate,
                  start: adj.startPeriod,
                  end: adj.startPeriod + adj.periodCount - 1,
                })
              }}</b
              ><span>{{
                adj.classroomName
                  ? `${adj.buildingName} ${adj.classroomName}`
                  : adj.sourceClassroomName ||
                    t("adjustmentBatch.noFixedClassroom")
              }}</span>
            </div>
            <div v-else>
              <small>{{ t("adjustmentBatch.result") }}</small
              ><b>{{ t("adjustmentBatch.cancelThisSessionOnly") }}</b
              ><span>{{ t("adjustmentBatch.otherWeeksRemainUnchanged") }}</span>
            </div>
          </div>
          <div class="adj-details">
            <span v-if="!adj.sourceDate && adj.targetDate"
              ><b>{{ t("adjustmentBatch.date") }}</b
              >{{ adj.targetDate }}</span
            >
            <span v-if="!adj.sourceDate && adj.dayOfWeek"
              ><b>{{ t("adjustmentBatch.day") }}</b
              >{{ weekdayLabel(adj.dayOfWeek) }}</span
            >
            <span v-if="!adj.sourceDate && adj.startPeriod"
              ><b>{{ t("adjustmentBatch.periods") }}</b
              >{{
                t("adjustmentBatch.periodsStartEnd", {
                  start: adj.startPeriod,
                  end: adj.startPeriod + adj.periodCount - 1,
                })
              }}</span
            >
            <span v-if="!adj.sourceDate && adj.cancelWeek"
              ><b>{{ t("adjustmentBatch.cancelledWeek") }}</b
              >{{
                t("adjustmentBatch.weekWeek", { week: adj.cancelWeek })
              }}</span
            >
            <span v-if="adj.substituteTeacherName"
              ><b>{{ t("adjustmentBatch.substituteTeacher2") }}</b
              >{{ adj.substituteTeacherName }}</span
            >
          </div>
          <el-alert
            v-if="adj.reviewComment"
            :title="
              t('adjustmentBatch.reviewCommentComment', {
                comment: adj.reviewComment,
              })
            "
            type="warning"
            :closable="false"
            show-icon
          />
          <el-button
            text
            type="primary"
            @click="
              $router.push({
                path: '/approvals',
                query: { progressType: 'CourseAdjustment', progressId: adj.id },
              })
            "
            >{{ t("approvalProgress.title") }}</el-button
          >
        </div>
        <footer v-if="adj.status === 'Draft'">
          <el-button size="small" type="primary"
            :loading="processingId === adj.id"
            @click="processAdjustment(adj.id, 'submit')">{{
            t("adjustmentBatch.submitForReview")
          }}</el-button>
        </footer>
      </article>
      <el-empty
        v-if="!adjustments.length"
        :description="t('adjustmentBatch.noClassAdjustmentRequests')"
      />
      <div
        v-if="mineCursors.length || mineHasMore"
        class="table-pagination cursor-pager"
      >
        <el-button
          :disabled="!mineCursors.length || loading"
          @click="previousMinePage"
          >{{ t("businessLabels.previous") }}</el-button
        >
        <span>{{ t("adjustmentBatch.batchPage", { page: minePage }) }}</span>
        <el-button
          type="primary"
          :disabled="!mineHasMore || loading"
          @click="nextMinePage"
          >{{ t("businessLabels.next") }}</el-button
        >
      </div>
    </section>

    <!-- Pending reviews -->
    <section
      v-if="tab === 'reviews'"
      v-loading="reviewLoading"
      class="adj-list"
    >
      <article
        v-for="adj in pendingReviews"
        :key="adj.id"
        class="adj-card review"
      >
        <header>
          <div>
            <span>{{ adj.courseCode }} · {{ adj.taskNumber }}</span>
            <h3>{{ adj.courseName }}</h3>
            <p>{{ adj.teacherNames.join("、") }} · {{ adj.collegeName }}</p>
          </div>
          <el-tag
            :type="
              adj.type === 'Reschedule'
                ? 'primary'
                : adj.type === 'Cancel'
                  ? 'danger'
                  : adj.type === 'Makeup'
                    ? 'success'
                    : 'warning'
            "
            size="small"
          >
            {{ typeLabels[adj.type] }}
          </el-tag>
        </header>
        <div class="adj-body">
          <p>
            <b>{{ t("adjustmentBatch.reason") }}</b
            >{{ adj.reason }}
          </p>
          <div v-if="adj.sourceDate" class="adjustment-route">
            <div>
              <small>{{ t("adjustmentBatch.originalSession") }}</small
              ><b>{{
                t("adjustmentBatch.weekWeekDatePeriodsStartEnd", {
                  week: adj.sourceWeek,
                  date: adj.sourceDate,
                  start: adj.sourceStartPeriod,
                  end: adj.sourceStartPeriod + adj.sourcePeriodCount - 1,
                })
              }}</b
              ><span>{{
                adj.sourceClassroomName || t("adjustmentBatch.noFixedClassroom")
              }}</span>
            </div>
            <i>{{ adj.type === "Cancel" ? "×" : "→" }}</i>
            <div v-if="adj.type !== 'Cancel'">
              <small>{{
                adj.type === "Makeup"
                  ? t("adjustmentBatch.addMakeupClass")
                  : t("adjustmentBatch.moveTo")
              }}</small
              ><b>{{
                t("adjustmentBatch.datePeriodsStartEnd", {
                  date: adj.targetDate,
                  start: adj.startPeriod,
                  end: adj.startPeriod + adj.periodCount - 1,
                })
              }}</b
              ><span>{{
                adj.classroomName
                  ? `${adj.buildingName} ${adj.classroomName}`
                  : adj.sourceClassroomName ||
                    t("adjustmentBatch.noFixedClassroom")
              }}</span>
            </div>
            <div v-else>
              <small>{{ t("adjustmentBatch.result") }}</small
              ><b>{{ t("adjustmentBatch.cancelThisSessionOnly") }}</b
              ><span>{{ t("adjustmentBatch.otherWeeksRemainUnchanged") }}</span>
            </div>
          </div>
          <div class="adj-details">
            <span v-if="!adj.sourceDate && adj.targetDate"
              ><b>{{ t("adjustmentBatch.date") }}</b
              >{{ adj.targetDate }}</span
            >
            <span v-if="!adj.sourceDate && adj.dayOfWeek"
              ><b>{{ t("adjustmentBatch.day") }}</b
              >{{ weekdayLabel(adj.dayOfWeek) }}</span
            >
            <span v-if="!adj.sourceDate && adj.startPeriod"
              ><b>{{ t("adjustmentBatch.periods") }}</b
              >{{
                t("adjustmentBatch.periodsStartEnd", {
                  start: adj.startPeriod,
                  end: adj.startPeriod + adj.periodCount - 1,
                })
              }}</span
            >
            <span v-if="!adj.sourceDate && adj.cancelWeek"
              ><b>{{ t("adjustmentBatch.cancelledWeek") }}</b
              >{{
                t("adjustmentBatch.weekWeek", { week: adj.cancelWeek })
              }}</span
            >
            <span v-if="adj.substituteTeacherName"
              ><b>{{ t("adjustmentBatch.substituteTeacher2") }}</b
              >{{ adj.substituteTeacherName }}</span
            >
          </div>
          <p class="adj-meta">
            <b>{{ t("adjustmentBatch.submitted") }}</b
            >{{ new Date(adj.submittedAt).toLocaleString(getDisplayLocale()) }}
          </p>
        </div>
        <footer>
          <el-button
            size="small"
            type="danger"
            plain
            :disabled="!!processingId"
            @click="openReject(adj)"
            >{{ t("adjustmentBatch.return") }}</el-button
          >
          <el-button
            size="small"
            type="success"
            :icon="Check"
            :loading="processingId === adj.id"
            @click="processAdjustment(adj.id, 'approve')"
            >{{ t("businessLabels.approve") }}</el-button
          >
        </footer>
      </article>
      <el-empty
        v-if="!pendingReviews.length"
        :description="t('adjustmentBatch.noRequestsAwaitingReview')"
      />
      <div
        v-if="reviewCursors.length || reviewHasMore"
        class="table-pagination cursor-pager"
      >
        <el-button
          :disabled="!reviewCursors.length || reviewLoading"
          @click="previousReviewPage"
          >{{ t("businessLabels.previous") }}</el-button
        >
        <span>{{ t("adjustmentBatch.batchPage", { page: reviewPage }) }}</span>
        <el-button
          type="primary"
          :disabled="!reviewHasMore || reviewLoading"
          @click="nextReviewPage"
          >{{ t("businessLabels.next") }}</el-button
        >
      </div>
    </section>

    <CourseAdjustmentDialog
      ref="adjustmentEditor"
      :tasks="tasks"
      :weekday-label="weekdayLabel"
      @created="load(true)"
    />

    <!-- Reject dialog -->
    <el-dialog
      v-model="rejectDialog"
      :title="t('adjustmentBatch.returnRequest')"
      width="500px"
    >
      <el-form label-position="top">
        <el-form-item :label="t('adjustmentBatch.returnComment')">
          <el-input
            v-model="rejectComment"
            type="textarea"
            :rows="3"
            maxlength="500"
            show-word-limit
            :placeholder="
              t('adjustmentBatch.explainWhyThisRequestIsBeingReturned')
            "
          />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="rejectDialog = false">{{
          t("businessLabels.cancel")
        }}</el-button>
        <el-button type="danger" :loading="!!processingId"
          @click="currentAdj && processAdjustment(currentAdj.id, 'reject')">{{
          t("adjustmentBatch.confirmReturn")
        }}</el-button>
      </template>
    </el-dialog>
  </div>
</template>
<style scoped src="./CourseAdjustmentsView.css"></style>
