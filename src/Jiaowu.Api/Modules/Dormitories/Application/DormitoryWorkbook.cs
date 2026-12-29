namespace Jiaowu.Api.Modules.Dormitories.Application;

internal static class DormitoryWorkbook
{
    internal static readonly string[] ExcelHeaderKeys =
    [
        "DormBuildingCode", "DormBuildingName", "CampusCode", "FloorCount", "BuildingGenderPolicy", "BuildingStatus",
        "RoomNumber", "RoomFloor", "RoomGenderPolicy", "RoomStatus", "BedNumber", "BedStatus", "OccupantStudentNumber",
        "CheckInDate", "Notes"
    ];

    internal static readonly string[] ImportHeaderKeys =
    [
        "DormBuilding", "RoomNumber", "FloorCleanliness", "BeddingTidiness", "BelongingsOrganization",
        "FacilitiesCleanliness", "SafetyCompliance", "DisciplineViolation", "IssueDescription", "Notes"
    ];
}
