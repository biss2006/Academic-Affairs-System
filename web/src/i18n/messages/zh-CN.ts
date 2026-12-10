import assessment from "./zh-CN/assessment.ts";
import scheduling from "./zh-CN/scheduling.ts";
import grades from "./zh-CN/grades.ts";
import exams from "./zh-CN/exams.ts";
import attendance from "./zh-CN/attendance.ts";
import approvals from "./zh-CN/approvals.ts";
import administration from "./zh-CN/administration.ts";
import core from "./zh-CN/core.ts";
import thesis from "./zh-CN/thesis.ts";
import thesisDefense from "./zh-CN/thesisDefense.ts";
import thesisArchive from "./zh-CN/thesisArchive.ts";
import filePreview from "./zh-CN/filePreview.ts";

export default {
  ...assessment,
  ...scheduling,
  ...grades,
  ...exams,
  ...attendance,
  ...approvals,
  ...administration,
  ...core,
  ...thesis,
  ...thesisDefense,
  ...thesisArchive,
  ...filePreview,
};
