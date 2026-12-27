import { useAuthStore } from '../../../stores/auth'

type ChangeState =
  | 'Submitted'
  | 'CounselorApproved'
  | 'CollegeApproved'
  | 'Approved'
  | 'Rejected'
  | 'Cancelled'

interface Change {
  state: ChangeState
  type: string
  originalCollegeId?: string
  targetCollegeId?: string
  receivingCollegeReviewedAt?: string | null
}

function stageIndex(state: ChangeState) {
  if (state === 'Submitted') return 0
  if (state === 'CounselorApproved') return 1
  if (state === 'CollegeApproved') return 2
  if (state === 'Approved') return 3
  return -1
}
function stepClass(change: Change, index: number) {
  const current = stageIndex(change.state)
  return {
    done: change.state === 'Approved' || current > index,
    active: current === index,
    stopped: ['Rejected', 'Cancelled'].includes(change.state) && index === Math.max(current, 0),
  }
}
function stateTagType(state: ChangeState) {
  if (state === 'Approved') return 'success'
  if (state === 'Rejected') return 'danger'
  if (state === 'Cancelled') return 'info'
  return 'warning'
}

export function useStatusReview() {
  const auth = useAuthStore()

  function canReview(change: Change) {
    const roles = auth.user?.roles ?? []
    return (
      (change.state === 'Submitted' && roles.includes('Counselor')) ||
      (change.state === 'CounselorApproved' && roles.includes('CollegeAdmin')) ||
      (change.state === 'CollegeApproved' &&
        roles.some((role) => ['AcademicAdmin', 'SuperAdmin'].includes(role)))
    )
  }
  function canReviewReceivingCollege(change: Change) {
    const user = auth.user
    return Boolean(user?.roles.includes('CollegeAdmin') && change.type === 'MajorTransfer' &&
      change.state === 'CollegeApproved' && !change.receivingCollegeReviewedAt &&
      change.originalCollegeId !== change.targetCollegeId &&
      (user.effectiveDataScope === 'All' || user.collegeId === change.targetCollegeId))
  }

  return { stepClass, stateTagType, canReview, canReviewReceivingCollege }
}
