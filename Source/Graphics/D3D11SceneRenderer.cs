using System;
using System.Numerics;
using Avalonia;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D.Compilers;
using Silk.NET.Direct3D11;
using Silk.NET.DXGI;

namespace nbod3d.App.Graphics;

internal sealed class D3D11SceneRenderer : IDisposable
{
    private static readonly D3DCompiler Compiler = D3DCompiler.GetApi();
    private ComPtr<ID3D11Device> _device;
    private ComPtr<ID3D11DeviceContext> _context;
    private D3D11Swapchain? _swapchain;
    private ComPtr<ID3D11Texture2D> _depthBuffer;
    private ComPtr<ID3D11DepthStencilView> _depthView;
    private ComPtr<ID3D11VertexShader> _vertexShader;
    private ComPtr<ID3D11PixelShader> _pixelShader;
    private ComPtr<ID3D11InputLayout> _inputLayout;
    private ComPtr<ID3D11Buffer> _constantBuffer;
    private ComPtr<ID3D11Buffer> _lineBuffer;
    private ComPtr<ID3D11Buffer> _triangleBuffer;
    private UInt32 _lineBufferCapacity;
    private UInt32 _triangleBufferCapacity;
    private PixelSize _lastSize;
    private SceneGeometry? _uploadedGeometry;

    public unsafe (Boolean success, String info) Initialize(CompositionDrawingSurface surface, ICompositionGpuInterop interop)
    {
        if (!SupportsD3D11SharedHandle(interop))
        {
            return (false, "D3D11 shared handle import unavailable");
        }

        using DXGI dxgi = new DXGI(DXGI.CreateDefaultContext(new String[] { "DXGI.dll" }));
        using D3D11 d3d11 = new D3D11(D3D11.CreateDefaultContext(new String[] { "d3d11.dll" }));
        using ComPtr<IDXGIFactory1> factory = dxgi.CreateDXGIFactory1<IDXGIFactory1>();
        using ComPtr<IDXGIAdapter> adapter = default;
        SilkMarshal.ThrowHResult(factory.EnumAdapters(0, adapter.GetAddressOf()));

        const Int32 featureLevelCount = 8;
        D3DFeatureLevel* featureLevels = stackalloc D3DFeatureLevel[featureLevelCount]
        {
            D3DFeatureLevel.Level121,
            D3DFeatureLevel.Level120,
            D3DFeatureLevel.Level111,
            D3DFeatureLevel.Level110,
            D3DFeatureLevel.Level100,
            D3DFeatureLevel.Level93,
            D3DFeatureLevel.Level92,
            D3DFeatureLevel.Level91
        };

        ComPtr<ID3D11Device> device = default;
        ComPtr<ID3D11DeviceContext> context = default;
        D3DFeatureLevel actualFeatureLevel;
        SilkMarshal.ThrowHResult(d3d11.CreateDevice(
            adapter,
            D3DDriverType.Unknown,
            IntPtr.Zero,
            0,
            featureLevels,
            featureLevelCount,
            D3D11.SdkVersion,
            device.GetAddressOf(),
            &actualFeatureLevel,
            context.GetAddressOf()));

        _device = device;
        _context = context;
        _swapchain = new D3D11Swapchain(_device, interop, surface);
        CreateShaders();
        CreateConstantBuffer();
        return (true, "D3D11 " + actualFeatureLevel.ToString());
    }

    public unsafe void Render(PixelSize pixelSize, SceneGeometry geometry, Matrix4x4 view, Matrix4x4 projection)
    {
        if (_swapchain is null || pixelSize.Width <= 0 || pixelSize.Height <= 0)
        {
            return;
        }

        if (pixelSize != _lastSize)
        {
            Resize(pixelSize);
        }

        using IDisposable scope = _swapchain.BeginDraw(pixelSize, out ComPtr<ID3D11RenderTargetView> renderTargetView);
        ID3D11RenderTargetView** renderTargetViews = stackalloc ID3D11RenderTargetView*[1];
        renderTargetViews[0] = renderTargetView.Handle;
        _context.Handle->OMSetRenderTargets(1, renderTargetViews, _depthView.Handle);

        Vector4 clearColor = new Vector4(0.028f, 0.043f, 0.075f, 1.0f);
        _context.ClearDepthStencilView(_depthView, (UInt32)ClearFlag.Depth, 1.0f, 0);
        _context.ClearRenderTargetView(renderTargetView, (Single*)&clearColor);

        Matrix4x4 viewProjection = Matrix4x4.Transpose(view * projection);
        _context.UpdateSubresource(_constantBuffer, 0, null, &viewProjection, 0, 0);

        _context.IASetInputLayout(_inputLayout);
        ID3D11Buffer** constantBuffers = stackalloc ID3D11Buffer*[1];
        constantBuffers[0] = _constantBuffer.Handle;
        _context.Handle->VSSetConstantBuffers(0, 1, constantBuffers);
        _context.VSSetShader(_vertexShader, (ID3D11ClassInstance**)0, 0);
        _context.PSSetShader(_pixelShader, (ID3D11ClassInstance**)0, 0);

        if (geometry.TriangleVertices.Length > 0)
        {
            EnsureGeometryUploaded(geometry);
            UInt32 stride = (UInt32)sizeof(SceneVertex);
            UInt32 offset = 0;
            ID3D11Buffer** triangleBuffers = stackalloc ID3D11Buffer*[1];
            triangleBuffers[0] = _triangleBuffer.Handle;
            _context.IASetPrimitiveTopology(D3DPrimitiveTopology.D3D10PrimitiveTopologyTrianglelist);
            _context.Handle->IASetVertexBuffers(0, 1, triangleBuffers, &stride, &offset);
            _context.Draw((UInt32)geometry.TriangleVertices.Length, 0);
        }

        if (geometry.LineVertices.Length > 0)
        {
            EnsureGeometryUploaded(geometry);
            UInt32 stride = (UInt32)sizeof(SceneVertex);
            UInt32 offset = 0;
            ID3D11Buffer** lineBuffers = stackalloc ID3D11Buffer*[1];
            lineBuffers[0] = _lineBuffer.Handle;
            _context.IASetPrimitiveTopology(D3DPrimitiveTopology.D3D10PrimitiveTopologyLinelist);
            _context.Handle->IASetVertexBuffers(0, 1, lineBuffers, &stride, &offset);
            _context.Draw((UInt32)geometry.LineVertices.Length, 0);
        }
    }

    public void Dispose()
    {
        if (_swapchain is not null)
        {
            _swapchain.DisposeAsync().GetAwaiter().GetResult();
            _swapchain = null;
        }

        _triangleBuffer.Dispose();
        _lineBuffer.Dispose();
        _constantBuffer.Dispose();
        _inputLayout.Dispose();
        _pixelShader.Dispose();
        _vertexShader.Dispose();
        _depthView.Dispose();
        _depthBuffer.Dispose();
        _context.Dispose();
        _device.Dispose();
    }

    private void EnsureGeometryUploaded(SceneGeometry geometry)
    {
        if (ReferenceEquals(_uploadedGeometry, geometry))
        {
            return;
        }

        UploadVertices(geometry.TriangleVertices, ref _triangleBuffer, ref _triangleBufferCapacity);
        UploadVertices(geometry.LineVertices, ref _lineBuffer, ref _lineBufferCapacity);
        _uploadedGeometry = geometry;
    }

    private unsafe void CreateShaders()
    {
        using ComPtr<ID3D10Blob> vertexShaderByteCode = CompileShader("Graphics\\LineShader.fx", "VSMain", "vs_4_0");
        using ComPtr<ID3D10Blob> pixelShaderByteCode = CompileShader("Graphics\\LineShader.fx", "PSMain", "ps_4_0");
        SilkMarshal.ThrowHResult(_device.CreateVertexShader(
            vertexShaderByteCode.GetBufferPointer(),
            vertexShaderByteCode.GetBufferSize(),
            (ID3D11ClassLinkage*)0,
            _vertexShader.GetAddressOf()));
        SilkMarshal.ThrowHResult(_device.CreatePixelShader(
            pixelShaderByteCode.GetBufferPointer(),
            pixelShaderByteCode.GetBufferSize(),
            (ID3D11ClassLinkage*)0,
            _pixelShader.GetAddressOf()));

        using ComPtr<ID3D10Blob> signature = default;
        SilkMarshal.ThrowHResult(Compiler.GetInputSignatureBlob(
            vertexShaderByteCode.GetBufferPointer(),
            vertexShaderByteCode.GetBufferSize(),
            signature.GetAddressOf()));

        IntPtr positionName = SilkMarshal.StringToPtr("POSITION", NativeStringEncoding.LPStr);
        IntPtr colorName = SilkMarshal.StringToPtr("COLOR", NativeStringEncoding.LPStr);
        try
        {
            const Int32 inputCount = 2;
            InputElementDesc* inputs = stackalloc InputElementDesc[inputCount]
            {
                new InputElementDesc((Byte*)positionName, 0, Format.FormatR32G32B32Float, 0, 0),
                new InputElementDesc((Byte*)colorName, 0, Format.FormatR32G32B32A32Float, 0, 12)
            };
            SilkMarshal.ThrowHResult(_device.CreateInputLayout(
                inputs,
                inputCount,
                signature.GetBufferPointer(),
                signature.GetBufferSize(),
                _inputLayout.GetAddressOf()));
        }
        finally
        {
            SilkMarshal.FreeString(positionName, NativeStringEncoding.LPStr);
            SilkMarshal.FreeString(colorName, NativeStringEncoding.LPStr);
        }
    }

    private unsafe void CreateConstantBuffer()
    {
        BufferDesc constantBufferDesc = new BufferDesc
        {
            ByteWidth = (UInt32)sizeof(Matrix4x4),
            Usage = Usage.Default,
            BindFlags = (UInt32)BindFlag.ConstantBuffer,
            CPUAccessFlags = 0,
            MiscFlags = 0,
            StructureByteStride = 0
        };
        SilkMarshal.ThrowHResult(_device.CreateBuffer(&constantBufferDesc, (SubresourceData*)0, _constantBuffer.GetAddressOf()));
    }

    private unsafe void UploadVertices(SceneVertex[] vertices, ref ComPtr<ID3D11Buffer> buffer, ref UInt32 capacityBytes)
    {
        UInt32 requiredBytes = (UInt32)(vertices.Length * sizeof(SceneVertex));
        if (requiredBytes == 0)
        {
            return;
        }

        EnsureVertexBuffer(ref buffer, ref capacityBytes, requiredBytes);
        fixed (SceneVertex* vertexPointer = vertices)
        {
            MappedSubresource mappedSubresource;
            SilkMarshal.ThrowHResult(_context.Map(buffer, 0, Map.WriteDiscard, 0, &mappedSubresource));
            System.Buffer.MemoryCopy(vertexPointer, mappedSubresource.PData, capacityBytes, requiredBytes);
            _context.Unmap(buffer, 0);
        }
    }

    private unsafe void EnsureVertexBuffer(ref ComPtr<ID3D11Buffer> buffer, ref UInt32 capacityBytes, UInt32 requiredBytes)
    {
        if (buffer.Handle != null && capacityBytes >= requiredBytes)
        {
            return;
        }

        buffer.Dispose();
        UInt32 paddedCapacity = Math.Max(requiredBytes, 4096u);
        while (paddedCapacity < requiredBytes)
        {
            paddedCapacity *= 2;
        }

        BufferDesc bufferDesc = new BufferDesc
        {
            ByteWidth = paddedCapacity,
            Usage = Usage.Dynamic,
            BindFlags = (UInt32)BindFlag.VertexBuffer,
            CPUAccessFlags = (UInt32)CpuAccessFlag.Write,
            MiscFlags = 0,
            StructureByteStride = (UInt32)sizeof(SceneVertex)
        };
        SilkMarshal.ThrowHResult(_device.CreateBuffer(&bufferDesc, (SubresourceData*)0, buffer.GetAddressOf()));
        capacityBytes = paddedCapacity;
    }

    private static Boolean SupportsD3D11SharedHandle(ICompositionGpuInterop interop)
    {
        for (Int32 index = 0; index < interop.SupportedImageHandleTypes.Count; index++)
        {
            String value = interop.SupportedImageHandleTypes[index];
            if (String.Equals(value, KnownPlatformGraphicsExternalImageHandleTypes.D3D11TextureGlobalSharedHandle, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private unsafe void Resize(PixelSize size)
    {
        _lastSize = size;
        _depthView.Dispose();
        _depthBuffer.Dispose();
        ComPtr<ID3D11Texture2D> depthBuffer = default;
        Texture2DDesc textureDesc = new Texture2DDesc
        {
            Format = Format.FormatD32Float,
            ArraySize = 1,
            MipLevels = 1,
            Width = (UInt32)size.Width,
            Height = (UInt32)size.Height,
            SampleDesc = new SampleDesc(1, 0),
            Usage = Usage.Default,
            BindFlags = (UInt32)BindFlag.DepthStencil,
            CPUAccessFlags = 0,
            MiscFlags = 0
        };
        SilkMarshal.ThrowHResult(_device.CreateTexture2D(&textureDesc, (SubresourceData*)0, depthBuffer.GetAddressOf()));
        _depthBuffer = depthBuffer;
        SilkMarshal.ThrowHResult(_device.CreateDepthStencilView(_depthBuffer, null, ref _depthView));
        Viewport viewport = new Viewport(0, 0, size.Width, size.Height, 0.0f, 1.0f);
        _context.RSSetViewports(1, &viewport);
    }

    private static unsafe ComPtr<ID3D10Blob> CompileShader(String fileName, String entryPoint, String profile)
    {
        ComPtr<ID3D10Blob> blob = default;
        SilkMarshal.ThrowHResult(Compiler.CompileFromFile(fileName, null, null, entryPoint, profile, 0, 0, blob.GetAddressOf(), null));
        return blob;
    }
}
