import { computed, ref } from "vue"
import { useI18n } from "vue-i18n"
import type { OfferingRoster, RosterStudent } from "../types/roster"
import http, { apiErrorMessage } from "../../../api/http"

export type OfferingRosterDrawerProps = {
  formatDateTime: (value: string) => string;
  refreshRound: () => Promise<void>;
}

export function useOfferingRosterDrawer(props: Readonly<OfferingRosterDrawerProps>) {
  const { t } = useI18n();
  const rosterDrawer = ref(false);
  const proxyDialog = ref(false);
  const roster = ref<OfferingRoster | null>(null);
  const rosterLoading = ref(false);
  const rosterKeyword = ref("");
  const rosterGrade = ref<number | undefined>();
  const rosterMajorId = ref<string | undefined>();
  const rosterClassId = ref<string | undefined>();
  const rosterStudentPage = ref(1);
  const rosterWaitlistPage = ref(1);
  const rosterPageSize = 20;
  const eligibleStudents = ref<RosterStudent[]>([]);
  const eligibleTotal = ref(0);
  const eligiblePage = ref(1);
  const eligibleLoading = ref(false);
  const proxySubmitting = ref(false);
  const studentKeyword = ref("");
  const selectedStudentIds = ref<string[]>([]);
  const rosterClasses = computed(() =>
    (roster.value?.filterOptions?.classes ?? []).filter(
      (item) => !rosterMajorId.value || item.majorId === rosterMajorId.value,
    ),
  );
  async function showRoster(offeringId: string) {
    rosterKeyword.value = "";
    rosterGrade.value = undefined;
    rosterMajorId.value = undefined;
    rosterClassId.value = undefined;
    rosterStudentPage.value = 1;
    rosterWaitlistPage.value = 1;
    roster.value = null;
    rosterDrawer.value = true;
    await loadRoster(offeringId);
  }

  let rosterVersion = 0;
  async function loadRoster(offeringId: string) {
    const version = ++rosterVersion;
    rosterLoading.value = true;
    try {
      const result = (
        await http.get(`/course-selections/offerings/${offeringId}/roster`, {
          params: {
            keyword: rosterKeyword.value.trim() || undefined,
            grade: rosterGrade.value,
            majorId: rosterMajorId.value,
            administrativeClassId: rosterClassId.value,
            studentPage: rosterStudentPage.value,
            studentPageSize: rosterPageSize,
            waitlistPage: rosterWaitlistPage.value,
            waitlistPageSize: rosterPageSize,
          },
        })
      ).data;
      if (version === rosterVersion) roster.value = result;
    } catch (error) {
      if (version !== rosterVersion) return;
      ElMessage.error(apiErrorMessage(error));
    } finally {
      if (version === rosterVersion) rosterLoading.value = false;
    }
  }

  function filterRoster() {
    rosterStudentPage.value = 1;
    rosterWaitlistPage.value = 1;
    if (roster.value) void loadRoster(roster.value.id);
  }

  async function openProxyEnrollment() {
    studentKeyword.value = "";
    selectedStudentIds.value = [];
    eligiblePage.value = 1;
    proxyDialog.value = true;
    await loadEligibleStudents();
  }

  async function loadEligibleStudents(page = eligiblePage.value) {
    if (!roster.value) return;
    eligibleLoading.value = true;
    eligiblePage.value = page;
    try {
      const { data } = await http.get(
        `/course-selections/offerings/${roster.value.id}/eligible-students`,
        {
          params: {
            keyword: studentKeyword.value.trim() || undefined,
            page,
            pageSize: 20,
          },
        },
      );
      eligibleStudents.value = data.items;
      eligibleTotal.value = data.total;
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      eligibleLoading.value = false;
    }
  }

  function onEligibleSelectionChanged(rows: RosterStudent[]) {
    selectedStudentIds.value = rows.map((item) => item.id);
  }

  async function proxyEnroll() {
    if (!roster.value || selectedStudentIds.value.length === 0) {
      ElMessage.warning(t("courseSelectionScript.selectAtLeastOneStudent"));
      return;
    }
    proxySubmitting.value = true;
    try {
      const { data } = await http.post(
        `/course-selections/offerings/${roster.value.id}/admin-enrollments`,
        { studentIds: selectedStudentIds.value },
      );
      ElMessage.success(
        t("courseSelectionScript.enrolled", { count: data.enrolledCount }),
      );
      proxyDialog.value = false;
      await loadRoster(roster.value.id);
      await props.refreshRound();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      proxySubmitting.value = false;
    }
  }

  const forceDialog = ref(false);
  const forceSubmitting = ref(false);

  function openForceEnrollment() {
    studentKeyword.value = "";
    selectedStudentIds.value = [];
    eligiblePage.value = 1;
    forceDialog.value = true;
    loadForceEligibleStudents();
  }

  async function loadForceEligibleStudents(page = eligiblePage.value) {
    if (!roster.value) return;
    eligibleLoading.value = true;
    eligiblePage.value = page;
    try {
      const { data } = await http.get(
        `/course-selections/offerings/${roster.value.id}/eligible-students`,
        {
          params: {
            keyword: studentKeyword.value.trim() || undefined,
            page,
            pageSize: 20,
            forceMode: true,
          },
        },
      );
      eligibleStudents.value = data.items;
      eligibleTotal.value = data.total;
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      eligibleLoading.value = false;
    }
  }

  async function forceEnrollSubmit() {
    if (!roster.value || selectedStudentIds.value.length === 0) {
      ElMessage.warning(t("courseSelectionScript.selectAtLeastOneStudent"));
      return;
    }
    forceSubmitting.value = true;
    try {
      const { data } = await http.post(
        `/course-selections/offerings/${roster.value.id}/force-enroll`,
        { studentIds: selectedStudentIds.value },
      );
      ElMessage.success(
        t("courseSelectionScript.forced", { count: data.enrolledCount }),
      );
      forceDialog.value = false;
      await loadRoster(roster.value.id);
      await props.refreshRound();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      forceSubmitting.value = false;
    }
  }

  async function removeFromRoster(studentId: string) {
    const student = roster.value?.students.find(item => item.id === studentId);
    if (!roster.value || !student) return;
    try {
      await ElMessageBox.confirm(
        t("courseSelectionScript.removeStudent", {
          number: student.studentNumber,
          name: student.name,
          course: roster.value.courseName,
        }),
        t("courseSelectionScript.adjustClassRoster"),
        {
          type: "warning",
          confirmButtonText: t("courseSelectionScript.confirmRemoval"),
          cancelButtonText: t("courseSelectionScript.cancel"),
        },
      );
      await http.delete(
        `/course-selections/offerings/${roster.value.id}/admin-enrollments/${student.id}`,
      );
      ElMessage.success(t("courseSelectionScript.removedFromTheClassRoster"));
      await loadRoster(roster.value.id);
      await props.refreshRound();
    } catch (error) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  async function removeFromWaitlist(studentId: string) {
    const student = roster.value?.waitlist.find(item => item.id === studentId);
    if (!roster.value || !student) return;
    try {
      await ElMessageBox.confirm(
        t("courseSelectionScript.removeWaitlist", {
          number: student.studentNumber,
          name: student.name,
          course: roster.value.courseName,
        }),
        t("courseSelectionScript.adjustWaitlist"),
        {
          type: "warning",
          confirmButtonText: t("courseSelectionScript.confirmRemoval"),
          cancelButtonText: t("courseSelectionScript.cancel"),
        },
      );
      await http.delete(
        `/course-selections/offerings/${roster.value.id}/waitlist/${student.id}`,
      );
      ElMessage.success(t("courseSelectionScript.removedFromTheWaitlist"));
      await loadRoster(roster.value.id);
      await props.refreshRound();
    } catch (error) {
      if (error !== "cancel" && error !== "close")
        ElMessage.error(apiErrorMessage(error));
    }
  }

  const rosterEnrollmentDialogs = {
    t, proxyDialog, roster, eligibleStudents, eligibleTotal, eligiblePage, eligibleLoading,
    proxySubmitting, studentKeyword, selectedStudentIds, loadEligibleStudents,
    onEligibleSelectionChanged, proxyEnroll, forceDialog, forceSubmitting, loadForceEligibleStudents,
    forceEnrollSubmit,
  }

  return {
    t, rosterDrawer, roster, rosterLoading, rosterKeyword, rosterGrade, rosterMajorId, rosterClassId,
    rosterStudentPage, rosterWaitlistPage, rosterPageSize, rosterClasses, showRoster, loadRoster,
    filterRoster, openProxyEnrollment, openForceEnrollment, removeFromRoster, removeFromWaitlist,
    rosterEnrollmentDialogs,
  }
}
