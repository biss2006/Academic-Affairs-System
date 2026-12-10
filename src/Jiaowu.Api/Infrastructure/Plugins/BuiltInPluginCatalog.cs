namespace Jiaowu.Api.Infrastructure.Plugins;

public sealed record BuiltInPluginDefinition(
    string Id,
    string Name,
    string Description,
    string Version,
    string Category,
    IReadOnlyList<string> NavigationPaths,
    IReadOnlyList<string> ApiPathPrefixes,
    IReadOnlyList<string> Capabilities);

public sealed class BuiltInPluginCatalog
{
    private static readonly IReadOnlyList<BuiltInPluginDefinition> Definitions =
    [
        new(
            "mingxu.statistics",
            "统计与运行分析",
            "提供统计报表、成绩分析和教学运行数据分析。",
            "1.0.0",
            "数据分析",
            ["/statistics", "/grade-analytics", "/event-analytics"],
            ["/api/statistics", "/api/grade-analytics", "/api/clickhouse-analytics"],
            ["statistics.read", "grade-analytics.read", "event-analytics.read"]),
        new(
            "mingxu.experiments",
            "实验教学",
            "提供实验项目、实验场次、预约和实验成绩管理。",
            "1.0.0",
            "教学运行",
            ["/experiments", "/experiment-grades"],
            ["/api/experiments", "/api/experiment-grades"],
            ["experiments.manage", "experiment-grades.manage"]),
        new(
            "mingxu.campus-services",
            "校园服务与缴费",
            "提供校园报名、余额、学费、教室借用、报修和宿舍综合服务。",
            "1.0.0",
            "校园服务",
            [
                "/campus-registrations", "/campus-wallets", "/tuition",
                "/classroom-reservations", "/classroom-repairs", "/dormitory-services", "/dormitory-overview",
                "/dormitory-buildings", "/dormitory-allocation", "/dormitory-applications", "/dormitory-hygiene-scores"
            ],
            [
                "/api/campus-registrations", "/api/tuition", "/api/fee-catalog",
                "/api/classroom-reservations", "/api/classroom-repairs", "/api/dormitory-hygiene", "/api/dormitory-services"
            ],
            ["campus-services.use", "campus-payments.manage"]),
        new(
            "mingxu.evaluations",
            "教学评价",
            "提供学生评教、评价结果和教学改进闭环。",
            "1.0.0",
            "教学质量",
            ["/evaluations"],
            ["/api/evaluations"],
            ["evaluations.submit", "evaluations.manage"]),
        new(
            "mingxu.examinations",
            "考试管理",
            "提供正式考试、补考和其他考试成绩管理。",
            "1.0.0",
            "教学考核",
            ["/exams", "/makeup-exams", "/other-exams"],
            ["/api/exams", "/api/makeup-exams", "/api/other-exams"],
            ["examinations.read", "examinations.manage"]),
        new(
            "mingxu.physical-fitness",
            "学生体质健康",
            "提供体测批次、成绩计算、发布和学生查询。",
            "1.0.0",
            "体育健康",
            ["/physical-fitness"],
            ["/api/physical-fitness"],
            ["physical-fitness.read", "physical-fitness.manage"]),
        new(
            "mingxu.comprehensive-assessment",
            "学生综合测评",
            "提供测评方案、材料申报审核、自动汇总、排名、公示和申诉。",
            "1.0.0",
            "学生工作",
            ["/comprehensive-assessments"],
            ["/api/comprehensive-assessments"],
            ["comprehensive-assessment.read", "comprehensive-assessment.manage"]),
        new(
            "mingxu.student-services",
            "学籍与学生服务",
            "提供学籍异动、官方电子凭证和学业预警。",
            "1.0.0",
            "学生服务",
            ["/student-status-changes", "/official-documents", "/warnings"],
            ["/api/student-status-changes", "/api/official-documents", "/api/warnings"],
            ["student-services.read", "student-services.manage"]),
        new(
            "mingxu.graduation",
            "毕业与学位",
            "提供毕业模拟、毕业论文、毕业审核、学位授予和离校办理。",
            "1.0.0",
            "毕业管理",
            [
                "/academic-planning", "/graduation-audits", "/degree-awards",
                "/graduation-clearance", "/graduation-theses"
            ],
            [
                "/api/student/academic-planning", "/api/graduation-audits",
                "/api/degree-awards", "/api/graduation-clearance", "/api/graduation-theses"
            ],
            ["graduation.read", "graduation.manage"])
    ];

    public IReadOnlyList<BuiltInPluginDefinition> All => Definitions;

    public BuiltInPluginDefinition? Find(string pluginId) =>
        Definitions.FirstOrDefault(x =>
            string.Equals(x.Id, pluginId, StringComparison.OrdinalIgnoreCase));

    public BuiltInPluginDefinition? FindByApiPath(PathString requestPath) =>
        Definitions.FirstOrDefault(plugin => plugin.ApiPathPrefixes.Any(prefix =>
            requestPath.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)));
}
