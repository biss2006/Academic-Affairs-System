export interface RosterStudent {
  id: string;
  studentNumber: string;
  name: string;
}

export interface OfferingRoster {
  id: string;
  courseName: string;
  courseCode: string;
  taskNumber: string;
  taskName: string;
  enrolledCount: number;
  waitlistedCount: number;
  capacity: number;
  canProxyEnroll: boolean;
  canManageWaitlist: boolean;
  studentTotal: number;
  waitlistTotal: number;
  students: RosterStudent[];
  waitlist: RosterStudent[];
  filterOptions: {
    grades: number[];
    majors: { majorId: string; majorName: string }[];
    classes: { majorId: string; classId: string; className: string }[];
  };
}
