import { useCursorPaging } from "../../../composables/useCursorPaging";
import { useI18n } from "vue-i18n";
import { computed, onUnmounted, reactive, ref, type Ref } from "vue";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";

interface Recipient {
  id: string;
  displayName: string;
  userName: string;
  number?: string;
  className?: string;
  collegeName?: string;
}

interface Composer {
  audienceType: string;
  audienceName: string;
  recipientCount: number;
  canFilterRecipients?: boolean;
  maximumSelectedRecipients?: number;
  teachingTasks: {
    id: string; taskNumber: string; courseName: string; termName: string;
    collegeId?: string; recipientCount?: number;
  }[];
  colleges?: { id: string; name: string }[];
  administrativeClasses?: { id: string; name: string; grade: number; collegeId: string }[];
  roles?: { value: string; label: string }[];
}

export function useNotificationRecipients(teachingTaskId: Ref<string | undefined>) {
  const { t } = useI18n();
  const composerLoading = ref(false);
  const recipientLoading = ref(false);
  const {
    page: recipientPage, cursors: recipientCursors, nextCursor: nextRecipientCursor, hasMore: recipientHasMore,
    nextPage: nextRecipientPage, previousPage: previousRecipientPage, resetCursor: resetRecipientCursor,
  } = useCursorPaging(reactive({ page: 1 }), recipientLoading, () => loadRecipients());
  const recipientPageSize = 30;
  const composer = ref<Composer>();
  const recipientMode = ref<"Scope" | "Filtered" | "Selected">("Scope");
  const recipientItems = ref<Recipient[]>([]);
  const recipientTotal = ref(0);
  const selectedRecipients = ref<Recipient[]>([]);
  const recipientFilters = reactive({
    collegeId: undefined as string | undefined,
    role: undefined as string | undefined,
    administrativeClassId: undefined as string | undefined,
    teachingTaskId: undefined as string | undefined,
    keyword: "",
  });

  const selectedTask = computed(() =>
    composer.value?.teachingTasks?.find(
      (task) => task.id === teachingTaskId.value,
    ),
  );
  const isAdministratorComposer = computed(
    () => composer.value?.canFilterRecipients === true,
  );
  const recipientCount = computed(() => {
    if (composer.value?.audienceType === "TeachingTask") {
      return selectedTask.value?.recipientCount ?? 0;
    }
    if (recipientMode.value === "Filtered") return recipientTotal.value;
    if (recipientMode.value === "Selected")
      return selectedRecipients.value.length;
    return composer.value?.recipientCount ?? 0;
  });
  const audienceName = computed(() => {
    if (composer.value?.audienceType === "TeachingTask") {
      return selectedTask.value
        ? `${selectedTask.value.taskNumber} · ${selectedTask.value.courseName}`
        : t("notificationBatch.selectATeachingClass");
    }
    if (recipientMode.value === "Filtered")
      return t("notificationBatch.currentFilteredResults");
    if (recipientMode.value === "Selected") {
      return selectedRecipients.value.length
        ? t("notificationBatch.countSelectedRecipients", {
            count: selectedRecipients.value.length,
          })
        : t("notificationBatch.noRecipientsSelected");
    }
    return (
      composer.value?.audienceName ?? t("notificationBatch.loadingRecipientScope")
    );
  });
  const visibleClasses = computed(() =>
    (composer.value?.administrativeClasses ?? []).filter(
      (item) =>
        !recipientFilters.collegeId ||
        item.collegeId === recipientFilters.collegeId,
    ),
  );
  const visibleTasks = computed(() =>
    (composer.value?.teachingTasks ?? []).filter(
      (item) =>
        !recipientFilters.collegeId ||
        item.collegeId === recipientFilters.collegeId,
    ),
  );
  const selectedRecipientIds = computed(
    () => new Set(selectedRecipients.value.map((item) => item.id)),
  );
  let recipientRequest = 0;
  let disposed = false;
  onUnmounted(() => {
    disposed = true;
    recipientRequest++;
  });

  async function loadComposer() {
    if (composerLoading.value || composer.value) return;
    composerLoading.value = true;
    try {
      composer.value = (await http.get<Composer>("/notifications/composer")).data;
      if (!disposed && isAdministratorComposer.value) {
        await loadRecipients(true);
      }
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      composerLoading.value = false;
    }
  }

  function recipientParams() {
    return {
      collegeId: recipientFilters.collegeId || undefined,
      role: recipientFilters.role || undefined,
      administrativeClassId: recipientFilters.administrativeClassId || undefined,
      teachingTaskId: recipientFilters.teachingTaskId || undefined,
      keyword: recipientFilters.keyword.trim() || undefined,
      cursor: recipientCursors.value.at(-1),
      pageSize: recipientPageSize,
    };
  }

  async function loadRecipients(reset = false) {
    if (!isAdministratorComposer.value) return;
    const request = ++recipientRequest;
    if (reset) resetRecipientCursor();
    recipientLoading.value = true;
    try {
      const { data } = await http.get("/notifications/recipients", {
        params: recipientParams(),
      });
      if (request !== recipientRequest) return;
      recipientItems.value = data.items;
      recipientTotal.value = data.total;
      recipientHasMore.value = data.hasMore;
      nextRecipientCursor.value = data.nextCursor;
    } catch (error) {
      if (request === recipientRequest) ElMessage.error(apiErrorMessage(error));
    } finally {
      if (request === recipientRequest) recipientLoading.value = false;
    }
  }

  async function changeRecipientMode(value: "Scope" | "Filtered" | "Selected") {
    recipientMode.value = value;
    if (value !== "Scope") await loadRecipients(true);
  }

  function onCollegeChange() {
    recipientFilters.administrativeClassId = undefined;
    recipientFilters.teachingTaskId = undefined;
    loadRecipients(true);
  }

  function isRecipientSelected(recipient: Recipient) {
    return selectedRecipientIds.value.has(recipient.id);
  }

  function toggleRecipient(recipient: Recipient) {
    if (isRecipientSelected(recipient)) {
      selectedRecipients.value = selectedRecipients.value.filter(
        (item) => item.id !== recipient.id,
      );
      return;
    }
    const maximum = composer.value?.maximumSelectedRecipients ?? 500;
    if (selectedRecipients.value.length >= maximum) {
      ElMessage.warning(
        t("notificationBatch.atMostCountRecipientsCanBeSelectedPerMessage", {
          count: maximum,
        }),
      );
      return;
    }
    selectedRecipients.value = [...selectedRecipients.value, recipient];
  }

  function removeSelectedRecipient(recipientId: string) {
    selectedRecipients.value = selectedRecipients.value.filter(
      (item) => item.id !== recipientId,
    );
  }


  return {
    composer, composerLoading, loadComposer, recipientMode, recipientCount, audienceName,
    recipientLoading, recipientItems, recipientTotal, recipientFilters, selectedRecipients,
    recipientCursors, recipientPage, recipientHasMore, nextRecipientPage, previousRecipientPage,
    isAdministratorComposer, visibleClasses, visibleTasks, loadRecipients, changeRecipientMode,
    onCollegeChange, isRecipientSelected, toggleRecipient, removeSelectedRecipient,
  };
}
