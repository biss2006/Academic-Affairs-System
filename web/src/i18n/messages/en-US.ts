import assessment from "./en-US/assessment.ts";
import scheduling from "./en-US/scheduling.ts";
import grades from "./en-US/grades.ts";
import exams from "./en-US/exams.ts";
import attendance from "./en-US/attendance.ts";
import approvals from "./en-US/approvals.ts";
import administration from "./en-US/administration.ts";
import core from "./en-US/core.ts";
import thesis from "./en-US/thesis.ts";
import thesisDefense from "./en-US/thesisDefense.ts";
import thesisArchive from "./en-US/thesisArchive.ts";
import filePreview from "./en-US/filePreview.ts";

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
