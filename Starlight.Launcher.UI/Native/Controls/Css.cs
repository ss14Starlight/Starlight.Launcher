using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Starlight.Launcher.UI.Native.Controls;

public enum Display
{
    Block,
    Flex,
    Grid,
    Inline,
    InlineFlex,
    None,
}

public enum Direction
{
    Row,
    Column,
}

public enum Justify
{
    Start,
    Center,
    End,
    SpaceBetween,
}

public enum Align
{
    Auto,
    Stretch,
    Start,
    Center,
    End,
    Baseline,
}

public enum Position
{
    Static,
    Absolute,
}

public enum Overflow
{
    Visible,
    Hidden,
    Auto,
}

public enum WhiteSpace
{
    Normal,
    NoWrap,
    Pre,
    PreWrap,
}

public enum TextCase
{
    None,
    Upper,
}

/// <summary>Layout and decoration properties understood by <see cref="Box"/> for itself and for its children.</summary>
public sealed class Css
{
    private Css()
    {
    }

    // Placement inside the parent box.
    public static readonly AttachedProperty<Display> DisplayProperty = Register("Display", Display.Block);
    public static readonly AttachedProperty<double> GrowProperty = Register("Grow", 0d);
    public static readonly AttachedProperty<double> ShrinkProperty = Register("Shrink", 1d);
    public static readonly AttachedProperty<Length> BasisProperty = Register("Basis", Length.Auto);
    public static readonly AttachedProperty<int> OrderProperty = Register("Order", 0);
    public static readonly AttachedProperty<Align> AlignSelfProperty = Register("AlignSelf", Align.Auto);
    public static readonly AttachedProperty<bool> FullRowProperty = Register("FullRow", false);
    public static readonly AttachedProperty<Length> WidthProperty = Register("Width", Length.Auto);
    public static readonly AttachedProperty<Length> HeightProperty = Register("Height", Length.Auto);
    public static readonly AttachedProperty<Length> MinWidthProperty = Register("MinWidth", Length.Auto);
    public static readonly AttachedProperty<Length> MinHeightProperty = Register("MinHeight", Length.Auto);
    public static readonly AttachedProperty<Length> MaxWidthProperty = Register("MaxWidth", Length.Auto);
    public static readonly AttachedProperty<Length> MaxHeightProperty = Register("MaxHeight", Length.Auto);
    public static readonly AttachedProperty<bool> AutoLeftProperty = Register("AutoLeft", false);
    public static readonly AttachedProperty<bool> AutoRightProperty = Register("AutoRight", false);
    public static readonly AttachedProperty<bool> AutoTopProperty = Register("AutoTop", false);
    public static readonly AttachedProperty<bool> SquareProperty = Register("Square", false);
    public static readonly AttachedProperty<Position> PositionProperty = Register("Position", Position.Static);
    public static readonly AttachedProperty<Length> LeftProperty = Register("Left", Length.Auto);
    public static readonly AttachedProperty<Length> TopProperty = Register("Top", Length.Auto);
    public static readonly AttachedProperty<Length> RightProperty = Register("Right", Length.Auto);
    public static readonly AttachedProperty<Length> BottomProperty = Register("Bottom", Length.Auto);

    // Layout of the box's own content.
    public static readonly AttachedProperty<Direction> DirectionProperty = Register("Direction", Direction.Row);
    public static readonly AttachedProperty<bool> WrapProperty = Register("Wrap", false);
    public static readonly AttachedProperty<Justify> JustifyProperty = Register("Justify", Justify.Start);
    public static readonly AttachedProperty<Align> AlignProperty = Register("Align", Align.Stretch);
    public static readonly AttachedProperty<double> RowGapProperty = Register("RowGap", 0d);
    public static readonly AttachedProperty<double> ColumnGapProperty = Register("ColumnGap", 0d);
    public static readonly AttachedProperty<GridColumns?> ColumnsProperty = Register<GridColumns?>("Columns", null);
    public static readonly AttachedProperty<Overflow> OverflowProperty = Register("Overflow", Overflow.Visible);

    // One side of Margin, Padding or BorderThickness. Exist only in styles, which add them up.
    public static readonly AttachedProperty<double> MarginLeftProperty = Register("MarginLeft", 0d);
    public static readonly AttachedProperty<double> MarginTopProperty = Register("MarginTop", 0d);
    public static readonly AttachedProperty<double> MarginRightProperty = Register("MarginRight", 0d);
    public static readonly AttachedProperty<double> MarginBottomProperty = Register("MarginBottom", 0d);
    public static readonly AttachedProperty<double> PaddingLeftProperty = Register("PaddingLeft", 0d);
    public static readonly AttachedProperty<double> PaddingTopProperty = Register("PaddingTop", 0d);
    public static readonly AttachedProperty<double> PaddingRightProperty = Register("PaddingRight", 0d);
    public static readonly AttachedProperty<double> PaddingBottomProperty = Register("PaddingBottom", 0d);
    public static readonly AttachedProperty<double> BorderLeftProperty = Register("BorderLeft", 0d);
    public static readonly AttachedProperty<double> BorderTopProperty = Register("BorderTop", 0d);
    public static readonly AttachedProperty<double> BorderRightProperty = Register("BorderRight", 0d);
    public static readonly AttachedProperty<double> BorderBottomProperty = Register("BorderBottom", 0d);

    // Decoration.
    public static readonly AttachedProperty<bool> BorderDashedProperty = Register("BorderDashed", false);
    public static readonly AttachedProperty<bool> PassThroughProperty = Register("PassThrough", false);
    public static readonly AttachedProperty<double> BackdropBlurProperty = Register("BackdropBlur", 0d);

    /// <summary>Comma separated list like "Background 150ms ease, Opacity 0.2s linear 70ms".</summary>
    public static readonly AttachedProperty<string?> TransitionProperty = Register<string?>("Transition", null);

    /// <summary>Name of an animation from <see cref="Styling.Animations"/> with optional overrides, "spin 0.8s".</summary>
    public static readonly AttachedProperty<string?> AnimationProperty = Register<string?>("Animation", null);

    // Text, inherited by everything below.
    public static readonly AttachedProperty<TextAlignment> TextAlignProperty = Register("TextAlign", TextAlignment.Left, true);
    public static readonly AttachedProperty<WhiteSpace> WhiteSpaceProperty = Register("WhiteSpace", WhiteSpace.Normal, true);
    public static readonly AttachedProperty<bool> EllipsisProperty = Register("Ellipsis", false, true);
    public static readonly AttachedProperty<int> LineClampProperty = Register("LineClamp", 0, true);

    /// <summary>Multiple of the font size; zero keeps the font's own line height.</summary>
    public static readonly AttachedProperty<double> LineHeightProperty = Register("LineHeight", 0d, true);

    /// <summary>In shares of the font size.</summary>
    public static readonly AttachedProperty<double> LetterSpacingProperty = Register("LetterSpacing", 0d, true);
    public static readonly AttachedProperty<TextCase> TextCaseProperty = Register("TextCase", TextCase.None, true);
    public static readonly AttachedProperty<bool> TabularProperty = Register("Tabular", false, true);

#pragma warning disable AVP1001 // Called only from static field initializers above.
    private static AttachedProperty<T> Register<T>(string name, T defaultValue, bool inherits = false)
        => AvaloniaProperty.RegisterAttached<Css, Control, T>(name, defaultValue, inherits);
#pragma warning restore AVP1001

    public static Display GetDisplay(Control c) => c.GetValue(DisplayProperty);
    public static void SetDisplay(Control c, Display v) => c.SetValue(DisplayProperty, v);
    public static double GetGrow(Control c) => c.GetValue(GrowProperty);
    public static void SetGrow(Control c, double v) => c.SetValue(GrowProperty, v);
    public static double GetShrink(Control c) => c.GetValue(ShrinkProperty);
    public static void SetShrink(Control c, double v) => c.SetValue(ShrinkProperty, v);
    public static Length GetBasis(Control c) => c.GetValue(BasisProperty);
    public static void SetBasis(Control c, Length v) => c.SetValue(BasisProperty, v);
    public static int GetOrder(Control c) => c.GetValue(OrderProperty);
    public static void SetOrder(Control c, int v) => c.SetValue(OrderProperty, v);
    public static Align GetAlignSelf(Control c) => c.GetValue(AlignSelfProperty);
    public static void SetAlignSelf(Control c, Align v) => c.SetValue(AlignSelfProperty, v);
    public static bool GetFullRow(Control c) => c.GetValue(FullRowProperty);
    public static void SetFullRow(Control c, bool v) => c.SetValue(FullRowProperty, v);
    public static Length GetWidth(Control c) => c.GetValue(WidthProperty);
    public static void SetWidth(Control c, Length v) => c.SetValue(WidthProperty, v);
    public static Length GetHeight(Control c) => c.GetValue(HeightProperty);
    public static void SetHeight(Control c, Length v) => c.SetValue(HeightProperty, v);
    public static Length GetMinWidth(Control c) => c.GetValue(MinWidthProperty);
    public static void SetMinWidth(Control c, Length v) => c.SetValue(MinWidthProperty, v);
    public static Length GetMinHeight(Control c) => c.GetValue(MinHeightProperty);
    public static void SetMinHeight(Control c, Length v) => c.SetValue(MinHeightProperty, v);
    public static Length GetMaxWidth(Control c) => c.GetValue(MaxWidthProperty);
    public static void SetMaxWidth(Control c, Length v) => c.SetValue(MaxWidthProperty, v);
    public static Length GetMaxHeight(Control c) => c.GetValue(MaxHeightProperty);
    public static void SetMaxHeight(Control c, Length v) => c.SetValue(MaxHeightProperty, v);
    public static bool GetAutoLeft(Control c) => c.GetValue(AutoLeftProperty);
    public static void SetAutoLeft(Control c, bool v) => c.SetValue(AutoLeftProperty, v);
    public static bool GetAutoRight(Control c) => c.GetValue(AutoRightProperty);
    public static void SetAutoRight(Control c, bool v) => c.SetValue(AutoRightProperty, v);
    public static bool GetAutoTop(Control c) => c.GetValue(AutoTopProperty);
    public static void SetAutoTop(Control c, bool v) => c.SetValue(AutoTopProperty, v);
    public static bool GetSquare(Control c) => c.GetValue(SquareProperty);
    public static void SetSquare(Control c, bool v) => c.SetValue(SquareProperty, v);
    public static Position GetPosition(Control c) => c.GetValue(PositionProperty);
    public static void SetPosition(Control c, Position v) => c.SetValue(PositionProperty, v);
    public static Length GetLeft(Control c) => c.GetValue(LeftProperty);
    public static void SetLeft(Control c, Length v) => c.SetValue(LeftProperty, v);
    public static Length GetTop(Control c) => c.GetValue(TopProperty);
    public static void SetTop(Control c, Length v) => c.SetValue(TopProperty, v);
    public static Length GetRight(Control c) => c.GetValue(RightProperty);
    public static void SetRight(Control c, Length v) => c.SetValue(RightProperty, v);
    public static Length GetBottom(Control c) => c.GetValue(BottomProperty);
    public static void SetBottom(Control c, Length v) => c.SetValue(BottomProperty, v);
    public static Direction GetDirection(Control c) => c.GetValue(DirectionProperty);
    public static void SetDirection(Control c, Direction v) => c.SetValue(DirectionProperty, v);
    public static bool GetWrap(Control c) => c.GetValue(WrapProperty);
    public static void SetWrap(Control c, bool v) => c.SetValue(WrapProperty, v);
    public static Justify GetJustify(Control c) => c.GetValue(JustifyProperty);
    public static void SetJustify(Control c, Justify v) => c.SetValue(JustifyProperty, v);
    public static Align GetAlign(Control c) => c.GetValue(AlignProperty);
    public static void SetAlign(Control c, Align v) => c.SetValue(AlignProperty, v);
    public static double GetRowGap(Control c) => c.GetValue(RowGapProperty);
    public static void SetRowGap(Control c, double v) => c.SetValue(RowGapProperty, v);
    public static double GetColumnGap(Control c) => c.GetValue(ColumnGapProperty);
    public static void SetColumnGap(Control c, double v) => c.SetValue(ColumnGapProperty, v);
    public static GridColumns? GetColumns(Control c) => c.GetValue(ColumnsProperty);
    public static void SetColumns(Control c, GridColumns? v) => c.SetValue(ColumnsProperty, v);
    public static Overflow GetOverflow(Control c) => c.GetValue(OverflowProperty);
    public static void SetOverflow(Control c, Overflow v) => c.SetValue(OverflowProperty, v);
    public static bool GetBorderDashed(Control c) => c.GetValue(BorderDashedProperty);
    public static void SetBorderDashed(Control c, bool v) => c.SetValue(BorderDashedProperty, v);
    public static bool GetPassThrough(Control c) => c.GetValue(PassThroughProperty);
    public static void SetPassThrough(Control c, bool v) => c.SetValue(PassThroughProperty, v);
    public static double GetBackdropBlur(Control c) => c.GetValue(BackdropBlurProperty);
    public static void SetBackdropBlur(Control c, double v) => c.SetValue(BackdropBlurProperty, v);
    public static string? GetTransition(Control c) => c.GetValue(TransitionProperty);
    public static void SetTransition(Control c, string? v) => c.SetValue(TransitionProperty, v);
    public static string? GetAnimation(Control c) => c.GetValue(AnimationProperty);
    public static void SetAnimation(Control c, string? v) => c.SetValue(AnimationProperty, v);
    public static TextAlignment GetTextAlign(Control c) => c.GetValue(TextAlignProperty);
    public static void SetTextAlign(Control c, TextAlignment v) => c.SetValue(TextAlignProperty, v);
    public static WhiteSpace GetWhiteSpace(Control c) => c.GetValue(WhiteSpaceProperty);
    public static void SetWhiteSpace(Control c, WhiteSpace v) => c.SetValue(WhiteSpaceProperty, v);
    public static bool GetEllipsis(Control c) => c.GetValue(EllipsisProperty);
    public static void SetEllipsis(Control c, bool v) => c.SetValue(EllipsisProperty, v);
    public static int GetLineClamp(Control c) => c.GetValue(LineClampProperty);
    public static void SetLineClamp(Control c, int v) => c.SetValue(LineClampProperty, v);
    public static double GetLineHeight(Control c) => c.GetValue(LineHeightProperty);
    public static void SetLineHeight(Control c, double v) => c.SetValue(LineHeightProperty, v);
    public static double GetLetterSpacing(Control c) => c.GetValue(LetterSpacingProperty);
    public static void SetLetterSpacing(Control c, double v) => c.SetValue(LetterSpacingProperty, v);
    public static TextCase GetTextCase(Control c) => c.GetValue(TextCaseProperty);
    public static void SetTextCase(Control c, TextCase v) => c.SetValue(TextCaseProperty, v);
    public static bool GetTabular(Control c) => c.GetValue(TabularProperty);
    public static void SetTabular(Control c, bool v) => c.SetValue(TabularProperty, v);
    public static double GetMarginLeft(Control c) => c.GetValue(MarginLeftProperty);
    public static void SetMarginLeft(Control c, double v) => c.SetValue(MarginLeftProperty, v);
    public static double GetMarginTop(Control c) => c.GetValue(MarginTopProperty);
    public static void SetMarginTop(Control c, double v) => c.SetValue(MarginTopProperty, v);
    public static double GetMarginRight(Control c) => c.GetValue(MarginRightProperty);
    public static void SetMarginRight(Control c, double v) => c.SetValue(MarginRightProperty, v);
    public static double GetMarginBottom(Control c) => c.GetValue(MarginBottomProperty);
    public static void SetMarginBottom(Control c, double v) => c.SetValue(MarginBottomProperty, v);
    public static double GetPaddingLeft(Control c) => c.GetValue(PaddingLeftProperty);
    public static void SetPaddingLeft(Control c, double v) => c.SetValue(PaddingLeftProperty, v);
    public static double GetPaddingTop(Control c) => c.GetValue(PaddingTopProperty);
    public static void SetPaddingTop(Control c, double v) => c.SetValue(PaddingTopProperty, v);
    public static double GetPaddingRight(Control c) => c.GetValue(PaddingRightProperty);
    public static void SetPaddingRight(Control c, double v) => c.SetValue(PaddingRightProperty, v);
    public static double GetPaddingBottom(Control c) => c.GetValue(PaddingBottomProperty);
    public static void SetPaddingBottom(Control c, double v) => c.SetValue(PaddingBottomProperty, v);
    public static double GetBorderLeft(Control c) => c.GetValue(BorderLeftProperty);
    public static void SetBorderLeft(Control c, double v) => c.SetValue(BorderLeftProperty, v);
    public static double GetBorderTop(Control c) => c.GetValue(BorderTopProperty);
    public static void SetBorderTop(Control c, double v) => c.SetValue(BorderTopProperty, v);
    public static double GetBorderRight(Control c) => c.GetValue(BorderRightProperty);
    public static void SetBorderRight(Control c, double v) => c.SetValue(BorderRightProperty, v);
    public static double GetBorderBottom(Control c) => c.GetValue(BorderBottomProperty);
    public static void SetBorderBottom(Control c, double v) => c.SetValue(BorderBottomProperty, v);
}
