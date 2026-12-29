export type Bed = {
  id: string;
  bedNumber: string;
  isEnabled: boolean;
  occupant?: { name: string; studentNumber: string; majorName: string; checkInDate: string } | null;
};
export type Room = {
  id: string;
  roomNumber: string;
  floor: number;
  genderPolicy: number | string;
  isEnabled: boolean;
  notes?: string;
  capacity: number;
  occupiedCount: number;
  beds: Bed[];
};
export type Building = {
  id: string;
  code: string;
  name: string;
  floorCount: number;
  genderPolicy: number | string;
  isEnabled: boolean;
  notes?: string;
  rooms: Room[];
};

export interface HousingOverview {
  buildingCount: number;
  roomCount: number;
  bedCount: number;
  occupiedCount: number;
  vacantCount: number;
  occupancyRate: number;
  vacancyRate: number;
  unassignedStudentCount: number;
  pendingApplicationCount: number;
  buildings: { name: string; occupiedCount: number; bedCount: number }[];
}
