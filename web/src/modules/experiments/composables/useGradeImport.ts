import { useTemplateRef, type Ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import { apiErrorMessage } from "../../../api/http";
import { downloadApiFile, importExcel } from "../../../api/excel";
import type { ExperimentGradeSheet } from "../gradeRecords";

export function useGradeImport(
  detail: Ref<ExperimentGradeSheet | undefined>,
  saving: Ref<boolean>,
  autoSaving: Ref<boolean>,
  loadDetail: () => Promise<void>,
) {
  const { t } = useI18n();
  const importFileInput = useTemplateRef<HTMLInputElement>("importFileInput");
  let target: ExperimentGradeSheet | undefined;

  async function downloadTemplate() {
    if (!detail.value?.canEdit) return;
    try {
      await downloadApiFile(
        `/experiment-grades/sheets/${detail.value.id}/template`,
        t("experimentGradesScript.labGradeImportTemplateXlsx"),
      );
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    }
  }

  function chooseImportFile() {
    target = detail.value;
    importFileInput.value?.click();
  }

  async function handleImport() {
    const input = importFileInput.value;
    const file = input?.files?.[0];
    if (input) input.value = "";
    const sheet = target;
    target = undefined;
    if (!file || !sheet?.canEdit || detail.value !== sheet || saving.value || autoSaving.value) return;
    saving.value = true;
    try {
      const result = await importExcel(`/experiment-grades/sheets/${sheet.id}/import`, file);
      if (detail.value !== sheet) return;
      ElMessage.success(t("experimentGradesScript.imported", { count: result.data.updated }));
      await loadDetail();
    } catch (error) {
      ElMessage.error(apiErrorMessage(error));
    } finally {
      saving.value = false;
    }
  }

  return { chooseImportFile, handleImport, downloadTemplate };
}
