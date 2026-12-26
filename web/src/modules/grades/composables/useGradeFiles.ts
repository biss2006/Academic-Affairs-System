import { ref, useTemplateRef } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http from "../../../api/http";
import { downloadApiFile, importExcel } from "../../../api/excel";
import type CustomExportDialog from "../../../components/CustomExportDialog.vue";

export function useGradeFiles(
  currentSheet: () => { id: string; courseCode: string; taskNumber: string },
  withGradeRegister: (action: () => Promise<void>) => Promise<boolean>,
  loadDetail: () => Promise<unknown>,
) {
  const { t } = useI18n();
  const exportDialog = useTemplateRef<InstanceType<typeof CustomExportDialog>>("exportDialog");
  const exportSheetId = ref<string>();
  const importFileInput = useTemplateRef<HTMLInputElement>("importFileInput");

  function downloadTemplate() {
    return withGradeRegister(() =>
      downloadApiFile(
        `/grades/sheets/${currentSheet().id}/template`,
        t("gradesScript.gradeImportTemplateXlsx"),
      ),
    );
  }

  function openGradeExport() {
    return withGradeRegister(async () => {
      const { id, courseCode, taskNumber } = currentSheet();
      const { data } = await http.get<string[]>(`/grades/sheets/${id}/export.xlsx`, {
        params: { columnsOnly: true },
      });
      exportSheetId.value = id;
      exportDialog.value?.open(data, t("gradesScript.gradeExportFile", { courseCode, taskNumber }));
    });
  }

  function exportGrades(columns: number[], filename: string, format: string) {
    const id = exportSheetId.value;
    if (!id) return;
    return withGradeRegister(async () => {
      await downloadApiFile(`/grades/sheets/${id}/export.xlsx`, filename, {
        params: { columns: columns.join(","), format },
      }, filename);
      ElMessage.success(t("gradesScript.gradesExported"));
    });
  }

  function chooseImportFile() {
    importFileInput.value?.click();
  }

  async function handleImport(event: Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    input.value = "";
    await withGradeRegister(async () => {
      const result = await importExcel(`/grades/sheets/${currentSheet().id}/import`, file);
      ElMessage.success(t("gradesScript.imported", { count: result.data.updated }));
      await loadDetail();
    });
  }

  return { downloadTemplate, openGradeExport, exportGrades, chooseImportFile, handleImport };
}
