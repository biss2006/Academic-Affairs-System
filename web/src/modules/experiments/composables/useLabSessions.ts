import { useI18n } from "vue-i18n";
import { ElMessage, ElMessageBox } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import type { SessionTime } from "../types/sessions";

export function useLabSessions(load: () => Promise<void>) {
  const { t } = useI18n();
  function formatSessionTime(session: SessionTime) {
    return t("experimentsScript.sessionTime", {
      date: session.sessionDate,
      start: session.startPeriod,
      end: session.startPeriod + session.periodCount - 1,
    });
  }

  async function cancelSession(status: string, session: SessionTime & { id: string }) {
    try {
      await ElMessageBox.confirm(
        status === "Draft"
          ? t("experimentsScript.thisUnpublishedSessionWillBeDeleted")
          : t(
              "experimentsScript.thisSessionAndExistingBookingsWillBeCancelledAndStudentsNotified",
            ),
        t("experimentsScript.sessionTitle", {
          action:
            status === "Draft"
              ? t("experimentsScript.delete")
              : t("experimentsScript.cancel"),
          time: formatSessionTime(session),
        }),
        {
          confirmButtonText: t("experimentsScript.confirm"),
          cancelButtonText: t("experimentsScript.back"),
          type: "warning",
        },
      );
      await http.delete(`/experiments/sessions/${session.id}`);
      ElMessage.success(
        status === "Draft"
          ? t("experimentsScript.sessionDeleted")
          : t("experimentsScript.sessionCancelled"),
      );
      await load();
    } catch (error) {
      if (error === "cancel" || error === "close") return;
      ElMessage.error(apiErrorMessage(error));
    }
  }

  return { formatSessionTime, cancelSession };
}
