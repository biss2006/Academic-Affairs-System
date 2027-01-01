using Jiaowu.Api.Infrastructure.Localization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Infrastructure.Pdf;
using SkiaSharp;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Jiaowu.Api.Infrastructure.Grades;

public static partial class GradeAnalysisWordReportGenerator
{
    private static byte[] DrawScoreBands(
        IReadOnlyList<ScoreBand> rows,
        string? chineseFontPath)
    {
        return DrawChart(1200, 540, (canvas, typeface) =>
        {
            DrawAxes(canvas, typeface, SharedResourceText.Get("GradeReports.Column.Count"), 70, 35, 1080, 430);
            var max = Math.Max(1, rows.Max(x => x.StudentCount));
            var barWidth = 150f;
            var gap = (1000f - rows.Count * barWidth) / Math.Max(1, rows.Count);
            for (var i = 0; i < rows.Count; i++)
            {
                var x = 105 + gap / 2 + i * (barWidth + gap);
                var height = rows[i].StudentCount / (float)max * 330;
                using var paint = new SKPaint { Color = new SKColor(46, 116, 181), IsAntialias = true };
                canvas.DrawRoundRect(new SKRect(x, 430 - height, x + barWidth, 430), 8, 8, paint);
                DrawText(canvas, typeface, rows[i].StudentCount.ToString(), x + barWidth / 2, 415 - height, 24, Ink, SKTextAlign.Center, true);
                DrawText(canvas, typeface, rows[i].Label, x + barWidth / 2, 475, 18, Muted, SKTextAlign.Center);
            }
        }, chineseFontPath);
    }

    private static byte[] DrawPeerAverages(
        IReadOnlyList<TeachingClassComparison> rows,
        string? chineseFontPath)
    {
        var visible = rows.Take(8).ToArray();
        var height = Math.Max(250, 120 + visible.Length * 62);
        return DrawChart(1200, height, (canvas, typeface) =>
        {
            var top = 55f;
            var rowHeight = 62f;
            DrawText(canvas, typeface, "0", 280, 40, 20, Muted, SKTextAlign.Center);
            DrawText(canvas, typeface, "50", 700, 40, 20, Muted, SKTextAlign.Center);
            DrawText(canvas, typeface, "100", 1120, 40, 20, Muted, SKTextAlign.Center);
            for (var i = 0; i < visible.Length; i++)
            {
                var y = top + i * rowHeight;
                var value = Math.Clamp((float)visible[i].AverageScore, 0, 100);
                DrawText(canvas, typeface, visible[i].TaskNumber, 245, y + 28, 21, visible[i].IsSelected ? Blue : Ink, SKTextAlign.Right, visible[i].IsSelected);
                using var track = new SKPaint { Color = new SKColor(235, 239, 244) };
                using var fill = new SKPaint { Color = visible[i].IsSelected ? new SKColor(46, 116, 181) : new SKColor(155, 177, 202) };
                canvas.DrawRoundRect(new SKRect(280, y, 1120, y + 34), 6, 6, track);
                canvas.DrawRoundRect(new SKRect(280, y, 280 + value / 100 * 840, y + 34), 6, 6, fill);
                DrawText(canvas, typeface, value.ToString("0.0"), 290 + value / 100 * 840, y + 27, 20, Ink, SKTextAlign.Left, true);
            }
        }, chineseFontPath);
    }

    private static byte[] DrawHistory(
        IReadOnlyList<HistoricalComparison> rows,
        string? chineseFontPath)
    {
        return DrawChart(1200, 570, (canvas, typeface) =>
        {
            DrawAxes(canvas, typeface, SharedResourceText.Get("GradeReports.Column.Average"), 70, 35, 1080, 430);
            if (rows.Count == 0) return;
            var min = 0f;
            var max = 100f;
            var points = rows.Select((x, i) => new SKPoint(
                110 + (rows.Count == 1 ? 480 : i * 950f / (rows.Count - 1)),
                430 - ((float)x.CourseAverageScore - min) / (max - min) * 350)).ToArray();
            DrawLineSeries(canvas, typeface, points, rows.Select(x => x.CourseAverageScore).ToArray(), new SKColor(46, 116, 181));
            var teacher = rows.Select((x, i) => x.Instructor is null ? (SKPoint?)null : new SKPoint(
                110 + (rows.Count == 1 ? 480 : i * 950f / (rows.Count - 1)),
                430 - ((float)x.Instructor.AverageScore - min) / (max - min) * 350)).ToArray();
            DrawOptionalLineSeries(canvas, typeface, teacher, rows.Select(x => x.Instructor?.AverageScore).ToArray(), new SKColor(211, 133, 45));
            for (var i = 0; i < rows.Count; i++)
                DrawText(canvas, typeface, rows[i].TermName, points[i].X, 480, 20, Muted, SKTextAlign.Center);
            using var blue = new SKPaint { Color = new SKColor(46, 116, 181), StrokeWidth = 4 };
            using var gold = new SKPaint { Color = new SKColor(211, 133, 45), StrokeWidth = 4 };
            canvas.DrawLine(760, 520, 805, 520, blue);
            canvas.DrawLine(940, 520, 985, 520, gold);
            DrawText(canvas, typeface, SharedResourceText.Get("GradeReports.Chart.UniversitySeries"), 815, 528, 20, Ink);
            DrawText(canvas, typeface, SharedResourceText.Get("GradeReports.Chart.InstructorSeries"), 995, 528, 20, Ink);
        }, chineseFontPath);
    }

    private static byte[] DrawChart(
        int width,
        int height,
        Action<SKCanvas, SKTypeface> draw,
        string? chineseFontPath)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using var typeface = PdfTypefaceResolver.ResolveChineseTypeface(chineseFontPath);
        draw(canvas, typeface);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 92);
        return data.ToArray();
    }

    private static void DrawAxes(SKCanvas canvas, SKTypeface typeface, string label, float left, float top, float right, float bottom)
    {
        using var axis = new SKPaint { Color = new SKColor(190, 198, 207), StrokeWidth = 2 };
        canvas.DrawLine(left, bottom, right, bottom, axis);
        canvas.DrawLine(left, top, left, bottom, axis);
        DrawText(canvas, typeface, label, left, 25, 21, Muted);
    }

    private static void DrawLineSeries(SKCanvas canvas, SKTypeface typeface, SKPoint[] points, decimal[] values, SKColor color)
    {
        using var paint = new SKPaint { Color = color, StrokeWidth = 4, IsAntialias = true, Style = SKPaintStyle.Stroke };
        using var fill = new SKPaint { Color = color, IsAntialias = true };
        using var builder = new SKPathBuilder();
        builder.MoveTo(points[0]);
        foreach (var point in points.Skip(1)) builder.LineTo(point);
        using var path = builder.Detach();
        canvas.DrawPath(path, paint);
        for (var i = 0; i < points.Length; i++)
        {
            canvas.DrawCircle(points[i], 7, fill);
            DrawText(canvas, typeface, values[i].ToString("0.0"), points[i].X, points[i].Y - 14, 19, Ink, SKTextAlign.Center, true);
        }
    }

    private static void DrawOptionalLineSeries(SKCanvas canvas, SKTypeface typeface, SKPoint?[] points, decimal?[] values, SKColor color)
    {
        var available = points.Select((point, index) => (point, index)).Where(x => x.point.HasValue).ToArray();
        if (available.Length == 0) return;
        using var paint = new SKPaint { Color = color, StrokeWidth = 4, IsAntialias = true, Style = SKPaintStyle.Stroke };
        using var fill = new SKPaint { Color = color, IsAntialias = true };
        for (var i = 1; i < available.Length; i++) canvas.DrawLine(available[i - 1].point!.Value, available[i].point!.Value, paint);
        foreach (var item in available)
        {
            var point = item.point!.Value;
            canvas.DrawCircle(point, 7, fill);
            DrawText(canvas, typeface, values[item.index]!.Value.ToString("0.0"), point.X, point.Y + 28, 19, Ink, SKTextAlign.Center, true);
        }
    }

    private static void DrawText(SKCanvas canvas, SKTypeface typeface, string text, float x, float y, float size, string color, SKTextAlign align = SKTextAlign.Left, bool bold = false)
    {
        using var font = new SKFont(typeface, size) { Embolden = bold };
        using var paint = new SKPaint { Color = SKColor.Parse(color), IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, paint);
    }
}
