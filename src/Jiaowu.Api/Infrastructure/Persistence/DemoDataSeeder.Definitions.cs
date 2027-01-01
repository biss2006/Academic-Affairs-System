using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DemoDataSeeder
{
    private static readonly CollegeSeed[] CollegeDefinitions =
    [
        new("CS", "计算机学院", "计算机学院",
            [
                new("080901", "计算机科学与技术", "工学学士"),
                new("080902", "软件工程", "工学学士"),
                new("080903", "网络工程", "工学学士"),
                new("080910T", "数据科学与大数据技术", "工学学士"),
                new("080717T", "人工智能", "工学学士")
            ],
            ["程序设计基础", "离散数学", "数据结构", "计算机组成原理", "操作系统", "数据库系统原理", "软件工程课程设计", "人工智能项目实践"]),
        new("EIA", "电子信息与自动化学院", "电子信息学院",
            [
                new("080701", "电子信息工程", "工学学士"),
                new("080703", "通信工程", "工学学士"),
                new("080801", "自动化", "工学学士"),
                new("080803T", "机器人工程", "工学学士")
            ],
            ["电路分析", "模拟电子技术", "数字电子技术", "信号与系统", "通信原理", "嵌入式系统", "电子系统设计", "综合电子实训"]),
        new("ME", "机械与车辆工程学院", "机械学院",
            [
                new("080202", "机械设计制造及其自动化", "工学学士"),
                new("080207", "车辆工程", "工学学士"),
                new("080205", "工业设计", "工学学士"),
                new("080213T", "智能制造工程", "工学学士")
            ],
            ["工程制图", "理论力学", "材料力学", "机械原理", "机械设计", "智能制造技术", "机械创新设计", "工程训练"]),
        new("EE", "电气工程学院", "电气学院",
            [
                new("080601", "电气工程及其自动化", "工学学士"),
                new("080604T", "电气工程与智能控制", "工学学士"),
                new("080605T", "电机电器智能化", "工学学士")
            ],
            ["电路原理", "电机学", "电力电子技术", "自动控制原理", "电力系统分析", "继电保护", "电气控制实训", "电力系统综合设计"]),
        new("CIVIL", "土木建筑工程学院", "土建学院",
            [
                new("081001", "土木工程", "工学学士"),
                new("082801", "建筑学", "建筑学学士", 5),
                new("120103", "工程管理", "管理学学士"),
                new("081006T", "道路桥梁与渡河工程", "工学学士")
            ],
            ["工程制图与识图", "工程力学", "结构力学", "混凝土结构", "土力学与地基基础", "工程项目管理", "建筑设计基础", "工程测量实习"]),
        new("ECON", "经济与管理学院", "经管学院",
            [
                new("120201K", "工商管理", "管理学学士"),
                new("120203K", "会计学", "管理学学士"),
                new("020301K", "金融学", "经济学学士"),
                new("020401", "国际经济与贸易", "经济学学士"),
                new("120202", "市场营销", "管理学学士")
            ],
            ["微观经济学", "宏观经济学", "管理学原理", "会计学原理", "统计学", "财务管理", "企业经营沙盘", "商务数据分析实践"]),
        new("FOREIGN", "外国语学院", "外国语学院",
            [
                new("050201", "英语", "文学学士"),
                new("050207", "日语", "文学学士"),
                new("050262", "商务英语", "文学学士")
            ],
            ["综合英语", "英语听力", "英语口语", "英语写作", "翻译理论与实践", "跨文化交际", "商务英语实训", "口译实践"]),
        new("MATH", "数学与统计学院", "数统学院",
            [
                new("070101", "数学与应用数学", "理学学士"),
                new("071201", "统计学", "理学学士"),
                new("020102", "经济统计学", "经济学学士")
            ],
            ["数学分析", "高等代数", "解析几何", "常微分方程", "实变函数", "数值分析", "数学建模", "统计软件实践"]),
        new("PHYSICS", "物理与光电工程学院", "物电学院",
            [
                new("070201", "物理学", "理学学士"),
                new("070202", "应用物理学", "理学学士"),
                new("080705", "光电信息科学与工程", "工学学士")
            ],
            ["力学", "热学", "电磁学", "光学", "量子力学", "固体物理", "近代物理实验", "光电技术综合实验"]),
        new("CHEM", "化学与环境工程学院", "化环学院",
            [
                new("070301", "化学", "理学学士"),
                new("070302", "应用化学", "理学学士"),
                new("081301", "化学工程与工艺", "工学学士"),
                new("082502", "环境工程", "工学学士")
            ],
            ["无机化学", "有机化学", "分析化学", "物理化学", "化工原理", "仪器分析", "基础化学实验", "化工设计实践"]),
        new("HUMANITIES", "人文与法学院", "人文法学院",
            [
                new("050101", "汉语言文学", "文学学士"),
                new("030101K", "法学", "法学学士"),
                new("120402", "行政管理", "管理学学士")
            ],
            ["中国古代文学", "中国现当代文学", "现代汉语", "古代汉语", "文学概论", "行政管理学", "新闻写作实训", "社会调查实践"]),
        new("EDU", "教育科学学院", "教育学院",
            [
                new("040101", "教育学", "教育学学士"),
                new("040107", "小学教育", "教育学学士"),
                new("040106", "学前教育", "教育学学士")
            ],
            ["教育学原理", "普通心理学", "教育心理学", "课程与教学论", "教育研究方法", "班级管理", "微格教学", "教育见习"]),
        new("ART", "艺术设计学院", "艺术学院",
            [
                new("130502", "视觉传达设计", "艺术学学士"),
                new("130503", "环境设计", "艺术学学士"),
                new("130202", "音乐学", "艺术学学士")
            ],
            ["设计素描", "色彩基础", "构成基础", "艺术概论", "数字媒体设计", "品牌视觉设计", "专业采风", "毕业创作实践"]),
        new("PE", "体育学院", "体育学院",
            [
                new("040201", "体育教育", "教育学学士"),
                new("040203", "社会体育指导与管理", "教育学学士")
            ],
            ["运动解剖学", "运动生理学", "学校体育学", "体育心理学", "运动训练学", "体育社会学", "田径专项训练", "球类专项训练"]),
        new("LIFE", "生命科学与食品工程学院", "生食学院",
            [
                new("071001", "生物科学", "理学学士"),
                new("071002", "生物技术", "理学学士"),
                new("082701", "食品科学与工程", "工学学士")
            ],
            ["普通生物学", "生物化学", "细胞生物学", "遗传学", "微生物学", "食品化学", "分子生物学实验", "生物工程综合实践"]),
        new("MARXISM", "马克思主义学院", "马克思主义学院", [], [])
    ];

    private static readonly PublicCourseSeed[] PublicCourseDefinitions =
    [
        new("PUB001", "思想道德与法治", "MARXISM", "MORAL", 3, 48, 48, CourseNature.GeneralRequired),
        new("PUB002", "中国近现代史纲要", "MARXISM", "MORAL", 3, 48, 48, CourseNature.GeneralRequired),
        new("PUB003", "马克思主义基本原理", "MARXISM", "MORAL", 3, 48, 48, CourseNature.GeneralRequired),
        new("PUB004", "毛泽东思想和中国特色社会主义理论体系概论", "MARXISM", "MORAL", 5, 80, 64, CourseNature.GeneralRequired),
        new("PUB005", "习近平新时代中国特色社会主义思想概论", "MARXISM", "MORAL", 3, 48, 48, CourseNature.GeneralRequired),
        new("PUB006", "形势与政策", "MARXISM", "MORAL", 2, 32, 32, CourseNature.GeneralRequired, AssessmentMethod.Assessment),
        new("PUB007", "大学英语 I", "FOREIGN", "ENGLISH", 4, 64, 48, CourseNature.GeneralRequired),
        new("PUB008", "大学英语 II", "FOREIGN", "ENGLISH", 4, 64, 48, CourseNature.GeneralRequired),
        new("PUB009", "高等数学 A（上）", "MATH", "BASIC", 5, 80, 80, CourseNature.GeneralRequired),
        new("PUB010", "高等数学 A（下）", "MATH", "BASIC", 5, 80, 80, CourseNature.GeneralRequired),
        new("PUB011", "线性代数", "MATH", "BASIC", 3, 48, 48, CourseNature.GeneralRequired),
        new("PUB012", "概率论与数理统计", "MATH", "BASIC", 3, 48, 48, CourseNature.GeneralRequired),
        new("PUB013", "大学计算机基础", "CS", "BASIC", 2, 32, 16, CourseNature.GeneralRequired),
        new("PUB014", "Python 程序设计", "CS", "BASIC", 3, 48, 24, CourseNature.GeneralRequired),
        new("PUB015", "大学体育 I", "PE", "SPORTS", 1, 32, 4, CourseNature.GeneralRequired, AssessmentMethod.Assessment),
        new("PUB016", "大学体育 II", "PE", "SPORTS", 1, 32, 4, CourseNature.GeneralRequired, AssessmentMethod.Assessment),
        new("PUB017", "军事理论", "HUMANITIES", "MILITARY", 2, 36, 32, CourseNature.GeneralRequired, AssessmentMethod.Assessment),
        new("PUB018", "大学生心理健康教育", "EDU", "BASIC", 2, 32, 24, CourseNature.GeneralRequired, AssessmentMethod.Assessment),
        new("PUB019", "大学生职业发展与就业指导", "EDU", "BASIC", 2, 32, 24, CourseNature.GeneralRequired, AssessmentMethod.Assessment),
        new("PUB020", "创新创业基础", "ECON", "INNOVATION", 2, 32, 20, CourseNature.GeneralRequired, AssessmentMethod.Assessment),
        new("PUB021", "劳动教育", "EDU", "LABOR", 1, 32, 8, CourseNature.GeneralRequired, AssessmentMethod.Assessment),
        new("PUB022", "国家安全教育", "HUMANITIES", "MORAL", 1, 16, 16, CourseNature.GeneralRequired, AssessmentMethod.Assessment),
        new("PUB023", "文献检索与学术规范", "HUMANITIES", "BASIC", 1, 16, 12, CourseNature.GeneralRequired, AssessmentMethod.Assessment),
        new("PUB024", "艺术鉴赏", "ART", "AESTHETIC", 2, 32, 24, CourseNature.GeneralElective, AssessmentMethod.Assessment),
        new("PUB025", "中国传统文化", "HUMANITIES", "AESTHETIC", 2, 32, 32, CourseNature.GeneralElective, AssessmentMethod.Assessment),
        new("PUB026", "生态文明导论", "LIFE", "BASIC", 2, 32, 24, CourseNature.GeneralElective, AssessmentMethod.Assessment),
        new("PUB027", "人工智能导论", "CS", "INNOVATION", 2, 32, 20, CourseNature.GeneralElective, AssessmentMethod.Assessment),
        new("PUB028", "经济学通识", "ECON", "BASIC", 2, 32, 32, CourseNature.GeneralElective, AssessmentMethod.Assessment)
    ];

    private sealed record CollegeSeed(
        string Code,
        string Name,
        string ShortName,
        IReadOnlyList<MajorSeed> Majors,
        IReadOnlyList<string> ProfessionalCourses);

    private sealed record MajorSeed(
        string Code,
        string Name,
        string DegreeType,
        int SchoolingYears = 4);

    private sealed record PublicCourseSeed(
        string Code,
        string Name,
        string CollegeCode,
        string CategoryCode,
        decimal Credits,
        int TotalHours,
        int LectureHours,
        CourseNature Nature,
        AssessmentMethod AssessmentMethod = AssessmentMethod.Examination);
}
