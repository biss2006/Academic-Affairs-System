export interface Reservation {
  id: string
  applicantUserId: string
  applicantName: string
  applicantCollegeId: string
  applicantCollegeName: string
  academicTermId: string
  academicTermName: string
  classroomId: string
  classroomCode: string
  classroomName: string
  buildingName: string
  campusName: string
  reservationDate: string
  startPeriod: number
  periodCount: number
  attendeeCount: number
  purpose: string
  contactPhone: string
  notes?: string
  status: 'Submitted' | 'Approved' | 'Rejected' | 'Cancelled'
  reviewComment?: string
  reviewedAt?: string
  cancelledAt?: string
  createdAt: string
}

export interface PagedResponse {
  items: Reservation[]
  total: number
  page: number
  pageSize: number
}
