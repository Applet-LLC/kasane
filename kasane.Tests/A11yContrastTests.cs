using System.Windows.Media;
using Kasane.Model;
using Kasane.Views;
using Xunit;
using Xunit.Abstractions;

namespace Kasane.Tests;

/// <summary>アクセシビリティ: コントラスト比の計算と、Palette の組合せの監査（2026-12-06、チェックポイント0）。</summary>
public class A11yContrastTests
{
    private readonly ITestOutputHelper _out;
    public A11yContrastTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void ContrastRatio_BlackOnWhite_Is21() =>
        Assert.Equal(21.0, A11y.ContrastRatio(Colors.Black, Colors.White), 3);

    [Fact]
    public void ContrastRatio_SameColor_Is1() =>
        Assert.Equal(1.0, A11y.ContrastRatio(Colors.Gray, Colors.Gray), 3);

    [Fact]
    public void ContrastRatio_IsSymmetric() =>
        Assert.Equal(A11y.ContrastRatio(Colors.SteelBlue, Colors.White), A11y.ContrastRatio(Colors.White, Colors.SteelBlue), 6);

    // 文字（背景, 前景, 必要な比）。本文は 4.5、境界・アイコンは 3（WCAG 2.2 AA）。
    private static IEnumerable<(string Name, Brush Fg, Brush Bg, double Min)> Pairs(AppTheme.PaletteSet p)
    {
        yield return ("KeyText/KeyDefault", p.KeyText, p.KeyDefault, 4.5);
        yield return ("KeyText/KeyChanged", p.KeyText, p.KeyChanged, 4.5);
        yield return ("KeyText/KeyAction", p.KeyText, p.KeyAction, 4.5);
        yield return ("KeyText/KeySelected", p.KeyText, p.KeySelected, 4.5);
        yield return ("KeyTransparentText/KeyTransparent", p.KeyTransparentText, p.KeyTransparent, 4.5);
        yield return ("KeyLabelText/KeyDefault", p.KeyLabelText, p.KeyDefault, 4.5);
        yield return ("KeyDisabledText/KeyDefault", p.KeyDisabledText, p.KeyDefault, 4.5);
        yield return ("KeyBorder/KeyDefault", p.KeyBorder, p.KeyDefault, 3);
        yield return ("SubText/ReportBackground", p.SubText, p.ReportBackground, 4.5);
        yield return ("StrongText/ReportBackground", p.StrongText, p.ReportBackground, 4.5);
        yield return ("KeyLabelText/KeyChanged", p.KeyLabelText, p.KeyChanged, 4.5);
        yield return ("KeyLabelText/KeyAction", p.KeyLabelText, p.KeyAction, 4.5);
        yield return ("KeyLabelText/KeySelected", p.KeyLabelText, p.KeySelected, 4.5);
        yield return ("KeyDisabledText/KeyChanged", p.KeyDisabledText, p.KeyChanged, 4.5);
        yield return ("KeyDisabledText/KeyAction", p.KeyDisabledText, p.KeyAction, 4.5);
        yield return ("KeyMeasuredBorder/KeyDefault", p.KeyMeasuredBorder, p.KeyDefault, 3);
        yield return ("KeyUnknownBorder/KeyDefault", p.KeyUnknownBorder, p.KeyDefault, 3);
        yield return ("KeySelectedBorder/KeySelected", p.KeySelectedBorder, p.KeySelected, 3);
        yield return ("KeyText/CheckFaceOn", p.KeyText, p.CheckFaceOn, 4.5);
        yield return ("KeyText/CheckFaceOff", p.KeyText, p.CheckFaceOff, 4.5);
        yield return ("KeyText/CalibCurrent", p.KeyText, p.CalibCurrent, 4.5);
        yield return ("KeyText/CalibDone", p.KeyText, p.CalibDone, 4.5);
        yield return ("KeyText/CalibTarget", p.KeyText, p.CalibTarget, 4.5);
        yield return ("KeyText/CalibDown", p.KeyText, p.CalibDown, 4.5);
        yield return ("KeyText/KleConfirmed", p.KeyText, p.KleConfirmed, 4.5);
        yield return ("KeyText/KleInferred", p.KeyText, p.KleInferred, 4.5);
        yield return ("KeyText/KleUnknown", p.KeyText, p.KleUnknown, 4.5);
        yield return ("OkText/ReportBackground", p.OkText, p.ReportBackground, 4.5);
        yield return ("InfoText/ReportBackground", p.InfoText, p.ReportBackground, 4.5);
        yield return ("WarnText/ReportBackground", p.WarnText, p.ReportBackground, 4.5);
        yield return ("ErrorText/ReportBackground", p.ErrorText, p.ReportBackground, 4.5);
    }

    private static List<string> Failures(AppTheme.PaletteSet p)
    {
        var list = new List<string>();
        foreach (var (name, fg, bg, min) in Pairs(p))
        {
            if (fg is not SolidColorBrush f || bg is not SolidColorBrush b) continue;
            double r = A11y.ContrastRatio(f.Color, b.Color);
            if (r < min) list.Add($"{name}: {r:0.00}:1（必要 {min}:1）");
        }
        return list;
    }

    [Theory]
    [InlineData(ColorMode.Light)]
    [InlineData(ColorMode.Dark)]
    public void Palette_AllPairsMeetContrast(ColorMode mode)
    {
        AppTheme.Apply(mode);
        var failures = Failures(AppTheme.Palette);
        foreach (var f in failures) _out.WriteLine($"{mode} 不合格: {f}");
        Assert.Empty(failures);
    }
}
