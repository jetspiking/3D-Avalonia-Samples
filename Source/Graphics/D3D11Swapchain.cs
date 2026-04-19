using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D11;
using Silk.NET.DXGI;

namespace nbod3d.App.Graphics;

internal sealed class D3D11Swapchain : SwapchainBase<D3D11SwapchainImage>
{
    private readonly ComPtr<ID3D11Device> _device;

    public D3D11Swapchain(ComPtr<ID3D11Device> device, ICompositionGpuInterop interop, CompositionDrawingSurface target)
        : base(interop, target)
    {
        _device = device;
    }

    protected override D3D11SwapchainImage CreateImage(PixelSize size)
    {
        return new D3D11SwapchainImage(_device, size, Interop, Target);
    }

    public IDisposable BeginDraw(PixelSize size, out ComPtr<ID3D11RenderTargetView> view)
    {
        IDisposable scope = BeginDrawCore(size, out D3D11SwapchainImage image);
        view = image.RenderTargetView;
        return scope;
    }
}

internal sealed class D3D11SwapchainImage : ISwapchainImage
{
    private readonly ICompositionGpuInterop _interop;
    private readonly CompositionDrawingSurface _target;
    private readonly IntPtr _handle;
    private readonly PlatformGraphicsExternalImageProperties _properties;
    private readonly ComPtr<ID3D11Texture2D> _texture;
    private readonly ComPtr<IDXGIKeyedMutex> _mutex;
    private readonly ComPtr<ID3D11RenderTargetView> _renderTargetView;
    private ICompositionImportedGpuImage? _imported;

    public unsafe D3D11SwapchainImage(
        ComPtr<ID3D11Device> device,
        PixelSize size,
        ICompositionGpuInterop interop,
        CompositionDrawingSurface target)
    {
        Size = size;
        _interop = interop;
        _target = target;
        ComPtr<ID3D11Texture2D> texture = default;
        Texture2DDesc textureDesc = new Texture2DDesc
        {
            Format = Format.FormatR8G8B8A8Unorm,
            Width = (UInt32)size.Width,
            Height = (UInt32)size.Height,
            ArraySize = 1,
            MipLevels = 1,
            SampleDesc = new SampleDesc(1, 0),
            Usage = Usage.Default,
            BindFlags = (UInt32)(BindFlag.RenderTarget | BindFlag.ShaderResource),
            CPUAccessFlags = 0,
            MiscFlags = (UInt32)ResourceMiscFlag.SharedKeyedmutex
        };
        SilkMarshal.ThrowHResult(device.CreateTexture2D(&textureDesc, (SubresourceData*)0, texture.GetAddressOf()));
        _texture = texture;
        _mutex = _texture.QueryInterface<IDXGIKeyedMutex>();

        using (ComPtr<IDXGIResource> resource = _texture.QueryInterface<IDXGIResource>())
        {
            void* sharedHandle = null;
            SilkMarshal.ThrowHResult(resource.GetSharedHandle(ref sharedHandle));
            _handle = (IntPtr)sharedHandle;
        }

        _properties = new PlatformGraphicsExternalImageProperties
        {
            Width = size.Width,
            Height = size.Height,
            Format = PlatformGraphicsExternalImageFormat.B8G8R8A8UNorm
        };

        SilkMarshal.ThrowHResult(device.CreateRenderTargetView(_texture, null, ref _renderTargetView));
    }

    public PixelSize Size { get; }

    public Task? LastPresent { get; private set; }

    public ComPtr<ID3D11RenderTargetView> RenderTargetView
    {
        get
        {
            return _renderTargetView;
        }
    }

    public void BeginDraw()
    {
        _mutex.AcquireSync(0, Int32.MaxValue);
    }

    public void Present()
    {
        _mutex.ReleaseSync(1);
        _imported ??= _interop.ImportImage(
            new PlatformHandle(_handle, KnownPlatformGraphicsExternalImageHandleTypes.D3D11TextureGlobalSharedHandle),
            _properties);
        LastPresent = _target.UpdateWithKeyedMutexAsync(_imported, 1, 0);
    }

    public async ValueTask DisposeAsync()
    {
        if (LastPresent is not null)
        {
            try
            {
                await LastPresent;
            }
            catch
            {
            }
        }

        _renderTargetView.Dispose();
        _mutex.Dispose();
        _texture.Dispose();
    }
}
