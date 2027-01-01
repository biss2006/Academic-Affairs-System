<script setup lang="ts">
import { getDisplayLocale } from "../../../i18n"
import TimetableFlexibleCourses from "../components/TimetableFlexibleCourses.vue"
import TimetableActivityOverview from "../components/TimetableActivityOverview.vue"
import TimetableGrid from "../components/TimetableGrid.vue"
import CalendarSubscriptionDialog from "../components/CalendarSubscriptionDialog.vue"
import { ArrowLeft, ArrowRight, Calendar, Document, Download } from "@element-plus/icons-vue"
import { academicTermLabel, academicTermOptionClass } from "../../../utils/academicTerms"
import { branding } from "../../../config/branding"
import { useTimetablePage } from '../composables/useTimetablePage'
import TimetableResourceFilters from '../components/TimetableResourceFilters.vue'

const {
  t, isMine, isPublic, isTeacherView, isTeacher, isManager, loading, publicOptionsLoaded, terms,
  plans, termId, planId, classId, timetable, moodleCourses, moodleCoursesLoading, isStudentMine,
  filteredClasses, exportingPdf, calendar, viewMode, selectedWeek, selectedDay, weekdays,
  planStatusLabels, slotMap, examEntries, experimentEntries, hasTimedEntries, maxPeriods,
  totalWeeks, currentTermWeek, weekEntries, dayEntries, sortedExamEntries, sortedExperimentEntries,
  visibleGridEntries, hasOverviewCourseEntries, selectedWeekLabel, selectedDayDate, entryTiming,
  formatExamDate, formatActivityDate, experimentMode, location, weekLabel, weekdayDate, changeWeek,
  exportExcel, exportPdf, timetableResourceFilters,
} = useTimetablePage()
</script>

<template>
  <main :class="['timetable-page', { 'public-timetable': isPublic }]">
    <section v-if="isStudentMine && (moodleCourses.length || moodleCoursesLoading)" class="moodle-courses" v-loading="moodleCoursesLoading">
      <h3>{{ t('moodle.myCourses') }}</h3>
      <div class="moodle-course-list">
        <a v-for="course in moodleCourses" :key="course.id" :href="course.moodleCourseUrl" target="_blank" rel="noopener noreferrer">
          <strong>{{ course.courseName }}</strong><span>{{ course.taskName }} · {{ course.taskNumber }}</span><span>{{ t('moodle.open') }} ↗</span>
        </a>
      </div>
    </section>
    <header v-if="isPublic" class="public-header">
      <router-link class="public-brand" to="/timetable">{{
        t("timetableTemplate.nameTimetableSearch", { name: branding.shortName })
      }}</router-link>
      <router-link class="login-link" to="/login">{{
        t("timetableTemplate.signIn")
      }}</router-link>
    </header>

    <section :class="isPublic ? 'timetable-heading' : 'page-intro'">
      <div>
        <span class="section-kicker">{{
          isMine && isTeacher
            ? t("timetableTemplate.myTeachingSchedule")
            : isMine
              ? t("timetableTemplate.myClassSchedule")
              : isTeacherView
                ? t("attendanceBatch.teacherTimetable")
                : isManager
                  ? t("timetableTemplate.timetableManagement")
                  : t("attendanceBatch.classTimetable")
        }}</span>
        <h2>
          {{
            isMine && isTeacher
              ? t("timetableTemplate.myTeachingTimetable")
              : isMine
                ? t("dashboard.admin.actions.timetable.myLabel")
                : isTeacherView
                  ? t("attendanceBatch.teacherTimetable")
                  : isManager
                    ? t("timetableTemplate.timetableSearch")
                    : t("auth.activation.timetable")
          }}
        </h2>
        <p v-if="isMine && isTeacher">
          {{
            t(
              "timetableTemplate.teachingAssignmentsForThisTermUsingPublishedTimetablesOnly",
            )
          }}
        </p>
        <p v-else-if="isMine">
          {{
            t(
              "timetableTemplate.administrativeClassCoursesAndSelectedCoursesAreShownTogetherUsingPublishedTimetablesOnly",
            )
          }}
        </p>
        <p v-else-if="isTeacherView">
          {{
            t(
              "timetableTemplate.viewTheSelectedInstructorSTeachingScheduleForThisTerm",
            )
          }}
        </p>
        <p v-else-if="isManager">
          {{
            t(
              "timetableTemplate.searchClassInstructorAndVenueTimetablesSwitchBetweenDraftsAndPublishedVersions",
            )
          }}
        </p>
        <p v-else>
          {{
            t(
              "timetableTemplate.browsePublishedCourseAndExamSchedulesByYearCollegeMajorAndClass",
            )
          }}
        </p>
      </div>
      <div class="timetable-filters">
        <el-select
          v-model="termId"
          filterable
          :placeholder="t('attendanceBatch.selectATerm')"
        >
          <el-option
            v-for="term in terms"
            :key="term.id"
            :label="`${academicTermLabel(term)}${!isManager && !term.hasPublishedTimetable ? t('timetableTemplate.unpublished') : ''}`"
            :value="term.id"
            :class="academicTermOptionClass(term)"
          />
        </el-select>
        <el-select
          v-if="isManager"
          v-model="planId"
          :placeholder="t('attendanceBatch.selectTimetableVersion')"
        >
          <el-option
            v-for="item in plans"
            :key="item.id"
            :label="`${item.version} · ${item.name} · ${planStatusLabels[item.status]}`"
            :value="item.id"
          >
            <span>{{ item.version }} · {{ item.name }}</span>
            <el-tag
              size="small"
              :type="item.status === 'Published' ? 'success' : 'warning'"
              >{{ planStatusLabels[item.status] }}</el-tag
            >
          </el-option>
        </el-select>
      </div>
    </section>

    <TimetableResourceFilters :state="timetableResourceFilters" />

    <section v-loading="loading" class="timetable-sheet">
      <el-empty
        v-if="isPublic && publicOptionsLoaded && !loading && !timetable && !classId"
        :description="!termId ? t('timetableTemplate.noTermsAvailable') : filteredClasses.length ? t('timetableTemplate.selectClassToView') : t('timetableTemplate.noMatchingClasses')"
      />
      <div v-if="timetable" class="timetable-toolbar">
        <div>
          <el-radio-group v-model="viewMode" size="small">
            <el-radio-button value="overview">{{
              t("attendanceBatch.overview")
            }}</el-radio-button>
            <el-radio-button value="week">{{
              t("attendanceBatch.weekView")
            }}</el-radio-button>
            <el-radio-button value="day">{{
              t("attendanceBatch.dayView")
            }}</el-radio-button>
          </el-radio-group>
          <div v-if="viewMode !== 'overview'" class="week-switcher">
            <el-button
              :icon="ArrowLeft"
              circle
              size="small"
              :aria-label="t('attendanceBatch.previousWeek')"
              :disabled="selectedWeek <= 1"
              @click="changeWeek(-1)"
            />
            <el-select
              v-model="selectedWeek"
              size="small"
              :aria-label="t('attendanceBatch.selectTeachingWeek')"
            >
              <el-option
                v-for="week in totalWeeks"
                :key="week"
                :label="weekLabel(week)"
                :value="week"
              />
            </el-select>
            <el-button
              :icon="ArrowRight"
              circle
              size="small"
              :aria-label="t('attendanceBatch.nextWeek')"
              :disabled="selectedWeek >= totalWeeks"
              @click="changeWeek(1)"
            />
            <el-button
              v-if="currentTermWeek"
              size="small"
              :disabled="selectedWeek === currentTermWeek"
              @click="selectedWeek = currentTermWeek"
            >
              {{ t("attendanceBatch.goToCurrentWeek") }}
            </el-button>
          </div>
          <el-select
            v-if="viewMode === 'day'"
            v-model="selectedDay"
            size="small"
          >
            <el-option
              v-for="day in 7"
              :key="day"
              :label="weekdays[day]"
              :value="day"
            />
          </el-select>
        </div>
        <div>
          <el-button
            v-if="isMine"
            :icon="Calendar"
            @click="calendar?.openCalendarSubscription()"
          >
            {{ t("attendanceBatch.subscribeToCalendar") }}
          </el-button>
          <el-button :icon="Download" @click="exportExcel">{{
            t("teacherRoster.export")
          }}</el-button>
          <el-button
            :icon="Document"
            :loading="exportingPdf"
            @click="exportPdf"
            >{{ t("attendanceBatch.exportPDF") }}</el-button
          >
        </div>
      </div>

      <div v-if="timetable" class="timetable-export-area">
        <div class="sheet-meta">
          <div>
            <strong>{{ timetable.subject.name }}</strong>
            <span>
              {{ timetable.subject.code }}
              <template v-if="timetable.subject.collegeName">
                · {{ timetable.subject.collegeName }}</template
              >
              <template v-if="timetable.subject.majorName">
                · {{ timetable.subject.majorName }}</template
              >
              <template v-if="timetable.subject.description">
                · {{ timetable.subject.description }}</template
              >
            </span>
          </div>
          <div v-if="timetable.student">
            <strong>{{ timetable.student.name }}</strong>
            <span>{{ timetable.student.studentNumber }}</span>
          </div>
          <div>
            <strong>{{ timetable.term.name }}</strong>
            <span v-if="timetable.plan">
              {{ timetable.plan.version }} ·
              {{ planStatusLabels[timetable.plan.status] }}
              <template v-if="timetable.plan.publishedAt">
                {{
                  t("timetableTemplate.publishedTime", {
                    time: new Date(timetable.plan.publishedAt).toLocaleString(
                      getDisplayLocale(),
                    ),
                  })
                }}
              </template>
              <template v-if="examEntries.length">
                {{
                  t("timetableTemplate.countExamsIncluded", {
                    count: examEntries.length,
                  })
                }}
              </template>
              <template v-if="experimentEntries.length">
                {{
                  t("timetableTemplate.countLabsIncluded", {
                    count: experimentEntries.length,
                  })
                }}
              </template>
            </span>
            <span v-else-if="examEntries.length || experimentEntries.length">
              {{
                t("timetableTemplate.theRegularTimetableHasNotBeenPublished")
              }}
              <template v-if="examEntries.length">
                {{
                  t("timetableTemplate.countExamsLoaded", {
                    count: examEntries.length,
                  })
                }}</template
              >
              <template v-if="experimentEntries.length">
                {{
                  t("timetableTemplate.countLabsLoaded", {
                    count: experimentEntries.length,
                  })
                }}</template
              >
            </span>
            <span v-else>{{
              t("attendanceBatch.thisTermSTimetableHasNotBeenPublished")
            }}</span>
          </div>
        </div>

        <TimetableFlexibleCourses
          v-if="timetable?.flexibleCourses?.length"
          :courses="timetable.flexibleCourses"
        />

        <div
          v-if="
            (viewMode === 'week' && hasTimedEntries) ||
            (viewMode === 'overview' &&
              (hasOverviewCourseEntries ||
                sortedExamEntries.length ||
                sortedExperimentEntries.length))
          "
          class="timetable-view-section"
        >
          <div class="view-context">
            <div>
              <strong>{{
                viewMode === "overview"
                  ? t("attendanceBatch.fullTermOverview")
                  : selectedWeekLabel
              }}</strong>
              <span>
                {{
                  viewMode === "overview"
                    ? t(
                        "attendanceBatch.regularClassesAreShownByPeriodFollowedByExamsAndLabsByDate",
                      )
                    : t("timetableTemplate.countClassesExamsAndLabsThisWeek", {
                        count: weekEntries.length,
                      })
                }}
              </span>
            </div>
            <small v-if="viewMode === 'overview'">{{
              t(
                "attendanceBatch.courseCardsShowTheWeekRangeAndOddEvenWeekPattern",
              )
            }}</small>
            <small v-else-if="!weekEntries.length">{{
              t("attendanceBatch.noClassesExamsOrLabsThisWeek")
            }}</small>
          </div>
          <TimetableGrid
            :entries="visibleGridEntries"
            :max-periods="maxPeriods"
            :slot-map="slotMap"
            :weekdays="weekdays"
            :weekday-date="weekdayDate"
            :experiment-mode="experimentMode"
            :location="location"
            :entry-timing="entryTiming"
          />
        </div>
        <TimetableGrid
          v-else-if="viewMode === 'day' && hasTimedEntries"
          :entries="dayEntries"
          :selected-day="selectedDay"
          :selected-day-date="selectedDayDate"
          :selected-week-label="selectedWeekLabel"
          :max-periods="maxPeriods"
          :slot-map="slotMap"
          :weekdays="weekdays"
          :weekday-date="weekdayDate"
          :experiment-mode="experimentMode"
          :location="location"
          :entry-timing="entryTiming"
        />
        <el-empty
          v-else-if="
            timetable &&
            !loading &&
            !hasTimedEntries &&
            !timetable.flexibleCourses?.length
          "
          :description="
            timetable.plan
              ? t('timetableTemplate.thisTimetableHasNoCoursesExamsOrLabsYet')
              : t(
                  'timetableTemplate.noTimetableExamOrLabScheduleHasBeenPublishedForThisTerm',
                )
          "
        />

        <TimetableActivityOverview
          v-if="viewMode === 'overview'"
          :sorted-exam-entries="sortedExamEntries"
          :sorted-experiment-entries="sortedExperimentEntries"
          :weekdays="weekdays"
          :format-activity-date="formatActivityDate"
          :format-exam-date="formatExamDate"
          :location="location"
          :experiment-mode="experimentMode"
        />
      </div>
    </section>

    <CalendarSubscriptionDialog v-if="isMine" ref="calendar" />
  </main>
</template>
<style scoped src="./TimetableView.css"></style>
