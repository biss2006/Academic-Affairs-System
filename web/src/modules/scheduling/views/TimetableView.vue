<script setup lang="ts">
import { getDisplayLocale } from "../../../i18n";
import TimetableFlexibleCourses from "../components/TimetableFlexibleCourses.vue";
import TimetableActivityOverview from "../components/TimetableActivityOverview.vue";
import { useTimetableCalendar } from "../composables/useTimetableCalendar";
import { useTimetableQuery } from "../composables/useTimetableQuery";
import TimetableGrid from "../components/TimetableGrid.vue";
import CalendarSubscriptionDialog from "../components/CalendarSubscriptionDialog.vue";
import { useI18n } from "vue-i18n";
const { t } = useI18n();
import { ref } from "vue";
import {
  ArrowLeft,
  ArrowRight,
  Calendar,
  Document,
  Download,
} from "@element-plus/icons-vue";
import { apiErrorMessage } from "../../../api/http";
import { downloadApiFile } from "../../../api/excel";
import TimetableBatchExport from "../components/TimetableBatchExport.vue";
import {
  academicTermLabel,
  academicTermOptionClass,
} from "../../../utils/academicTerms";
import { branding } from "../../../config/branding";

const {
  isMine, isPublic, isTeacherView, isTeacher,
  teacherIdParam, isManager, loading, publicOptionsLoaded, terms,
  colleges, campuses, plans,
  termId, planId, resourceType, grade, collegeId,
  majorId, classId, teacherId, campusId, buildingId,
  classroomId, timetable, moodleCourses, moodleCoursesLoading, isStudentMine,
  grades, filteredMajors, filteredClasses, filteredTeachers, filteredBuildings,
  filteredClassrooms, selectedResourceId, batchResources, onGradeChanged, onCollegeChanged,
  onMajorChanged, onCampusChanged, onBuildingChanged, onResourceTypeChanged, resourcesReady,
} = useTimetableQuery();
const exportingPdf = ref(false);
const calendar = ref<InstanceType<typeof CalendarSubscriptionDialog>>();
const {
  viewMode, selectedWeek, selectedDay, weekdays,
  planStatusLabels, slotMap, examEntries, experimentEntries,
  hasTimedEntries, maxPeriods, totalWeeks, currentTermWeek,
  weekEntries, dayEntries, sortedExamEntries, sortedExperimentEntries,
  visibleGridEntries, hasOverviewCourseEntries, selectedWeekLabel, selectedDayDate,
  entryTiming, formatExamDate, formatActivityDate, experimentMode,
  location, weekLabel, weekdayDate, changeWeek,
} = useTimetableCalendar(timetable);

async function exportExcel() {
  try {
    if (isMine.value) {
      await downloadApiFile(
        `/timetables/mine/export.xlsx?academicTermId=${termId.value}`,
        t("timetableScript.mineExcel"),
      );
    } else if (isTeacherView.value && teacherIdParam.value) {
      await downloadApiFile(
        `/timetables/teachers/${teacherIdParam.value}/export.xlsx?academicTermId=${termId.value}`,
        t("timetableScript.teacherExcel", {
          name: timetable.value?.subject?.name ?? t("timetableScript.teacher"),
        }),
      );
    } else if (isManager.value) {
      const query = new URLSearchParams({
        resourceType: resourceType.value,
        resourceId: selectedResourceId.value,
        academicTermId: termId.value,
      });
      if (planId.value) query.set("schedulePlanId", planId.value);
      await downloadApiFile(
        `/timetables/management/export.xlsx?${query}`,
        t("timetableScript.subjectExcel", {
          name:
            timetable.value?.subject?.name ?? t("timetableScript.timetable"),
        }),
      );
    } else {
      await downloadApiFile(
        `/timetables/classes/${classId.value}/export.xlsx?academicTermId=${termId.value}`,
        t("timetableScript.teacherExcel", {
          name: timetable.value?.subject?.name ?? t("timetableScript.class"),
        }),
      );
    }
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function exportPdf() {
  exportingPdf.value = true;
  try {
    if (isMine.value) {
      await downloadApiFile(
        `/timetables/mine/export.pdf?academicTermId=${termId.value}`,
        t("timetableScript.minePdf"),
      );
    } else if (isTeacherView.value && teacherIdParam.value) {
      await downloadApiFile(
        `/timetables/teachers/${teacherIdParam.value}/export.pdf?academicTermId=${termId.value}`,
        t("timetableScript.teacherPdf"),
      );
    } else if (isManager.value) {
      const query = new URLSearchParams({
        resourceType: resourceType.value,
        resourceId: selectedResourceId.value,
        academicTermId: termId.value,
      });
      if (planId.value) query.set("schedulePlanId", planId.value);
      await downloadApiFile(
        `/timetables/management/export.pdf?${query}`,
        t("timetableScript.genericPdf"),
      );
    } else {
      await downloadApiFile(
        `/timetables/classes/${classId.value}/export.pdf?academicTermId=${termId.value}`,
        t("timetableScript.classPdf"),
      );
    }
  } catch (error) {
    ElMessage.error(
      t("timetableScript.pdfError", { error: apiErrorMessage(error) }),
    );
  } finally {
    exportingPdf.value = false;
  }
}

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

    <section v-if="!isMine && !isTeacherView" class="resource-filter-panel">
      <div v-if="isManager" class="resource-type-tabs">
        <el-radio-group v-model="resourceType" @change="onResourceTypeChanged">
          <el-radio-button value="Class">{{
            t("attendanceBatch.classTimetable")
          }}</el-radio-button>
          <el-radio-button value="Teacher">{{
            t("attendanceBatch.teacherTimetable")
          }}</el-radio-button>
          <el-radio-button value="Classroom">{{
            t("attendanceBatch.venueTimetable")
          }}</el-radio-button>
        </el-radio-group>
      </div>
      <div v-if="resourceType === 'Class'" class="hierarchy-filters">
        <el-select
          v-model="grade"
          clearable
          :placeholder="t('businessLabels.allGrades')"
          @change="onGradeChanged"
        >
          <el-option
            v-for="item in grades"
            :key="item"
            :label="t('timetableTemplate.enrolledYear', { year: item })"
            :value="item"
          />
        </el-select>
        <el-select
          v-model="collegeId"
          clearable
          :placeholder="t('businessLabels.allColleges')"
          @change="onCollegeChanged"
        >
          <el-option
            v-for="item in colleges"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="majorId"
          clearable
          :placeholder="t('businessLabels.allMajors')"
          @change="onMajorChanged"
        >
          <el-option
            v-for="item in filteredMajors"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="classId"
          filterable
          :placeholder="t('auth.activation.selectClass')"
        >
          <el-option
            v-for="item in filteredClasses"
            :key="item.id"
            :label="`${item.code} · ${item.name}`"
            :value="item.id"
          />
        </el-select>
      </div>
      <div
        v-else-if="resourceType === 'Teacher'"
        class="hierarchy-filters compact"
      >
        <el-select
          v-model="collegeId"
          clearable
          :placeholder="t('businessLabels.allColleges')"
          @change="onCollegeChanged"
        >
          <el-option
            v-for="item in colleges"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="teacherId"
          filterable
          :placeholder="t('attendanceBatch.selectTeacher')"
        >
          <el-option
            v-for="item in filteredTeachers"
            :key="item.id"
            :label="`${item.teacherNumber} · ${item.name}${item.title ? ` · ${item.title}` : ''}`"
            :value="item.id"
          />
        </el-select>
      </div>
      <div v-else class="hierarchy-filters compact">
        <el-select
          v-model="campusId"
          clearable
          :placeholder="t('freeClassrooms.allCampuses')"
          @change="onCampusChanged"
        >
          <el-option
            v-for="item in campuses"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="buildingId"
          clearable
          :placeholder="t('attendanceBatch.allTeachingBuildings')"
          @change="onBuildingChanged"
        >
          <el-option
            v-for="item in filteredBuildings"
            :key="item.id"
            :label="item.name"
            :value="item.id"
          />
        </el-select>
        <el-select
          v-model="classroomId"
          filterable
          :placeholder="t('repairManagement.selectClassroom')"
        >
          <el-option
            v-for="item in filteredClassrooms"
            :key="item.id"
            :label="
              t('timetableTemplate.buildingNameCapacityPeople', {
                building: item.buildingName,
                name: item.name,
                capacity: item.capacity,
              })
            "
            :value="item.id"
          />
        </el-select>
      </div>
      <small>
        {{
          t("timetableTemplate.availableCount", {
            count:
              resourceType === "Class"
                ? filteredClasses.length
                : resourceType === "Teacher"
                  ? filteredTeachers.length
                  : filteredClassrooms.length,
          })
        }}
      </small>
      <TimetableBatchExport
        v-if="isManager && resourcesReady"
        :key="termId + ':' + resourceType"
        :resource-type="resourceType"
        :batch-resources="batchResources"
        :term-id="termId"
        :term-name="terms.find((term) => term.id === termId)?.name ?? ''"
        :plan-id="planId"
      />
    </section>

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
