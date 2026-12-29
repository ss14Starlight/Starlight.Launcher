using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Styling;
using Starlight.Launcher.UI.Native.Controls;

namespace Starlight.Launcher.UI.Native.Styling;

/// <summary>
/// Applies ordinary Avalonia <see cref="Style"/>s to markup elements. Avalonia itself subscribes every control to every
/// class selector in scope, which is unusable with hundreds of class styles; here they are looked up by class name.
/// Later and more specific selectors win, as in CSS, but a sheet of a higher layer beats everything below it.
/// </summary>
internal sealed class StyleEngine
{
    private static readonly Dictionary<AvaloniaProperty, AvaloniaProperty<double>[]> _sides = new()
    {
        [Layoutable.MarginProperty] = [Css.MarginLeftProperty, Css.MarginTopProperty, Css.MarginRightProperty, Css.MarginBottomProperty],
        [Decorator.PaddingProperty] = [Css.PaddingLeftProperty, Css.PaddingTopProperty, Css.PaddingRightProperty, Css.PaddingBottomProperty],
        [Border.BorderThicknessProperty] = [Css.BorderLeftProperty, Css.BorderTopProperty, Css.BorderRightProperty, Css.BorderBottomProperty],
    };

    private readonly Dictionary<string, List<StyleRule>> _rules = [];
    private readonly Dictionary<string, List<StyleRule>> _ancestorRules = [];
    private int _order;

    public void Add(Styles sheet, int layer)
    {
        foreach (var item in sheet)
        {
            if (item is Styles nested)
            {
                Add(nested, layer);
            }
            else if (item is Style { Selector: { } selector } style)
            {
                // "a, b" is printed the same way it is written.
                foreach (var single in selector.ToString().Split(','))
                {
                    var rule = new StyleRule(single.Trim(), style.Setters.OfType<Setter>(), layer, _order++);
                    Index(_rules, rule.Key, rule);
                    foreach (var name in rule.AncestorNames.Distinct())
                        Index(_ancestorRules, name, rule);
                }
            }
        }
    }

    private static void Index(Dictionary<string, List<StyleRule>> index, string name, StyleRule rule)
    {
        if (!index.TryGetValue(name, out var list))
            index[name] = list = [];

        list.Add(rule);
    }

    /// <summary>Styles an element that has just been added or whose classes have changed.</summary>
    public void Apply(IStyledNode node)
    {
        var matched = new List<StyleRule>();
        Collect("", node, matched);
        foreach (var name in node.Control.Classes)
            Collect(name, node, matched);

        matched.Sort(static (a, b) => a.Weight.CompareTo(b.Weight));

        var values = new Dictionary<AvaloniaProperty, object?>();
        foreach (var rule in matched)
        {
            foreach (var (property, value) in rule.Setters)
                Put(values, property, value);
        }

        foreach (var (property, value) in node.InlineStyle)
            Put(values, property, value);

        Combine(values);
        Commit(node, values);
    }

    public void ApplyTree(IStyledNode node)
    {
        Apply(node);
        foreach (var child in node.StyleChildren)
            ApplyTree(child);
    }

    /// <summary>Called when classes or states of an element have changed.</summary>
    public void Changed(IStyledNode node, IReadOnlyCollection<string> names)
    {
        Apply(node);
        if (!names.Any(n => _ancestorRules.TryGetValue(n, out var rules) && rules.Exists(r => r.ReachesInto(node, names))))
            return;

        foreach (var child in node.StyleChildren)
            ApplyTree(child);
    }

    private void Collect(string name, IStyledNode node, List<StyleRule> matched)
    {
        if (!_rules.TryGetValue(name, out var rules))
            return;

        foreach (var rule in rules)
        {
            if (rule.Matches(node))
                matched.Add(rule);
        }
    }

    private static void Put(Dictionary<AvaloniaProperty, object?> values, AvaloniaProperty property, object? value)
    {
        if (!_sides.TryGetValue(property, out var sides))
        {
            values[property] = value;
            return;
        }

        var all = (Thickness)value!;
        (values[sides[0]], values[sides[1]], values[sides[2]], values[sides[3]]) = (all.Left, all.Top, all.Right, all.Bottom);
    }

    private static void Combine(Dictionary<AvaloniaProperty, object?> values)
    {
        foreach (var (property, sides) in _sides)
        {
            if (!Array.Exists(sides, values.ContainsKey))
                continue;

            var parts = Array.ConvertAll(sides, side => values.Remove(side, out var value) ? (double)value! : 0);
            values[property] = new Thickness(parts[0], parts[1], parts[2], parts[3]);
        }
    }

    private static void Commit(IStyledNode node, Dictionary<AvaloniaProperty, object?> values)
    {
        var control = node.Control;
        var applied = node.Applied;
        var old = applied.Values;
        applied.Values = values;

        foreach (var property in values.Keys.ToArray())
        {
            if (values[property] is IThemeValue value)
                values[property] = value is Paint { Expression: Paint.CurrentText } ? value : value.Resolve(LauncherTheme.Current);
        }

        // Transitions must not run while an element gets its first look.
        var transitionsChanged = !Equals(values.GetValueOrDefault(Css.TransitionProperty), old.GetValueOrDefault(Css.TransitionProperty));

        foreach (var (property, _) in old)
        {
            if (values.ContainsKey(property))
                continue;

            if (applied.Bindings.Remove(property, out var binding))
                binding.Dispose();

            Clear(control, property);
        }

        foreach (var (property, value) in values)
        {
            if (old.TryGetValue(property, out var previous) && Equals(previous, value))
                continue;

            if (applied.Bindings.Remove(property, out var binding))
                binding.Dispose();

            if (value is Paint)
                applied.Bindings[property] = control.Bind(property, control.GetObservable(TextElement.ForegroundProperty));
            else if (property.OwnerType.IsInstanceOfType(control) || property.IsAttached || AvaloniaPropertyRegistry.Instance.IsRegistered(control, property))
                _ = control.SetValue(property, value);
        }

        if (transitionsChanged)
        {
            var transitions = TransitionParser.Parse(values.GetValueOrDefault(Css.TransitionProperty) as string);
            if (control is Box box)
                box.SetTransitions(transitions);
            else
                control.Transitions = transitions;
        }

        var animation = values.GetValueOrDefault(Css.AnimationProperty) as string;
        if (animation != (old.GetValueOrDefault(Css.AnimationProperty) as string))
            Animate(control, applied, animation);
    }

    private static void Clear(Control control, AvaloniaProperty property)
    {
        var transitions = control.Transitions;
        var transition = control.IsAnimating(property) ? transitions?.OfType<TransitionBase>().FirstOrDefault(t => t.Property == property) : null;
        if (transition is null)
        {
            control.ClearValue(property);
            return;
        }

        _ = transitions!.Remove(transition);
        control.ClearValue(property);
        transitions.Add(transition);
    }

    private static void Animate(Control control, AppliedStyle applied, string? animation)
    {
        applied.Animation?.Cancel();
        applied.Animation = null;
        if (string.IsNullOrEmpty(animation))
            return;

        var cancel = applied.Animation = new CancellationTokenSource();
        foreach (var part in animation.Split(','))
            _ = Animations.Create(part).RunAsync(control, cancel.Token);
    }

    public static void Release(IStyledNode node) => node.Applied.Animation?.Cancel();
}
