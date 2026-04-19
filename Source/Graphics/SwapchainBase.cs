using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Rendering.Composition;

namespace nbod3d.App.Graphics;

internal abstract class SwapchainBase<TImage> : IAsyncDisposable where TImage : class, ISwapchainImage
{
    protected SwapchainBase(ICompositionGpuInterop interop, CompositionDrawingSurface target)
    {
        Interop = interop;
        Target = target;
    }

    protected ICompositionGpuInterop Interop { get; }

    protected CompositionDrawingSurface Target { get; }

    private readonly List<TImage> _pendingImages = new List<TImage>();

    protected abstract TImage CreateImage(PixelSize size);

    protected IDisposable BeginDrawCore(PixelSize size, out TImage image)
    {
        TImage selectedImage = CleanupAndFindNextImage(size) ?? CreateImage(size);
        selectedImage.BeginDraw();
        _pendingImages.Remove(selectedImage);
        image = selectedImage;
        return Disposable.Create(() =>
        {
            selectedImage.Present();
            _pendingImages.Add(selectedImage);
        });
    }

    public async ValueTask DisposeAsync()
    {
        foreach (TImage image in _pendingImages)
        {
            await image.DisposeAsync();
        }
    }

    private static Boolean IsBroken(TImage image)
    {
        return image.LastPresent?.IsFaulted == true;
    }

    private static Boolean IsReady(TImage image)
    {
        return image.LastPresent is null || image.LastPresent.Status == TaskStatus.RanToCompletion;
    }

    private TImage? CleanupAndFindNextImage(PixelSize size)
    {
        TImage? firstFound = null;
        Boolean foundMultiple = false;

        for (Int32 index = _pendingImages.Count - 1; index >= 0; index--)
        {
            TImage image = _pendingImages[index];
            Boolean ready = IsReady(image);
            Boolean matches = image.Size == size;
            if (IsBroken(image) || (!matches && ready))
            {
                image.DisposeAsync();
                _pendingImages.RemoveAt(index);
                continue;
            }

            if (matches && ready)
            {
                if (firstFound is null)
                {
                    firstFound = image;
                }
                else
                {
                    foundMultiple = true;
                }
            }
        }

        return foundMultiple ? firstFound : null;
    }
}

internal interface ISwapchainImage : IAsyncDisposable
{
    PixelSize Size { get; }

    Task? LastPresent { get; }

    void BeginDraw();

    void Present();
}
