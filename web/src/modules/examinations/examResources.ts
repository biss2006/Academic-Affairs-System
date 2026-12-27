import http from "../../api/http";

export async function loadExamResources() {
  const [termRes, roomRes, teacherRes, buildingRes] = await Promise.all([
    http.get("/base-data/terms"),
    http.get("/base-data/classrooms"),
    http.get("/personnel/teachers", {
      params: { page: 1, pageSize: 50, teacherStatus: "Active" },
    }),
    http.get("/base-data/buildings"),
  ]);
  return {
    terms: termRes.data,
    rooms: roomRes.data,
    teachers: teacherRes.data.items,
    buildings: buildingRes.data,
  };
}

export function roomsForBuildings<T extends { buildingId: string }>(rooms: T[], buildingIds?: string[]) {
  if (!buildingIds?.length) return rooms;
  return rooms.filter(room => buildingIds.includes(room.buildingId));
}

export function parseBuildingIds(raw: string | undefined | null): string[] {
  if (!raw) return [];
  try {
    return JSON.parse(raw);
  } catch {
    return [];
  }
}
