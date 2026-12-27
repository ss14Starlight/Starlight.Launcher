using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.Logging;

namespace Starlight.Launcher.UI.Native.Rendering;

#pragma warning disable BL0006 // Custom renderers have to work with render tree types.

/// <summary>Applies the changes of Blazor components to a tree of <see cref="Node"/>s.</summary>
internal sealed class AvaloniaRenderer(IServiceProvider services, ILoggerFactory loggerFactory, NativeHost host)
    : Renderer(services, loggerFactory)
{
    private sealed class ElementContext(ElementNode node) : ElementReferenceContext, IElementContext
    {
        public ElementNode Node { get; } = node;
    }

    internal interface IElementContext
    {
        ElementNode Node { get; }
    }

    private readonly ILogger _logger = loggerFactory.CreateLogger<AvaloniaRenderer>();
    private readonly Dictionary<int, ComponentNode> _components = [];
    private readonly HashSet<ElementNode> _dirty = [];

    public override Dispatcher Dispatcher { get; } = new AvaloniaDispatcher();

    protected override RendererInfo RendererInfo { get; } = new("Native", true);

    public async Task AddRoot(Type component, ElementNode root, ParameterView parameters)
    {
        var instance = InstantiateComponent(component);
        var id = AssignRootComponentId(instance);
        var node = new ComponentNode();
        root.Insert(root.Children.Count, node);
        _components[id] = node;
        await RenderRootComponentAsync(id, parameters);
    }

    public async Task Dispatch(ulong handler, EventArgs args)
    {
        try
        {
            await DispatchEventAsync(handler, null, args);
        }
        catch (ArgumentException e)
        {
            // The element was rendered anew between the input and its handling.
            _logger.LogDebug(e, "Event handler {Handler} no longer exists", handler);
        }
        catch (Exception e)
        {
            HandleException(e);
        }
    }

    // Callers would get BL0006 for DisposeAsync, it is declared in the base class.
    public ValueTask CloseAsync() => DisposeAsync();

    protected override void HandleException(Exception exception)
        => _logger.LogError(exception, "Unhandled exception in the interface");

    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch)
    {
        host.BeginBatch();
        try
        {
            var frames = renderBatch.ReferenceFrames.Array;
            for (var i = 0; i < renderBatch.UpdatedComponents.Count; i++)
            {
                ref var diff = ref renderBatch.UpdatedComponents.Array[i];
                if (diff.Edits.Count > 0 && _components.TryGetValue(diff.ComponentId, out var component))
                    ApplyEdits(component, diff.Edits, frames);
            }

            for (var i = 0; i < renderBatch.DisposedComponentIDs.Count; i++)
                _ = _components.Remove(renderBatch.DisposedComponentIDs.Array[i]);

            foreach (var element in _dirty)
                element.Rebuild();

            _dirty.Clear();
        }
        finally
        {
            host.EndBatch();
        }

        return Task.CompletedTask;
    }

    private void MarkDirty(ContainerNode container)
    {
        if ((container as ElementNode ?? container.Host) is { } element)
            _ = _dirty.Add(element);
    }

    private void ApplyEdits(ComponentNode component, ArrayBuilderSegment<RenderTreeEdit> edits, RenderTreeFrame[] frames)
    {
        ContainerNode current = component;
        var childOffset = new Stack<ContainerNode>();
        List<(int From, int To)>? permutation = null;

        for (var i = edits.Offset; i < edits.Offset + edits.Count; i++)
        {
            ref var edit = ref edits.Array[i];
            switch (edit.Type)
            {
                case RenderTreeEditType.PrependFrame:
                    _ = InsertFrame(current, edit.SiblingIndex, frames, edit.ReferenceFrameIndex);
                    MarkDirty(current);
                    break;
                case RenderTreeEditType.RemoveFrame:
                    var removed = current.Children[edit.SiblingIndex];
                    current.Children.RemoveAt(edit.SiblingIndex);
                    host.Release(removed);
                    MarkDirty(current);
                    break;
                case RenderTreeEditType.SetAttribute:
                    SetAttribute((ElementNode)current.Children[edit.SiblingIndex], ref frames[edit.ReferenceFrameIndex]);
                    break;
                case RenderTreeEditType.RemoveAttribute:
                    ((ElementNode)current.Children[edit.SiblingIndex]).RemoveAttribute(edit.RemovedAttributeName!);
                    break;
                case RenderTreeEditType.UpdateText:
                    ((TextFrame)current.Children[edit.SiblingIndex]).Text = frames[edit.ReferenceFrameIndex].TextContent;
                    MarkDirty(current);
                    break;
                case RenderTreeEditType.UpdateMarkup:
                    host.Release(current.Children[edit.SiblingIndex]);
                    current.Children.RemoveAt(edit.SiblingIndex);
                    InsertMarkup(current, edit.SiblingIndex, frames[edit.ReferenceFrameIndex].MarkupContent);
                    MarkDirty(current);
                    break;
                case RenderTreeEditType.StepIn:
                    childOffset.Push(current);
                    current = (ContainerNode)current.Children[edit.SiblingIndex];
                    break;
                case RenderTreeEditType.StepOut:
                    current = childOffset.Pop();
                    break;
                case RenderTreeEditType.PermutationListEntry:
                    (permutation ??= []).Add((edit.SiblingIndex, edit.MoveToSiblingIndex));
                    break;
                case RenderTreeEditType.PermutationListEnd:
                    var source = current.Children.ToArray();
                    foreach (var (from, to) in permutation!)
                        current.Children[to] = source[from];

                    permutation = null;
                    MarkDirty(current);
                    break;
                default:
                    throw new NotSupportedException($"Unknown edit {edit.Type}");
            }
        }
    }

    private void InsertRange(ContainerNode parent, int index, RenderTreeFrame[] frames, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            index += InsertFrame(parent, index, frames, i);
            i += Descendants(ref frames[i]);
        }
    }

    private static int Descendants(ref RenderTreeFrame frame) => frame.FrameType switch
    {
        RenderTreeFrameType.Element => frame.ElementSubtreeLength - 1,
        RenderTreeFrameType.Component => frame.ComponentSubtreeLength - 1,
        RenderTreeFrameType.Region => frame.RegionSubtreeLength - 1,
        _ => 0,
    };

    /// <summary>Returns how many nodes have been added to the parent.</summary>
    private int InsertFrame(ContainerNode parent, int index, RenderTreeFrame[] frames, int position)
    {
        ref var frame = ref frames[position];
        switch (frame.FrameType)
        {
            case RenderTreeFrameType.Element:
                InsertElement(parent, index, frames, position);
                return 1;
            case RenderTreeFrameType.Text:
                parent.Insert(index, new TextFrame(frame.TextContent));
                return 1;
            case RenderTreeFrameType.Markup:
                InsertMarkup(parent, index, frame.MarkupContent);
                return 1;
            case RenderTreeFrameType.Component:
                var component = new ComponentNode();
                parent.Insert(index, component);
                _components[frame.ComponentId] = component;
                return 1;
            case RenderTreeFrameType.Region:
                var before = parent.Children.Count;
                InsertRange(parent, index, frames, position + 1, position + frame.RegionSubtreeLength);
                return parent.Children.Count - before;
            case RenderTreeFrameType.ElementReferenceCapture:
                if (parent is ElementNode element)
                    frame.ElementReferenceCaptureAction(new ElementReference(frame.ElementReferenceCaptureId, new ElementContext(element)));

                return 0;
            default:
                return 0;
        }
    }

    private void InsertElement(ContainerNode parent, int index, RenderTreeFrame[] frames, int position)
    {
        ref var frame = ref frames[position];
        var element = new ElementNode(host, frame.ElementName);
        parent.Insert(index, element);
        host.Added(element);

        var end = position + frame.ElementSubtreeLength;
        var i = position + 1;
        for (; i < end && frames[i].FrameType == RenderTreeFrameType.Attribute; i++)
            SetAttribute(element, ref frames[i]);

        InsertRange(element, 0, frames, i, end);
        _ = _dirty.Add(element);
    }

    private void InsertMarkup(ContainerNode parent, int index, string markup)
    {
        var node = new MarkupNode();
        parent.Insert(index, node);
        MarkupParser.Parse(markup, node, host);
        host.AddedMarkup(node);
    }

    private static void SetAttribute(ElementNode element, ref RenderTreeFrame frame)
    {
        if (frame.AttributeEventHandlerId > 0)
            element.SetHandler(frame.AttributeName, frame.AttributeEventHandlerId);
        else
            element.SetAttribute(frame.AttributeName, frame.AttributeValue);
    }
}
