export type ProposalStatus = 'NotSubmitted' | 'Pending' | 'Returned' | 'Approved'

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
  isOpen: boolean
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
  proposalDeadline: string
  deadlinePassed: boolean
  canSubmit: boolean
  canReview: boolean
  submissions: ProposalVersion[]
}
