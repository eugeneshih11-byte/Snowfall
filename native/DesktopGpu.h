#pragma once
#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <d3d11.h>
#include <wrl/client.h>
#include "SceneJobs.h"
#include "SnowMaterial.h"
#pragma comment(lib, "d3d11.lib")
#include "obj/project.h"
#include "obj/snow.h"
#include "obj/liquid.h"
#include "obj/blur.h"
#include "obj/compose.h"

namespace snowfall {
using Microsoft::WRL::ComPtr;

// Single solver thread owns both device and immediate context. No driver
// callbacks into the simulation. The only readback is the final WPF bitmap.
class DesktopGpu {
    struct Disc {
        Vec3 center;
        float radius;
        Vec3 axis;
        float shade;
        Vec3 up;
        float ball;
    };
    struct Params {
        UINT w, h;
        float scale, spacing, sun, sunX, low, alpha;
        Vec3 light;
        UINT dry;
        int dx, dy;
        float cutoff;
        UINT wet;
        UINT firstDisc, reserved[3];
    };
    static_assert(sizeof(Disc) == 48 && sizeof(Params) == 80, "Desktop.hlsl layout");
    struct Texture {
        ComPtr<ID3D11Texture2D> data;
        ComPtr<ID3D11ShaderResourceView> srv;
        ComPtr<ID3D11RenderTargetView> rtv;
        ComPtr<ID3D11UnorderedAccessView> uav;
    };
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11DeviceContext> ctx;
    ComPtr<ID3D11VertexShader> vertex;
    ComPtr<ID3D11PixelShader> powder, liquid;
    ComPtr<ID3D11ComputeShader> filter, finalPass;
    ComPtr<ID3D11RasterizerState> raster;
    ComPtr<ID3D11DepthStencilState> closer;
    ComPtr<ID3D11BlendState> accumulate;
    ComPtr<ID3D11Buffer> input, constants;
    ComPtr<ID3D11ShaderResourceView> points;
    ComPtr<ID3D11DepthStencilView> depth;
    Texture ice, water, density, scratch, output, readback;
    Params params{};
    static void check(HRESULT result) {
        if (FAILED(result)) throw result;
    }
    void allocate(Texture& t, DXGI_FORMAT format, UINT bind) {
        D3D11_TEXTURE2D_DESC desc{};
        desc.Width = params.w;
        desc.Height = params.h;
        desc.MipLevels = desc.ArraySize = desc.SampleDesc.Count = 1;
        desc.Format = format;
        desc.BindFlags = bind;
        if (!bind) {
            desc.Usage = D3D11_USAGE_STAGING;
            desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        }
        check(device->CreateTexture2D(&desc, nullptr, &t.data));
        if (bind & D3D11_BIND_SHADER_RESOURCE)
            check(device->CreateShaderResourceView(t.data.Get(), nullptr, &t.srv));
        if (bind & D3D11_BIND_RENDER_TARGET)
            check(device->CreateRenderTargetView(t.data.Get(), nullptr, &t.rtv));
        if (bind & D3D11_BIND_UNORDERED_ACCESS)
            check(device->CreateUnorderedAccessView(t.data.Get(), nullptr, &t.uav));
    }
    void dispatch(ID3D11ComputeShader* shader, Texture& src, Texture& dst, bool finish) {
        ctx->UpdateSubresource(constants.Get(), 0, nullptr, &params, 0, 0);
        ctx->CSSetShader(shader, nullptr, 0);
        ID3D11ShaderResourceView* inputs[] = {src.srv.Get(), finish ? water.srv.Get() : nullptr,
                                             finish ? density.srv.Get() : nullptr};
        ctx->CSSetShaderResources(1, 3, inputs);
        ctx->CSSetUnorderedAccessViews(finish ? 1 : 0, 1, dst.uav.GetAddressOf(), nullptr);
        ctx->Dispatch((params.w + 7) / 8, (params.h + 7) / 8, 1);
        ID3D11UnorderedAccessView* none = nullptr;
        ctx->CSSetUnorderedAccessViews(finish ? 1 : 0, 1, &none, nullptr);
        ID3D11ShaderResourceView* empty[3]{};
        ctx->CSSetShaderResources(1, 3, empty);
    }
    void smooth(Texture& layer, int passes, float radius) {
        params.cutoff = params.spacing * params.scale * radius;
        for (int i = 0; i < passes; ++i) {
            params.dx = 1 - i % 2;
            params.dy = i % 2;
            dispatch(filter.Get(), layer, scratch, false);
            swap(layer, scratch);
        }
    }
  public:
    DXGI_ADAPTER_DESC adapter{};
    DesktopGpu(UINT w, UINT h) {
        params.w = w;
        params.h = h;
        const D3D_FEATURE_LEVEL required = D3D_FEATURE_LEVEL_11_0;
        check(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
                                D3D11_CREATE_DEVICE_SINGLETHREADED, &required, 1,
                                D3D11_SDK_VERSION, &device, nullptr, &ctx));
        ComPtr<IDXGIDevice> dxgi;
        ComPtr<IDXGIAdapter> card;
        check(device.As(&dxgi));
        check(dxgi->GetAdapter(&card));
        check(card->GetDesc(&adapter));
        check(device->CreateVertexShader(shader_project, sizeof shader_project, nullptr, &vertex));
        check(device->CreatePixelShader(shader_snow, sizeof shader_snow, nullptr, &powder));
        check(device->CreatePixelShader(shader_liquid, sizeof shader_liquid, nullptr, &liquid));
        check(device->CreateComputeShader(shader_blur, sizeof shader_blur, nullptr, &filter));
        check(device->CreateComputeShader(shader_compose, sizeof shader_compose, nullptr, &finalPass));
        D3D11_RASTERIZER_DESC r{};
        r.FillMode = D3D11_FILL_SOLID;
        r.CullMode = D3D11_CULL_NONE;
        r.DepthClipEnable = TRUE;
        check(device->CreateRasterizerState(&r, &raster));
        D3D11_DEPTH_STENCIL_DESC z{};
        z.DepthEnable = TRUE;
        z.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ALL;
        z.DepthFunc = D3D11_COMPARISON_GREATER;
        check(device->CreateDepthStencilState(&z, &closer));
        D3D11_BLEND_DESC blend{};
        blend.IndependentBlendEnable = TRUE;
        for (int i = 0; i < 2; ++i) {
            auto& b = blend.RenderTarget[i];
            b.BlendEnable = TRUE;
            b.SrcBlend = b.DestBlend = b.SrcBlendAlpha = b.DestBlendAlpha = D3D11_BLEND_ONE;
            b.BlendOp = b.BlendOpAlpha = i ? D3D11_BLEND_OP_ADD : D3D11_BLEND_OP_MAX;
            b.RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL;
        }
        check(device->CreateBlendState(&blend, &accumulate));
        D3D11_BUFFER_DESC buf{};
        buf.ByteWidth = sizeof(Params);
        buf.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
        check(device->CreateBuffer(&buf, nullptr, &constants));
        buf.ByteWidth = sizeof(Disc) * (SnowMaterial::ParcelLimit + SnowMaterial::BallLimit);
        buf.BindFlags = D3D11_BIND_SHADER_RESOURCE;
        buf.MiscFlags = D3D11_RESOURCE_MISC_BUFFER_STRUCTURED;
        buf.StructureByteStride = sizeof(Disc);
        buf.Usage = D3D11_USAGE_DYNAMIC;
        buf.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
        check(device->CreateBuffer(&buf, nullptr, &input));
        D3D11_SHADER_RESOURCE_VIEW_DESC view{};
        view.ViewDimension = D3D11_SRV_DIMENSION_BUFFER;
        view.Buffer.NumElements = buf.ByteWidth / sizeof(Disc);
        check(device->CreateShaderResourceView(input.Get(), &view, &points));
        UINT surface = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        allocate(ice, DXGI_FORMAT_R32G32_FLOAT, surface | D3D11_BIND_UNORDERED_ACCESS);
        allocate(output, DXGI_FORMAT_R32_UINT, D3D11_BIND_UNORDERED_ACCESS);
        allocate(readback, DXGI_FORMAT_R32_UINT, 0);
        Texture zBuffer;
        allocate(zBuffer, DXGI_FORMAT_D32_FLOAT, D3D11_BIND_DEPTH_STENCIL);
        check(device->CreateDepthStencilView(zBuffer.data.Get(), nullptr, &depth));
        D3D11_VIEWPORT viewport{0, 0, float(w), float(h), 0, 1};
        ctx->RSSetViewports(1, &viewport);
        ctx->RSSetState(raster.Get());
        ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ctx->VSSetShader(vertex.Get(), nullptr, 0);
        ctx->VSSetConstantBuffers(0, 1, constants.GetAddressOf());
        ctx->PSSetConstantBuffers(0, 1, constants.GetAddressOf());
        ctx->CSSetConstantBuffers(0, 1, constants.GetAddressOf());
    }

    bool matches(UINT w, UINT h) const { return params.w == w && params.h == h; }
    void render(const Domain& space, const Frame& frame, const SnowMaterial& material, uint32_t* dst) {
        if (material.grains.size() + material.balls.size() >
            size_t(SnowMaterial::ParcelLimit + SnowMaterial::BallLimit)) throw E_INVALIDARG;
        const float scale = params.w / space.width;
        params.scale = scale;
        params.spacing = space.spacing;
        params.sun = frame.sun;
        params.sunX = frame.sx;
        params.alpha = frame.alpha;
        params.light = {-.39f,-.78f,.487f};
        params.low = 0;
        if (frame.sun > 0) {
            float elevation = sat(1-frame.sy/space.height);
            params.low = sq(1-elevation);
            Vec3 toward(1.85f*(frame.sx/space.width-.5f),-.12f-.82f*elevation,.45f);
            Vec3 mix = params.light*(1-frame.sun)+toward*(frame.sun/len(toward));
            params.light = mix*(1/len(mix));
        }
        D3D11_MAPPED_SUBRESOURCE map{};
        check(ctx->Map(input.Get(), 0, D3D11_MAP_WRITE_DISCARD, 0, &map));
        auto* data = static_cast<Disc*>(map.pData);
        UINT count = 0;
        auto add = [&](Vec3 p, float r, float shade, const Globe* ball) {
            data[count++] = {{p.x*scale,(p.y+(p.z-space.depth*.5f)*.025f)*scale,p.z*scale},
                             max(.7f,r*scale),ball ? ball->axis : Vec3{},shade,
                             ball ? ball->up : Vec3{},ball ? 1.f : 0.f};
        };
        for (const auto& q : material.balls) add(q.x,q.r,.95f,&q);
        for (const auto& p : material.grains)
            if (!p.water) {
                float radius = space.spacing*(p.age < .16f || norm2(p.v)>sq(98.f) ? .49f : .865f);
                float tint = float((p.id*266991u)%31)*.0011f;
                add(p.x,radius,.94f+tint-.092f*p.T-.054f*p.pack,nullptr);
            }
        UINT solids = count;
        for (const auto& p : material.grains)
            if (p.water)
                add(p.x,space.waterSpacing*(norm2(p.v)>sq(186.f) ? .56f*sqrtf(frame.dropSize) : .98f),
                    1,nullptr);
        ctx->Unmap(input.Get(),0);
        params.firstDisc = 0;
        params.wet = count != solids;
        params.dry = frame.fast && frame.sun <= 0 && !params.wet;
        UINT surface = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        if (!params.dry && !scratch.data)
            allocate(scratch, DXGI_FORMAT_R32G32_FLOAT, surface | D3D11_BIND_UNORDERED_ACCESS);
        if (params.wet && !water.data) {
            allocate(water, DXGI_FORMAT_R32G32_FLOAT, surface | D3D11_BIND_UNORDERED_ACCESS);
            allocate(density, DXGI_FORMAT_R32_FLOAT, surface);
        }
        ctx->UpdateSubresource(constants.Get(),0,nullptr,&params,0,0);
        ctx->VSSetShaderResources(0,1,points.GetAddressOf());
        ctx->PSSetShaderResources(0,1,points.GetAddressOf());
        const float clear[] = {-1e5f,0,0,0}, zero[4]{};
        ctx->ClearRenderTargetView(ice.rtv.Get(),clear);
        ctx->ClearDepthStencilView(depth.Get(),D3D11_CLEAR_DEPTH,0,0);
        ctx->OMSetRenderTargets(1,ice.rtv.GetAddressOf(),depth.Get());
        ctx->OMSetDepthStencilState(closer.Get(),0);
        ctx->OMSetBlendState(nullptr,nullptr,~0u);
        ctx->PSSetShader(powder.Get(),nullptr,0);
        if (solids) ctx->Draw(solids*6,0);
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
        if (!params.dry && solids) smooth(ice,frame.fast ? 2 : 4,1.72f);
        if (params.wet) {
            ctx->ClearRenderTargetView(water.rtv.Get(),clear);
            ctx->ClearRenderTargetView(density.rtv.Get(),zero);
            ID3D11RenderTargetView* targets[] = {water.rtv.Get(),density.rtv.Get()};
            ctx->OMSetRenderTargets(2,targets,nullptr);
            ctx->OMSetDepthStencilState(nullptr,0);
            ctx->OMSetBlendState(accumulate.Get(),nullptr,~0u);
            ctx->PSSetShader(liquid.Get(),nullptr,0);
            ctx->PSSetShaderResources(1,1,ice.srv.GetAddressOf());
            params.firstDisc = solids;
            ctx->UpdateSubresource(constants.Get(),0,nullptr,&params,0,0);
            ctx->Draw((count-solids)*6,0);
            ctx->OMSetRenderTargets(0,nullptr,nullptr);
            ID3D11ShaderResourceView* none = nullptr;
            ctx->PSSetShaderResources(1,1,&none);
            smooth(water,frame.fast ? 2 : 4,1.7f);
        }
        dispatch(finalPass.Get(),ice,output,true);
        ctx->CopyResource(readback.data.Get(),output.data.Get());
        check(ctx->Map(readback.data.Get(),0,D3D11_MAP_READ,0,&map));
        for (UINT row=0; row<params.h; ++row)
            memcpy(dst + size_t(row)*params.w, static_cast<BYTE*>(map.pData)+size_t(row)*map.RowPitch,
                   size_t(params.w)*4);
        ctx->Unmap(readback.data.Get(),0);
        check(device->GetDeviceRemovedReason());
    }
};
} // namespace snowfall
