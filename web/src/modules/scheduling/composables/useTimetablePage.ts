import { useTimetableCalendar } from "../composables/useTimetableCalendar"
import { useTimetableQuery } from "../composables/useTimetableQuery"
import CalendarSubscriptionDialog from "../components/CalendarSubscriptionDialog.vue"
import { useI18n } from "vue-i18n"
import { ref } from "vue"
import { apiErrorMessage } from "../../../api/http"
import { downloadApiFile } from "../../../api/excel"

export function useTimetablePage() {
  const { t } = useI18n();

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

  const timetableResourceFilters = {
    t, isMine, isTeacherView, isManager, terms, colleges, campuses, termId, planId, resourceType,
    grade, collegeId, majorId, classId, teacherId, campusId, buildingId, classroomId, grades,
    filteredMajors, filteredClasses, filteredTeachers, filteredBuildings, filteredClassrooms,
    batchResources, onGradeChanged, onCollegeChanged, onMajorChanged, onCampusChanged,
    onBuildingChanged, onResourceTypeChanged, resourcesReady,
  }

  return {
    t, isMine, isPublic, isTeacherView, isTeacher, isManager, loading, publicOptionsLoaded, terms,
    plans, termId, planId, classId, timetable, moodleCourses, moodleCoursesLoading, isStudentMine,
    filteredClasses, exportingPdf, calendar, viewMode, selectedWeek, selectedDay, weekdays,
    planStatusLabels, slotMap, examEntries, experimentEntries, hasTimedEntries, maxPeriods,
    totalWeeks, currentTermWeek, weekEntries, dayEntries, sortedExamEntries, sortedExperimentEntries,
    visibleGridEntries, hasOverviewCourseEntries, selectedWeekLabel, selectedDayDate, entryTiming,
    formatExamDate, formatActivityDate, experimentMode, location, weekLabel, weekdayDate, changeWeek,
    exportExcel, exportPdf, timetableResourceFilters,
  }
}
