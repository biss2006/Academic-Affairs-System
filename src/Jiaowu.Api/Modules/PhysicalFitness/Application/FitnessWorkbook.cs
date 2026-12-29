using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;

namespace Jiaowu.Api.Modules.PhysicalFitness.Application;

internal static class FitnessWorkbook
{
    internal static readonly string[] ImportHeaders =
    [
        "学号", "状态", "年级", "身高(cm)", "体重(kg)", "肺活量(ml)", "50米跑(秒)",
        "坐位体前屈(cm)", "立定跳远(cm)", "引体向上/仰卧起坐(次)", "1000米/800米跑(秒)", "特殊情况原因", "备注"
    ];

    internal static byte[] Template(PhysicalTestBatch batch) =>
        ExcelWorkbookHelper.Create("体测数据", ImportHeaders, [],
        [
            "状态可填：正常、缺测、缓测、免测；留空按正常处理。",
            "正常记录必须填写全部测试数值；男生力量项目为引体向上、耐力项目为 1000 米，女生分别为 1 分钟仰卧起坐和 800 米。",
            "耐力跑统一填写总秒数，例如 3 分 42 秒填写 222。年级留空时按学年与入学年份自动计算。",
            $"本批次按照《{batch.StandardVersion}》自动计分。"
        ], validateTemplate: true);
}
