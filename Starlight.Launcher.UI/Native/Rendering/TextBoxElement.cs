using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Native.Controls;
using Starlight.Launcher.UI.Native.Styling;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>"sl-textbox", a bare text box. The frame and the label around it belong to the text field component.</summary>
internal sealed class TextBoxElement : TextBox, INativeElement
{
    private static readonly ResourceDictionary _resources =
        (ResourceDictionary)AvaloniaXamlLoader.Load(new Uri("avares://Starlight.Launcher.UI/Native/Styles/TextBox.axaml"));

    private readonly ElementNode _node;
    private bool _updating;
    private string _committed = "";

    public TextBoxElement(ElementNode node)
    {
        _node = node;
        Theme = (ControlTheme)_resources["BareTextBox"]!;
        VerticalContentAlignment = VerticalAlignment.Center;
        RefreshSelection();
        _ = Bind(CaretBrushProperty, this.GetObservable(ForegroundProperty));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LauncherTheme.Changed += RefreshSelection;
        RefreshSelection();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        LauncherTheme.Changed -= RefreshSelection;
    }

    private void RefreshSelection() => SelectionBrush = LauncherTheme.Current.Brush("primary/40");

    protected override Type StyleKeyOverride => typeof(TextBox);

    public void SetAttribute(string name, object? value)
    {
        switch (name)
        {
            case "value":
                var text = value as string ?? "";
                _committed = text;
                if ((Text ?? "") == text)
                    break;

                _updating = true;
                Text = text;
                _updating = false;
                break;
            case "placeholder":
                PlaceholderText = value as string;
                break;
            case "readonly":
                IsReadOnly = value is true or "";
                break;
            case "password":
                PasswordChar = value is true ? '\u2022' : default;
                break;
            case "maxlength":
                MaxLength = Number(value, 0);
                break;
            case "lines":
                var lines = Number(value, 1);
                AcceptsReturn = lines > 1;
                TextWrapping = lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap;
                MinLines = lines;
                VerticalContentAlignment = lines > 1 ? VerticalAlignment.Top : VerticalAlignment.Center;
                break;
            case "max-lines":
                MaxLines = Number(value, 0);
                break;
            case "autofocus" when value is true or "":
                AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => Focus());
                break;
        }
    }

    // Attributes of an element arrive as text.
    private static int Number(object? value, int fallback)
        => value is null ? fallback : Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty && !_updating && _node is not null)
            _ = _node.Raise("oninput", new ChangeEventArgs { Value = Text ?? "" });
        else if (change.Property == TextElement.FontSizeProperty || (change.Property == BoundsProperty && AcceptsReturn))
            Box.ContentChanged(this);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !AcceptsReturn)
            Commit();

        base.OnKeyDown(e);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        Commit();
    }

    private void Commit()
    {
        var text = Text ?? "";
        if (_committed == text)
            return;

        _committed = text;
        _ = _node.Raise("onchange", new ChangeEventArgs { Value = text });
    }
}
