using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;

namespace Jiaowu.Api.Infrastructure.Auth;

public static class AppPermissions
{
    public const string UsersManage = "identity.users.manage";
    public const string OperationsView = "system.operations.view";
    public const string OperationsManage = "system.operations.manage";
    public const string PluginsManage = "system.plugins.manage";
    public const string SchoolAcademicManage = "academic.school.manage";
    public const string CollegeAcademicManage = "academic.college.manage";
    public const string TeachingWorkspace = "teaching.workspace";
    public const string CounselorWorkspace = "counseling.workspace";
    public const string StudentWorkspace = "student.workspace";
    public const string AnalyticsView = "analytics.view";
    public const string MaintenanceDispatch = "maintenance.dispatch";
    public const string MaintenanceWork = "maintenance.work";
    public const string PhysicalFitnessManage = "physical-fitness.manage";
    public const string DormitoryManage = "dormitory.manage";
    public const string StudentAffairsManage = "student-affairs.manage";
}

public sealed record AppPermissionDefinition(
    string Code,
    string Name,
    string Category,
    string Description,
    bool Sensitive = false);

public sealed record SystemRoleDefinition(
    string Name,
    string DisplayName,
    string Description,
    DataScope DataScope,
    IReadOnlyList<string> Permissions,
    bool Privileged = false);

public static class RolePermissionCatalog
{
    public static readonly IReadOnlyList<AppPermissionDefinition> Permissions =
    [
        new(AppPermissions.UsersManage, "用户与权限管理", "平台治理", "创建、停用账号，分配角色并重置密码。", true),
        new(AppPermissions.OperationsView, "运维与审计查看", "平台治理", "查看运行状态、后台任务与访问审计。", true),
        new(AppPermissions.OperationsManage, "运维控制", "平台治理", "修改平台运行设置并执行备份与恢复演练。", true),
        new(AppPermissions.PluginsManage, "插件管理", "平台治理", "安装、启停和维护平台插件。", true),
        new(AppPermissions.SchoolAcademicManage, "校级教务管理", "教务管理", "维护全校公共教务数据和校级流程。", true),
        new(AppPermissions.CollegeAcademicManage, "院系教务管理", "教务管理", "在所属学院范围内维护专业教务数据。"),
        new(AppPermissions.TeachingWorkspace, "教师工作台", "教学服务", "管理本人承担的教学任务、考勤与成绩。"),
        new(AppPermissions.CounselorWorkspace, "辅导员工作台", "学生管理", "管理明确绑定的行政班学生与班级事务。"),
        new(AppPermissions.StudentWorkspace, "学生自助服务", "学生服务", "访问与本人身份关联的学习和校园服务。"),
        new(AppPermissions.AnalyticsView, "统计分析", "决策支持", "查看授权数据范围内的统计与分析。"),
        new(AppPermissions.MaintenanceDispatch, "维修调度", "校园服务", "分派维修工单并维护设施状态。"),
        new(AppPermissions.MaintenanceWork, "维修处理", "校园服务", "处理分派给本人的维修工单。"),
        new(AppPermissions.PhysicalFitnessManage, "体质健康管理", "学生管理", "维护全校体测记录、评分与发布。"),
        new(AppPermissions.DormitoryManage, "宿舍管理", "学生管理", "维护宿舍档案、分配与卫生检查。"),
        new(AppPermissions.StudentAffairsManage, "学生事务管理", "学生管理", "维护全校综合测评与学生事务。")
    ];

    public static readonly IReadOnlyDictionary<string, SystemRoleDefinition> Roles =
        new Dictionary<string, SystemRoleDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            [SystemRoles.SuperAdmin] = Role(SystemRoles.SuperAdmin, "超级管理员", "系统配置、身份权限与全部数据管理", DataScope.All,
                true, AppPermissions.UsersManage, AppPermissions.OperationsView,
                AppPermissions.OperationsManage, AppPermissions.PluginsManage,
                AppPermissions.SchoolAcademicManage, AppPermissions.CollegeAcademicManage,
                AppPermissions.TeachingWorkspace, AppPermissions.CounselorWorkspace,
                AppPermissions.StudentWorkspace, AppPermissions.AnalyticsView,
                AppPermissions.MaintenanceDispatch, AppPermissions.MaintenanceWork,
                AppPermissions.PhysicalFitnessManage, AppPermissions.DormitoryManage,
                AppPermissions.StudentAffairsManage),
            [SystemRoles.AcademicAdmin] = Role(SystemRoles.AcademicAdmin, "校级教务管理员", "校级教务管理", DataScope.All,
                true, AppPermissions.SchoolAcademicManage, AppPermissions.AnalyticsView),
            [SystemRoles.CollegeAdmin] = Role(SystemRoles.CollegeAdmin, "院系教务管理员", "院系教务管理", DataScope.College,
                false, AppPermissions.CollegeAcademicManage, AppPermissions.AnalyticsView),
            [SystemRoles.Teacher] = Role(SystemRoles.Teacher, "教师", "教师教学工作台", DataScope.Self,
                false, AppPermissions.TeachingWorkspace),
            [SystemRoles.Counselor] = Role(SystemRoles.Counselor, "辅导员", "辅导员与所带行政班管理", DataScope.Class,
                false, AppPermissions.CounselorWorkspace),
            [SystemRoles.Student] = Role(SystemRoles.Student, "学生", "学生自助服务", DataScope.Self,
                false, AppPermissions.StudentWorkspace),
            [SystemRoles.Leader] = Role(SystemRoles.Leader, "领导", "校级统计与决策分析", DataScope.All,
                false, AppPermissions.AnalyticsView),
            [SystemRoles.MaintenanceAdmin] = Role(SystemRoles.MaintenanceAdmin, "维修管理员", "维修部门工单分派与场地状态管理", DataScope.All,
                false, AppPermissions.MaintenanceDispatch),
            [SystemRoles.MaintenanceStaff] = Role(SystemRoles.MaintenanceStaff, "维修人员", "维修工单处理", DataScope.Self,
                false, AppPermissions.MaintenanceWork),
            [SystemRoles.PhysicalEducationAdmin] = Role(SystemRoles.PhysicalEducationAdmin, "体测管理员", "全校学生体质健康测试管理", DataScope.All,
                false, AppPermissions.PhysicalFitnessManage),
            [SystemRoles.DormitoryAdmin] = Role(SystemRoles.DormitoryAdmin, "宿舍管理员", "全校宿舍档案、分配与卫生检查管理", DataScope.All,
                false, AppPermissions.DormitoryManage),
            [SystemRoles.StudentAffairsAdmin] = Role(SystemRoles.StudentAffairsAdmin, "学生事务管理员", "全校学生综合测评与学生事务管理", DataScope.All,
                false, AppPermissions.StudentAffairsManage)
        };

    public static IReadOnlyList<string> ResolvePermissions(IEnumerable<string> roles) =>
        roles.SelectMany(role => Roles.TryGetValue(role, out var definition)
                ? definition.Permissions
                : [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(code => code, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static bool HasPermission(IEnumerable<string> roles, string permission) =>
        roles.Any(role => Roles.TryGetValue(role, out var definition) &&
                          definition.Permissions.Contains(permission, StringComparer.OrdinalIgnoreCase));

    public static bool HasPermission(ClaimsPrincipal principal, string permission) =>
        HasPermission(principal.FindAll(ClaimTypes.Role).Select(claim => claim.Value), permission);

    public static DataScope ResolveDataScope(IEnumerable<string> roles) =>
        roles.Aggregate(DataScope.Self, (current, role) =>
            Roles.TryGetValue(role, out var definition) && definition.DataScope > current
                ? definition.DataScope
                : current);

    private static SystemRoleDefinition Role(
        string name,
        string displayName,
        string description,
        DataScope dataScope,
        bool privileged,
        params string[] permissions) =>
        new(name, displayName, description, dataScope, permissions, privileged);
}
