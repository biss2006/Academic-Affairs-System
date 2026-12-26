import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { usePublicationPolling } from "../composables/usePublicationPolling";
import type { Ref } from "vue";
import type { LabProject } from "../types/projects";

export function useProjectActions(
  draftSelectedProjectIds: Readonly<Ref<string[]>>,
  selectedProjectIds: Ref<string[]>,
  load: () => Promise<void>,
) {
  const { t } = useI18n();
  const pollPublishJob = usePublicationPolling(load);

  async function publishProject(project: LabProject) {
    try {
      await ElMessageBox.confirm(
        project.arrangementMode === "Centralized"
          ? t(
              "experimentsScript.afterPublicationEnrolledStudentsCanSeeAllScheduledLabSessions",
            )
          : t(
              "experimentsScript.afterPublicationEnrolledStudentsCanBookOpenSessionsImmediately",
            ),
        t("experimentsScript.publishTitle", { name: project.name }),
        {
          confirmButtonText: t("experimentsScript.confirmPublication"),
          cancelButtonText: t("experimentsScript.notNow"),
          type: "warning",
        },
      );
      await http.post(`/experiments/${project.id}/publish`);
      ElMessage.success(t("experimentsScript.labProjectPublished"));
      await load();
    } catch (error) {
      if (error === "cancel" || error === "close") return;
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function closeProject(project: LabProject) {
    try {
      await ElMessageBox.confirm(
        t(
          "experimentsScript.existingArrangementsAndBookingsRemainButStudentsCannotMakeNewBookings",
        ),
        t("experimentsScript.closeTitle", { name: project.name }),
        {
          confirmButtonText: t("experimentsScript.confirmClosing"),
          cancelButtonText: t("experimentsScript.cancel"),
          type: "warning",
        },
      );
      await http.post(`/experiments/${project.id}/close`);
      ElMessage.success(t("experimentsScript.labProjectClosed"));
      await load();
    } catch (error) {
      if (error === "cancel" || error === "close") return;
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function deleteProject(project: LabProject) {
    try {
      await ElMessageBox.confirm(
        t(
          "experimentsScript.draftProjectsAndTheirUnpublishedSessionsWillBeDeleted",
        ),
        t("experimentsScript.deleteTitle", { name: project.name }),
        {
          confirmButtonText: t("experimentsScript.delete"),
          cancelButtonText: t("experimentsScript.cancel"),
          type: "error",
        },
      );
      await http.delete(`/experiments/${project.id}`);
      ElMessage.success(t("experimentsScript.labProjectDeleted"));
      await load();
    } catch (error) {
      if (error === "cancel" || error === "close") return;
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function publishSelectedProjects() {
    const ids = draftSelectedProjectIds.value;
    if (!ids.length) return;
    try {
      await ElMessageBox.confirm(
        t("experimentsScript.publishBatch", { count: ids.length }),
        t("experimentsScript.publishLabProjectsInBulk"),
        {
          confirmButtonText: t("experimentsScript.confirmPublication"),
          cancelButtonText: t("experimentsScript.cancel"),
          type: "warning",
        },
      );
      const { data } = await http.post("/experiments/batch/publish", {
        projectIds: ids,
      });
      ElMessage.success(
        t("experimentsScript.publishJobs", { count: ids.length }),
      );
      selectedProjectIds.value = [];
      void pollPublishJob(data.jobId);
    } catch (error) {
      if (error === "cancel" || error === "close") return;
      ElMessage.error(apiErrorMessage(error));
    }
  }

  async function deleteSelectedProjects() {
    const ids = draftSelectedProjectIds.value;
    if (!ids.length) return;
    try {
      await ElMessageBox.confirm(
        t("experimentsScript.deleteBatch", { count: ids.length }),
        t("experimentsScript.deleteLabProjectsInBulk"),
        {
          confirmButtonText: t("experimentsScript.delete"),
          cancelButtonText: t("experimentsScript.cancel"),
          type: "error",
        },
      );
      await http.delete("/experiments/batch", { data: { projectIds: ids } });
      ElMessage.success(t("experimentsScript.deleted", { count: ids.length }));
      selectedProjectIds.value = [];
      await load();
    } catch (error) {
      if (error === "cancel" || error === "close") return;
      ElMessage.error(apiErrorMessage(error));
    }
  }

  return { publishProject, closeProject, deleteProject, publishSelectedProjects, deleteSelectedProjects };
}
