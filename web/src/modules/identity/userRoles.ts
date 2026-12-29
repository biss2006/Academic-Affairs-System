import http from "../../api/http";

export interface UserRow {
  id: string;
  userName: string;
  displayName: string;
  staffNumber?: string;
  collegeId?: string;
  roles: string[];
  isEnabled: boolean;
  lastLoginAt?: string;
  counselorClasses: Array<{
    id: string;
    code: string;
    name: string;
    grade: number;
  }>;
}
export type DataScope = "Self" | "Class" | "College" | "All";
export interface Permission {
  code: string;
  name: string;
  category: string;
  description: string;
  sensitive: boolean;
}
export interface Role {
  name: string;
  displayName: string;
  description: string;
  dataScope: DataScope;
  privileged: boolean;
  permissions: Permission[];
}
export interface AdministrativeClassOption {
  id: string;
  code: string;
  name: string;
  grade: number;
  majorName: string;
  collegeId?: string;
  collegeName: string;
  counselorUserId?: string;
  counselorName?: string;
}

export async function fetchClassOptions(collegeId: string | undefined, keyword = "") {
  if (!collegeId) return [];
  const response = await http.get("/users/counselor-class-options", {
    params: {
      collegeId,
      keyword: keyword.trim() || undefined,
      page: 1,
      pageSize: 100,
    },
  });
  return response.data.items as AdministrativeClassOption[];
}
