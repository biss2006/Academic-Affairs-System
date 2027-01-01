<script setup lang="ts">
import { UserFilled } from "@element-plus/icons-vue"
import type { useMakeupExamsPage } from '../composables/useMakeupExamsPage'

const { state } = defineProps<{ state: ReturnType<typeof useMakeupExamsPage>['personalMakeupSessions'] }>()
const {
  t, isTeacher, personal, teachingSessions, scoreEditor, timeText, dateOnlyText, periodLabel,
  loading,
} = state
</script>

<template>
  <!-- Teacher: teaching sessions for score entry -->
  <section
    v-if="isTeacher && teachingSessions.length"
    class="exam-board"
    v-loading="loading"
    style="margin-top: 0"
  >
    <header>
      <div>
        <span>{{ t('displayLabels.makeUpExamGrading') }}</span>
        <h3>{{ t("examsTemplate.enterMakeupGradesForYourCourses") }}</h3>
        <p>
          {{
            t(
              "examsTemplate.deferredExamScoresUseTheNormalWeightingAPassedOrdinaryMakeupExamIsRecordedAs60InTheFinalGrade",
            )
          }}
        </p>
      </div>
    </header>
    <div class="exam-timeline">
      <article v-for="session in teachingSessions" :key="session.id">
        <time>
          <b>{{ dateOnlyText(session.examDate) }}</b>
          <span>{{ periodLabel(session) }}</span>
        </time>
        <div>
          <span>{{ session.courseCode }} · {{ session.taskNumber }}</span>
          <h4>{{ session.courseName }}</h4>
          <p>
            {{
              session.buildingName
                ? `${session.buildingName} · ${session.classroomName}`
                : t("dashboard.student.examRoomPending")
            }}
            {{
              t("examsTemplate.countStudentsGradedGraded", {
                count: session.enrolledCount,
                graded: session.gradedCount,
              })
            }}
          </p>
        </div>
        <div class="exam-row-actions">
          <el-button type="warning" @click="scoreEditor?.open(session)">{{
            t("examsTemplate.enterScores")
          }}</el-button>
        </div>
      </article>
    </div>
  </section>

  <section
    v-else-if="!isTeacher"
    class="exam-ticket-grid"
    v-loading="loading"
  >
    <article v-for="item in personal" :key="item.id">
      <div class="exam-ticket-date">
        <b>{{ dateOnlyText(item.examDate) }}</b>
        <span>{{ timeText(item.startsAt) }}—{{ timeText(item.endsAt) }}</span>
      </div>
      <div>
        <span>{{ item.courseCode }} · {{ item.taskNumber }}</span>
        <h3>{{ item.courseName }}</h3>
        <p>
          {{
            item.buildingName
              ? `${item.buildingName} · ${item.classroomName}`
              : t("dashboard.student.examRoomPending")
          }}
        </p>
        <el-tag v-if="item.seatNumber" size="small" type="success"
          >{{ t("batchBusiness.seatNumber") }} {{ item.seatNumber }}</el-tag
        >
        <p v-if="item.reason" style="margin-top: 4px">
          <span>{{
            t("examsTemplate.makeupReasonReason", {
              reason:
                item.reason === 1
                  ? t("statisticsStatuses.fail")
                  : item.reason === 2
                    ? t("dashboard.student.examStatus.Absent")
                    : t("examsTemplate.approvedDeferral"),
            })
          }}</span>
          <span v-if="item.makeupScore != null"
            >{{ t("examsTemplate.score") }}<b>{{ item.makeupScore }}</b></span
          >
        </p>
      </div>
      <footer>
        <el-icon><UserFilled /></el-icon>
        {{
          t("examsTemplate.invigilatorsNames", {
            names:
              item.invigilatorNames?.join(t("academicPlanning.separator")) ||
              t("examsTemplate.toBeAssigned2"),
          })
        }}
      </footer>
    </article>
    <el-empty
      v-if="!personal.length"
      :description="t('examsTemplate.noPublishedMakeupExamSchedule')"
    />
  </section>

  <!-- Teacher invigilation schedule -->
  <section
    v-if="isTeacher && personal.length"
    class="exam-ticket-grid"
    v-loading="loading"
    style="margin-top: 0"
  >
    <h3 style="margin-bottom: 16px; font-size: 16px; color: #666">
      {{ t("examsTemplate.makeupExamInvigilationSchedule") }}
    </h3>
    <article v-for="item in personal" :key="'inv-' + item.id">
      <div class="exam-ticket-date">
        <b>{{ dateOnlyText(item.examDate) }}</b>
        <span>{{ timeText(item.startsAt) }}—{{ timeText(item.endsAt) }}</span>
      </div>
      <div>
        <span>{{ item.courseCode }} · {{ item.taskNumber }}</span>
        <h3>{{ item.courseName }}</h3>
        <p>
          {{
            item.buildingName
              ? `${item.buildingName} · ${item.classroomName}`
              : t("dashboard.student.examRoomPending")
          }}
        </p>
      </div>
      <footer>
        <el-icon><UserFilled /></el-icon>
        {{
          t("examsTemplate.countCandidates", {
            count: item.enrolledCount ?? item.studentCount ?? 0,
          })
        }}
      </footer>
    </article>
  </section>
</template>
