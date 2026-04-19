using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Rendering.Composition;
using Avalonia.VisualTree;

namespace nbod3d.App.Graphics;

public abstract class DrawingSurfaceControlBase : Control
{
    private readonly Action _update;
    private CompositionSurfaceVisual? _visual;
    private Compositor? _compositor;
    private Boolean _updateQueued;
    private Boolean _initialized;

    protected DrawingSurfaceControlBase()
    {
        _update = UpdateFrame;
    }

    protected CompositionDrawingSurface? Surface { get; private set; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _ = InitializeAsync();
    }

    protected override void OnDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        if (_initialized)
        {
            Surface?.Dispose();
            FreeGraphicsResources();
            Surface = null;
        }

        _initialized = false;
        base.OnDetachedFromLogicalTree(e);
    }

    public void RequestRender()
    {
        if (_initialized && !_updateQueued && _compositor is not null)
        {
            _updateQueued = true;
            _compositor.RequestCompositionUpdate(_update);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == BoundsProperty)
        {
            RequestRender();
        }

        base.OnPropertyChanged(change);
    }

    private async Task InitializeAsync()
    {
        try
        {
            CompositionVisual? selfVisual = ElementComposition.GetElementVisual(this);
            if (selfVisual is null)
            {
                return;
            }

            _compositor = selfVisual.Compositor;
            Surface = _compositor.CreateDrawingSurface();
            _visual = _compositor.CreateSurfaceVisual();
            _visual.Size = new Vector(Bounds.Width, Bounds.Height);
            _visual.Surface = Surface;
            ElementComposition.SetElementChildVisual(this, _visual);
            (Boolean success, String info) result = await DoInitialize(_compositor, Surface);
            OnGraphicsInitialized(result.success, result.info);
            _initialized = result.success;
            if (_initialized)
            {
                RequestRender();
            }
        }
        catch (Exception exception)
        {
            OnGraphicsInitialized(false, exception.ToString());
        }
    }

    private void UpdateFrame()
    {
        _updateQueued = false;
        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null || _visual is null)
        {
            return;
        }

        _visual.Size = new Vector(Bounds.Width, Bounds.Height);
        PixelSize pixelSize = PixelSize.FromSize(Bounds.Size, topLevel.RenderScaling);
        RenderFrame(pixelSize);
    }

    private async Task<(Boolean success, String info)> DoInitialize(Compositor compositor, CompositionDrawingSurface drawingSurface)
    {
        ICompositionGpuInterop? interop = await compositor.TryGetCompositionGpuInterop();
        if (interop is null)
        {
            return (false, "Compositor interop unavailable");
        }

        return InitializeGraphicsResources(compositor, drawingSurface, interop);
    }

    protected virtual void OnGraphicsInitialized(Boolean success, String info)
    {
    }

    protected abstract (Boolean success, String info) InitializeGraphicsResources(
        Compositor compositor,
        CompositionDrawingSurface drawingSurface,
        ICompositionGpuInterop interop);

    protected abstract void FreeGraphicsResources();

    protected abstract void RenderFrame(PixelSize pixelSize);
}
