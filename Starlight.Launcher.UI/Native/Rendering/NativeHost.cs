using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Starlight.Launcher.UI.Native.Controls;
using Starlight.Launcher.UI.Native.Styling;
using PointerEventArgs = Avalonia.Input.PointerEventArgs;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>Shows a Blazor component as Avalonia controls.</summary>
public sealed class NativeHost : Decorator
{
    private readonly StyleEngine _styles = new();
    private readonly AvaloniaRenderer _renderer;
    private readonly NativeNavigation _navigation;
    private readonly ViewportInfo _viewport;
    private readonly ElementNode _root;
    private readonly List<ElementNode> _added = [];
    private readonly Dictionary<ElementNode, HashSet<string>> _changed = [];
    private int _batchDepth;
    private PointerEventArgs? _lastPointer;
    private KeyEventArgs? _lastKey;
    private readonly List<ElementNode> _pressed = [];

    static NativeHost()
    {
        _ = PointerPressedEvent.AddClassHandler<Box>((b, e) => Find(b)?.OnPressed(e), handledEventsToo: true);
        _ = PointerReleasedEvent.AddClassHandler<Box>((b, e) => Find(b)?.OnReleased(e), handledEventsToo: true);
        _ = PointerCaptureLostEvent.AddClassHandler<Box>((b, _) => Find(b)?.ReleasePressed());
        _ = KeyDownEvent.AddClassHandler<Box>((b, e) => Find(b)?.OnKey(e));
    }

    public NativeHost(IServiceProvider services, Type component)
    {
        StyleSheets.AddTo(_styles);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Antialias);
        StyleToolTips();

        _navigation = (NativeNavigation)services.GetRequiredService<NavigationManager>();
        _viewport = services.GetRequiredService<ViewportInfo>();
        _root = new ElementNode(this, "body");
        Child = _root.Control;
        _styles.Apply(_root);
        _root.IsStyled = true;

        _renderer = new AvaloniaRenderer(services, services.GetRequiredService<ILoggerFactory>(), this);
        LauncherTheme.Changed += OnThemeChanged;
        _ = _renderer.Dispatcher.InvokeAsync(() => _renderer.AddRoot(component, _root, ParameterView.Empty));
    }

    /// <summary>Stops the background animation, for the time the window is not in use.</summary>
    public bool IsPaused
    {
        get;
        set
        {
            field = value;
            if (Background.AnimatedBackground.Current is { } background)
                background.IsPaused = value;
        }
    }

    private static NativeHost? Find(Box box) => box.GetValue(ElementNode.NodeProperty)?.Owner;

    public async Task CloseAsync()
    {
        LauncherTheme.Changed -= OnThemeChanged;
        await _renderer.DisposeAsync();
    }

    private void OnThemeChanged()
    {
        _styles.ApplyTree(_root);
        StyleToolTips();
    }

    // Tooltips belong to Avalonia and not to the markup, so they get an ordinary style.
    private void StyleToolTips()
    {
        var theme = LauncherTheme.Current;
        Styles.Clear();
        Styles.Add(new Style(x => x.OfType<ToolTip>())
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty, theme.Brush("surface")),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, theme.Brush("text-primary")),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.BorderBrushProperty, theme.Brush("divider")),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.PaddingProperty, new Thickness(8, 4)),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.FontFamilyProperty, new FontFamily("avares://Starlight.Launcher.UI/Assets/Fonts#Inter 18pt")),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.FontSizeProperty, 12d),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.FontWeightProperty, FontWeight.Medium),
            },
        });
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width))
        {
            if (Box.ViewportHeight != availableSize.Height)
            {
                Box.ViewportHeight = availableSize.Height;
                RelayoutViewportSized(_root);
            }

            foreach (var width in ViewportInfo.Breakpoints)
                _root.Control.Classes.Set($"max-{width}", availableSize.Width <= width);
        }

        return base.MeasureOverride(availableSize);
    }

    // Cached sizes do not know about window height, "vh" lengths have to be measured anew.
    private static void RelayoutViewportSized(ElementNode node)
    {
        foreach (var child in node.StyleChildren.OfType<ElementNode>())
        {
            if (Box.DependsOnViewport(child.Control))
                Box.ContentChanged(child.Control);

            RelayoutViewportSized(child);
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _viewport.Update(e.NewSize);
    }

    // Removing a focused control raises its events in the middle of a batch, and batches cannot be nested.
    internal Task Dispatch(ulong handler, EventArgs args) => _batchDepth > 0
        ? Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => _renderer.Dispatch(handler, args))
        : _renderer.Dispatcher.InvokeAsync(() => _renderer.Dispatch(handler, args));

    internal void BeginBatch() => _batchDepth++;

    internal void EndBatch()
    {
        if (--_batchDepth > 0)
            return;

        foreach (var node in _added)
        {
            // Parents come before children, a styled parent gives the final result at once.
            if (node.IsStyled || node.IsReleased)
                continue;

            _styles.Apply(node);
            node.IsStyled = true;
        }

        _added.Clear();

        foreach (var (node, names) in _changed)
        {
            if (!node.IsReleased)
                _styles.Changed(node, names);
        }

        _changed.Clear();
    }

    internal void Added(ElementNode node) => _added.Add(node);

    internal void AddedMarkup(ContainerNode container)
    {
        foreach (var child in container.Children)
        {
            if (child is not ContainerNode inner)
                continue;

            if (inner is ElementNode element)
                Added(element);

            AddedMarkup(inner);
            (inner as ElementNode)?.Rebuild();
        }
    }

    internal void ClassesChanged(ElementNode node, string[] names)
    {
        if (_batchDepth == 0)
        {
            _styles.Changed(node, names);
            return;
        }

        if (!_changed.TryGetValue(node, out var all))
            _changed[node] = all = [];

        all.UnionWith(names);
    }

    internal void Release(Node node)
    {
        if (node is ElementNode element)
        {
            StyleEngine.Release(element);
            element.IsStyled = false;
            element.IsReleased = true;
            _ = _pressed.Remove(element);
        }

        if (node is ContainerNode container)
        {
            foreach (var child in container.Children)
                Release(child);
        }
    }

    // Every box on the route gets the event, the first call is the innermost one and handles it for all.
    private void OnPressed(PointerPressedEventArgs e)
    {
        if (_lastPointer == e)
            return;

        _lastPointer = e;
        ReleasePressed();
        if (!e.Properties.IsLeftButtonPressed || IsOverDisabled(e))
            return;

        for (var node = ElementNode.Of(e.Source); node is not null; node = node.Host)
        {
            _pressed.Add(node);
            ((IPseudoClasses)node.Control.Classes).Set(":pressed", true);
            if (node.Stops("onclick"))
                break;
        }
    }

    // Avalonia sends input over a disabled control to whatever is below, in a browser such a click is lost.
    private static bool IsOverDisabled(PointerPressedEventArgs e)
    {
        if (TopLevel.GetTopLevel(e.Source as Visual) is not { } top)
            return false;

        var source = ElementNode.Of(e.Source);
        for (var node = ElementNode.Of(top.InputHitTest(e.GetPosition(top), enabledElementsOnly: false)); node is not null && node != source; node = node.Host)
        {
            if (node.IsDisabled)
                return true;
        }

        return false;
    }

    private void OnReleased(PointerReleasedEventArgs e)
    {
        if (_lastPointer == e)
            return;

        _lastPointer = e;
        if (e.InitialPressMouseButton != MouseButton.Left || _pressed.Count == 0)
            return;

        var pressed = _pressed.ToArray();
        ReleasePressed();

        if (TopLevel.GetTopLevel(e.Source as Visual) is not { } top)
            return;

        var target = ElementNode.Of(top.InputHitTest(e.GetPosition(top)));
        while (target is not null && !pressed.Contains(target))
            target = target.Host;

        target?.Click(e.KeyModifiers);
    }

    /// <summary>Forgets the pressed elements, so releasing the button is not a click any more.</summary>
    internal void ReleasePressed()
    {
        foreach (var node in _pressed)
            ((IPseudoClasses)node.Control.Classes).Set(":pressed", false);

        _pressed.Clear();
    }

    private void OnKey(KeyEventArgs e)
    {
        if (_lastKey == e || ElementNode.Of(e.Source) is not { } node)
            return;

        _lastKey = e;
        _ = node.Bubble("onkeydown", new KeyboardEventArgs
        {
            Key = KeyName(e),
            CtrlKey = e.KeyModifiers.HasFlag(KeyModifiers.Control),
            ShiftKey = e.KeyModifiers.HasFlag(KeyModifiers.Shift),
            AltKey = e.KeyModifiers.HasFlag(KeyModifiers.Alt),
        });

        if (e.Key is Key.Enter or Key.Space && e.Source is Box)
        {
            e.Handled = true;
            node.Click(e.KeyModifiers);
        }
    }

    private static string KeyName(KeyEventArgs e) => e.Key switch
    {
        Key.Enter => "Enter",
        Key.Escape => "Escape",
        Key.Space => " ",
        Key.Up => "ArrowUp",
        Key.Down => "ArrowDown",
        Key.Left => "ArrowLeft",
        Key.Right => "ArrowRight",
        _ => e.KeySymbol ?? e.Key.ToString(),
    };

    internal void Follow(string href) => _navigation.Follow(href);
}
