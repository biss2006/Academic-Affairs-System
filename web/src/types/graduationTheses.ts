export type ProposalStatus = 'NotSubmitted' | 'Pending' | 'Returned' | 'Approved'
export type ThesisArchiveStatus = 'Pending' | 'Returned' | 'Locked' | 'AdvisorPending'

export interface ThesisBatch {
  id: string
  revision: string
  name: string
  graduationYear: number
  collegeId: string
  academicTermId: string
  collegeName: string
  termName: string
  proposalDeadline: string
  manuscriptDeadline: string | null
  isOpen: boolean
  selectionEnabled: boolean
  processManagementEnabled: boolean
  qualityManagementEnabled: boolean
  advisorWeight: number
  reviewerWeight: number
  defenseWeight: number
  selectionDeadline: string | null
  studentCount: number
  pendingCount: number
  approvedCount: number
}

export interface ThesisProject {
  id: string
  batchId: string
  batchName: string
  graduationYear: number
  studentNumber: string
  studentName: string
  title: string | null
  advisorId: string | null
  advisorName: string | null
  proposalStatus: ProposalStatus
  progress: ThesisProgress
  archiveStatus?: ThesisArchiveStatus | null
  revision: string
}

export interface ProposalFile {
  id: string
  fileName: string
  length: number
}

export interface ProposalVersion {
  id: string
  version: number
  title: string
  note?: string
  status: ProposalStatus
  createdAt: string
  reviewedAt?: string
  reviewNote?: string
  files: ProposalFile[]
}

export interface ProposalDetail extends ThesisProject {
  taskReady: boolean
  proposalDeadline: string
  deadlinePassed: boolean
  canSubmit: boolean
  canReview: boolean
  submissions: ProposalVersion[]
}

export type ThesisProgress =
  | 'AwaitingManuscript' | 'AdvisorReview' | 'AdvisorReturned' | 'AwaitingReviewer'
  | 'ReviewerReview' | 'ReviewerReturned' | 'ReadyForDefense' | 'DefenseScheduled'
  | 'RevisionRequired' | 'RevisionReview' | 'RedefenseRequired' | 'ReadyToPublish' | 'Published'

export type DefenseDecision = 'Passed' | 'Revise' | 'Redefend' | 'Failed'

export interface ThesisManuscript {
  advisorScore: number | null
  reviewerScore: number | null
  id: string
  version: number
  isDefenseRevision: boolean
  createdAt: string
  studentNote: string | null
  advisorApproved: boolean | null
  advisorNote: string | null
  reviewerId: string | null
  reviewerName: string | null
  admittedToDefense: boolean | null
  reviewerNote: string | null
  files: ProposalFile[]
}

export interface DefenseResult {
  advisorScore?: number | null
  reviewerScore?: number | null
  defenseScore?: number | null
  advisorWeight?: number
  reviewerWeight?: number
  defenseWeight?: number
  decision: DefenseDecision | null
  score: number | null
  note: string | null
}

export interface DefenseRound extends DefenseResult {
  id: string
  round: number
  manuscriptId: string
  panelId: string
  panelName: string
  startsAt: string
  location: string
}

export interface DefensePanel {
  id: string
  revision: string
  name: string
  startsAt: string
  location: string
  chairId: string
  chairName: string
  assignedCount: number
  canEdit: boolean
  members: { id: string; name: string }[]
}

export interface ThesisWorkflow {
  qualityManagementEnabled: boolean
  advisorWeight: number
  reviewerWeight: number
  defenseWeight: number
  eligibilityApproved: boolean
  eligibilityNote: string | null
  canReviewEligibility: boolean
  requiresReviewScore: boolean
  midtermReady: boolean
  id: string
  batchId: string
  title: string | null
  studentName: string
  revision: string
  proposalStatus: ProposalStatus
  progress: ThesisProgress
  manuscriptDeadline: string | null
  resultPublishedAt: string | null
  canSubmit: boolean
  canAdvise: boolean
  canAssignReviewer: boolean
  canReview: boolean
  canSchedule: boolean
  canRecordDefense: boolean
  canPublish: boolean
  canViewArchive: boolean
  result: DefenseResult | null
  manuscripts: ThesisManuscript[]
  rounds: DefenseRound[]
}
