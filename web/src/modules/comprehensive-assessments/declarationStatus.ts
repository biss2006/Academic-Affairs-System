import { enumCode } from "./schedule";

export const declarationStatus = (v: unknown) =>
  enumCode(v, {
    Draft: 1,
    Submitted: 2,
    CounselorApproved: 3,
    Approved: 4,
    Rejected: 5,
    Withdrawn: 6,
  });
