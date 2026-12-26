import { ElMessage } from "element-plus";
import { apiErrorMessage } from "../../../api/http";

export async function safe(action: () => Promise<void>) {
  try {
    await action();
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}
