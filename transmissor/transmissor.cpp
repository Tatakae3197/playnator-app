// Captura uma tela ou janela pela placa de vídeo, com o som do programa, e manda ao vivo pela saída padrão em MP4 fragmentado.
// Nada passa pela memória do computador quando a placa é AMD ou NVIDIA: captura, cor e codificação ficam na placa.
#define NOMINMAX
#include <windows.h>
#include <d3d11_4.h>
#include <dxgi1_6.h>
#include <d3dcompiler.h>
#include <audioclient.h>
#include <audioclientactivationparams.h>
#include <mmdeviceapi.h>
#include <avrt.h>
#include <io.h>
#include <fcntl.h>
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Metadata.h>
#include <winrt/Windows.Graphics.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstdio>
#include <map>
#include <mutex>
#include <string>
#include <thread>
#include <vector>
extern "C" {
#include <libavcodec/avcodec.h>
#include <libavcodec/bsf.h>
#include <libavformat/avformat.h>
#include <libavutil/channel_layout.h>
#include <libavutil/hwcontext.h>
#include <libavutil/hwcontext_d3d11va.h>
#include <libavutil/mastering_display_metadata.h>
#include <libavutil/opt.h>
}
using winrt::com_ptr;
using winrt::check_hresult;
namespace wgc = winrt::Windows::Graphics::Capture;
namespace wdx = winrt::Windows::Graphics::DirectX;

static void diz(const char* f, ...) { va_list a; va_start(a, f); vfprintf(stderr, f, a); va_end(a); fputc('\n', stderr); fflush(stderr); }
static std::string avErro(int e) { char b[128]; av_strerror(e, b, sizeof b); return b; }
struct Falha { std::string t; };
#define OK(x) do { int r_ = (x); if (r_ < 0) throw Falha{std::string(#x) + ": " + avErro(r_)}; } while (0)

static LONGLONG Freq = [] { LARGE_INTEGER f; QueryPerformanceFrequency(&f); return f.QuadPart; }();
/// Relógio comum da imagem e do som, em unidades de 100 ns.
static int64_t agora() { LARGE_INTEGER t; QueryPerformanceCounter(&t); return (int64_t)((double)t.QuadPart * 1e7 / Freq); }

// ---------- Opções ----------
static std::map<std::string, std::string> Op;
static std::string op(const char* n, const char* p = "") { auto i = Op.find(n); return i == Op.end() ? p : i->second; }
static double num(const char* n, double p = 0) { auto s = op(n); return s.empty() ? p : atof(s.c_str()); }

// ---------- Saída ----------
static std::atomic<bool> Fim{false};
static std::atomic<int64_t> Enviados{0}, Preso{0};
static int gravar(void*, const uint8_t* b, int n) {
    auto t = agora();
    for (int f = 0; f < n;) { int k = _write(1, b + f, n - f); if (k <= 0) { Fim = true; return AVERROR_EOF; } f += k; }
    Enviados += n; Preso += agora() - t;
    return n;
}

// ---------- Cor ----------
static const char* Sombra = R"(
cbuffer C : register(b0) { float2 tam, orig; float2 tamConteudo, tamFonte; float modo, branco, pico, bits; };
Texture2D<float4> F : register(t0); SamplerState S : register(s0);
float4 VS(uint i : SV_VertexID) : SV_Position { return float4(i == 1 ? 3 : -1, i == 2 ? -3 : 1, 0, 1); }
float pq1(float x) { x = pow(saturate(x), 0.1593017578125); return pow((0.8359375 + 18.8515625 * x) / (1 + 18.6875 * x), 78.84375); }
float3 srgb(float3 c) { return c <= 0.0031308 ? 12.92 * c : 1.055 * pow(max(c, 0.0031308), 1 / 2.4) - 0.055; }
// Posição em pontos da imagem que sai. Fora do conteúdo é preto.
float3 pega(float2 p) {
    float2 q = (p - orig) / tamConteudo;
    if (any(q < 0) || any(q > 1)) return 0;
    float2 k = tamFonte / tamConteudo; int2 n = clamp((int2)ceil(k - 0.01), 1, 4);
    if (all(n == 1)) return F.SampleLevel(S, q, 0).rgb;
    float3 s = 0;
    [loop] for (int y = 0; y < n.y; y++) [loop] for (int x = 0; x < n.x; x++) s += F.SampleLevel(S, q + ((float2(x, y) + .5) / n - .5) / tamConteudo, 0).rgb;
    return s / (n.x * n.y);
}
float3 cor(float3 c) {
    if (modo < .5) return saturate(c);
    if (modo < 1.5) {
        c = float3(dot(c, float3(0.6274039, 0.3292830, 0.0433131)), dot(c, float3(0.0690973, 0.9195404, 0.0113623)), dot(c, float3(0.0163914, 0.0880133, 0.8955953)));
        c = max(c, 0) * 80 / 10000;
        return float3(pq1(c.r), pq1(c.g), pq1(c.b));
    }
    // Quem assiste não tem HDR: o que já era comum volta idêntico; só o brilho acima do branco é acomodado.
    c = max(c / branco, 0);
    float m = max(c.r, max(c.g, c.b));
    if (pico > 1.02 && m > .7) { float a = (m - .7) / .3, b = (pico - .7) / .3; float r = a * (1 + a / (b * b)) / (1 + a); r /= b * (1 + 1 / b) / (1 + b); c *= (.7 + .3 * saturate(r)) / m; }
    return srgb(saturate(c));
}
float3 yuv(float3 c) {
    float2 k = modo > .5 && modo < 1.5 ? float2(0.2627, 0.0593) : float2(0.2126, 0.0722);
    float y = k.x * c.r + (1 - k.x - k.y) * c.g + k.y * c.b;
    return float3(y, (c.b - y) / (2 * (1 - k.y)), (c.r - y) / (2 * (1 - k.x)));
}
// Em 10 bits o valor ocupa a parte alta dos 16.
float2 nivel(float2 v) { return bits > 8.5 ? floor(v * 4 + .5) * 64 / 65535 : floor(v + .5) / 255; }
float Y(float4 p : SV_Position) : SV_Target { return nivel(yuv(cor(pega(p.xy))).x * 219 + 16).x; }
float2 UV(float4 p : SV_Position) : SV_Target {
    float2 q = floor(p.xy) * 2 + float2(.5, 1);
    float3 c = (cor(pega(q - float2(.5, 0))) + cor(pega(q + float2(.5, 0)))) / 2;
    return nivel(yuv(c).yz * 224 + 128);
}
// Amostra o brilho máximo, para acomodar o HDR em telas comuns.
float P(float4 p : SV_Position) : SV_Target { float m = 0; [loop] for (int i = 0; i < 16; i++) { float3 c = F.SampleLevel(S, (floor(p.xy) + (float2(i % 4, i / 4) + .5) / 4) / float2(64, 36), 0).rgb; m = max(m, max(c.r, max(c.g, c.b))); } return m / branco; }
)";
struct Constantes { float tam[2], orig[2], conteudo[2], fonte[2]; float modo, branco, pico, bits; };

struct Placa {
    com_ptr<ID3D11Device> d; com_ptr<ID3D11DeviceContext> c; com_ptr<ID3D11Multithread> mt;
    com_ptr<ID3D11VertexShader> vs; com_ptr<ID3D11PixelShader> y, uv, p; com_ptr<ID3D11SamplerState> s; com_ptr<ID3D11Buffer> cb;
    com_ptr<ID3D11Texture2D> ty, tuv, ly, luv, tp, lp[3]; com_ptr<ID3D11RenderTargetView> ry, ruv, rp; int np = 0; float pico = 1;
    bool hdr = false; float maximo = 1000, minimo = 0.0001f, branco = 1; double hz = 60; std::wstring tela;
    std::string nome;

    static com_ptr<ID3DBlob> compila(const char* e, const char* a) {
        com_ptr<ID3DBlob> b, x; if (FAILED(D3DCompile(Sombra, strlen(Sombra), nullptr, nullptr, nullptr, e, a, D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, b.put(), x.put()))) throw Falha{x ? (char*)x->GetBufferPointer() : "sombra"};
        return b;
    }
    void abrir(HMONITOR m) {
        com_ptr<IDXGIFactory1> f; check_hresult(CreateDXGIFactory1(IID_PPV_ARGS(f.put())));
        com_ptr<IDXGIAdapter1> a, dona; com_ptr<IDXGIOutput> o;
        for (UINT i = 0; f->EnumAdapters1(i, a.put()) == S_OK; i++, a = nullptr)
            for (UINT j = 0; a->EnumOutputs(j, o.put()) == S_OK; j++, o = nullptr) {
                DXGI_OUTPUT_DESC x; o->GetDesc(&x);
                if (x.Monitor != m) continue;
                dona = a; tela = x.DeviceName;
                if (auto o6 = o.try_as<IDXGIOutput6>()) { DXGI_OUTPUT_DESC1 y; if (SUCCEEDED(o6->GetDesc1(&y))) { hdr = y.ColorSpace == DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020; maximo = y.MaxLuminance; minimo = y.MinLuminance; } }
            }
        UINT fl = D3D11_CREATE_DEVICE_BGRA_SUPPORT | D3D11_CREATE_DEVICE_VIDEO_SUPPORT;
        HRESULT h = dona ? D3D11CreateDevice(dona.get(), D3D_DRIVER_TYPE_UNKNOWN, nullptr, fl, nullptr, 0, D3D11_SDK_VERSION, d.put(), nullptr, c.put()) : E_FAIL;
        if (FAILED(h)) h = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION, d.put(), nullptr, c.put());
        if (FAILED(h)) check_hresult(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION, d.put(), nullptr, c.put()));
        if ((mt = d.try_as<ID3D11Multithread>())) mt->SetMultithreadProtected(TRUE);
        // Um jogo pesado na mesma placa não pode atrasar a captura.
        if (auto g = d.try_as<IDXGIDevice>()) { g->SetGPUThreadPriority(7); com_ptr<IDXGIAdapter> q; if (SUCCEEDED(g->GetAdapter(q.put()))) { DXGI_ADAPTER_DESC z; q->GetDesc(&z); nome = winrt::to_string(z.Description); } }
        DEVMODEW dm{}; dm.dmSize = sizeof dm; if (!tela.empty() && EnumDisplaySettingsW(tela.c_str(), ENUM_CURRENT_SETTINGS, &dm) && dm.dmDisplayFrequency > 1) hz = dm.dmDisplayFrequency;
        lerBranco();
        auto v = compila("VS", "vs_5_0"); check_hresult(d->CreateVertexShader(v->GetBufferPointer(), v->GetBufferSize(), nullptr, vs.put()));
        for (auto [n, onde] : {std::pair{"Y", &y}, std::pair{"UV", &uv}, std::pair{"P", &p}}) { auto b = compila(n, "ps_5_0"); check_hresult(d->CreatePixelShader(b->GetBufferPointer(), b->GetBufferSize(), nullptr, onde->put())); }
        D3D11_SAMPLER_DESC sd{}; sd.Filter = D3D11_FILTER_MIN_MAG_LINEAR_MIP_POINT; sd.AddressU = sd.AddressV = sd.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP; sd.MaxLOD = 0; check_hresult(d->CreateSamplerState(&sd, s.put()));
        CD3D11_BUFFER_DESC bd(sizeof(Constantes), D3D11_BIND_CONSTANT_BUFFER); check_hresult(d->CreateBuffer(&bd, nullptr, cb.put()));
    }
    /// Brilho que o Windows dá ao branco comum quando o HDR está ligado (80 nits = 1).
    void lerBranco() {
        UINT32 np = 0, nm = 0; if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, &np, &nm)) return;
        std::vector<DISPLAYCONFIG_PATH_INFO> ps(np); std::vector<DISPLAYCONFIG_MODE_INFO> ms(nm);
        if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, &np, ps.data(), &nm, ms.data(), nullptr)) return;
        for (UINT32 i = 0; i < np; i++) {
            DISPLAYCONFIG_SOURCE_DEVICE_NAME n{}; n.header = {DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME, sizeof n, ps[i].sourceInfo.adapterId, ps[i].sourceInfo.id};
            if (DisplayConfigGetDeviceInfo(&n.header) || tela != n.viewGdiDeviceName) continue;
            DISPLAYCONFIG_SDR_WHITE_LEVEL w{}; w.header = {DISPLAYCONFIG_DEVICE_INFO_GET_SDR_WHITE_LEVEL, sizeof w, ps[i].targetInfo.adapterId, ps[i].targetInfo.id};
            if (!DisplayConfigGetDeviceInfo(&w.header) && w.SDRWhiteLevel >= 1000) branco = w.SDRWhiteLevel / 1000.f;
        }
    }
    com_ptr<ID3D11Texture2D> textura(int w, int h, DXGI_FORMAT f, bool leitura) {
        CD3D11_TEXTURE2D_DESC t(f, w, h, 1, 1, leitura ? 0 : D3D11_BIND_RENDER_TARGET, leitura ? D3D11_USAGE_STAGING : D3D11_USAGE_DEFAULT, leitura ? D3D11_CPU_ACCESS_READ : 0);
        com_ptr<ID3D11Texture2D> r; check_hresult(d->CreateTexture2D(&t, nullptr, r.put())); return r;
    }
    com_ptr<ID3D11RenderTargetView> alvo(ID3D11Texture2D* t, DXGI_FORMAT f) { CD3D11_RENDER_TARGET_VIEW_DESC r(D3D11_RTV_DIMENSION_TEXTURE2D, f); com_ptr<ID3D11RenderTargetView> v; check_hresult(d->CreateRenderTargetView(t, &r, v.put())); return v; }

    void passa(ID3D11PixelShader* ps, ID3D11RenderTargetView* v, int w, int h) {
        D3D11_VIEWPORT vp{0, 0, (float)w, (float)h, 0, 1}; c->RSSetViewports(1, &vp); c->OMSetRenderTargets(1, &v, nullptr); c->PSSetShader(ps, nullptr, 0); c->Draw(3, 0);
    }
    /// Desenha o quadro capturado já na cor e no tamanho de saída.
    void converter(ID3D11Texture2D* fonte, int fw, int fh, ID3D11RenderTargetView* a, ID3D11RenderTargetView* b, int w, int h, int modo, int bits) {
        com_ptr<ID3D11ShaderResourceView> sv; check_hresult(d->CreateShaderResourceView(fonte, nullptr, sv.put()));
        D3D11_TEXTURE2D_DESC td; fonte->GetDesc(&td);
        double e = std::min({1.0, (double)w / fw, (double)h / fh}); float cw = (float)std::floor(fw * e + .5), ch = (float)std::floor(fh * e + .5);
        // A textura pode ser maior que o conteúdo logo depois de mudar de tamanho.
        float gx = (float)td.Width / fw, gy = (float)td.Height / fh;
        Constantes k{{(float)w, (float)h}, {std::floor((w - cw) / 4) * 2, std::floor((h - ch) / 4) * 2}, {cw * gx, ch * gy}, {(float)td.Width, (float)td.Height}, (float)modo, branco, pico, (float)bits};
        c->UpdateSubresource(cb.get(), 0, nullptr, &k, 0, 0);
        auto bb = cb.get(); auto ss = s.get(); auto vv = sv.get();
        c->IASetInputLayout(nullptr); c->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST); c->VSSetShader(vs.get(), nullptr, 0); c->RSSetState(nullptr);
        c->PSSetConstantBuffers(0, 1, &bb); c->PSSetSamplers(0, 1, &ss); c->PSSetShaderResources(0, 1, &vv);
        if (modo == 2) medir();
        passa(y.get(), a, w, h); passa(uv.get(), b, w / 2, h / 2);
        ID3D11RenderTargetView* z = nullptr; c->OMSetRenderTargets(1, &z, nullptr); ID3D11ShaderResourceView* q = nullptr; c->PSSetShaderResources(0, 1, &q);
    }
    void medir() {
        if (!tp) { tp = textura(64, 36, DXGI_FORMAT_R16_FLOAT, false); rp = alvo(tp.get(), DXGI_FORMAT_R16_FLOAT); for (auto& l : lp) l = textura(64, 36, DXGI_FORMAT_R16_FLOAT, true); }
        passa(p.get(), rp.get(), 64, 36); c->CopyResource(lp[np % 3].get(), tp.get()); np++;
        D3D11_MAPPED_SUBRESOURCE m;
        if (np < 3 || FAILED(c->Map(lp[np % 3].get(), 0, D3D11_MAP_READ, D3D11_MAP_FLAG_DO_NOT_WAIT, &m))) return;
        std::vector<float> v; for (int j = 0; j < 36; j++) for (int i = 0; i < 64; i++) { uint16_t x = ((uint16_t*)((char*)m.pData + j * m.RowPitch))[i]; v.push_back((x >> 10 & 31) ? std::ldexp(1.f + (x & 1023) / 1024.f, (x >> 10 & 31) - 15) : 0.f); }
        c->Unmap(lp[np % 3].get(), 0);
        std::nth_element(v.begin(), v.end() - 6, v.end()); float novo = std::clamp(*(v.end() - 6), 1.f, 12.f);
        // Sobe rápido e desce devagar, para o brilho não pulsar.
        pico += (novo - pico) * (novo > pico ? .35f : .03f);
    }
};

// ---------- Captura ----------
struct Captura {
    wgc::GraphicsCaptureItem item{nullptr}; wgc::Direct3D11CaptureFramePool banco{nullptr}; wgc::GraphicsCaptureSession sessao{nullptr};
    wdx::Direct3D11::IDirect3DDevice dev{nullptr}; HANDLE chegou = CreateEventW(nullptr, FALSE, FALSE, nullptr); std::atomic<bool> fechou{false};
    wdx::DirectXPixelFormat fmt; winrt::Windows::Graphics::SizeInt32 tam{};
    void abrir(Placa& p, HMONITOR m, HWND h) {
        auto fab = winrt::get_activation_factory<wgc::GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
        if (h) check_hresult(fab->CreateForWindow(h, winrt::guid_of<wgc::IGraphicsCaptureItem>(), winrt::put_abi(item)));
        else check_hresult(fab->CreateForMonitor(m, winrt::guid_of<wgc::IGraphicsCaptureItem>(), winrt::put_abi(item)));
        com_ptr<::IInspectable> i; check_hresult(CreateDirect3D11DeviceFromDXGIDevice(p.d.as<IDXGIDevice>().get(), i.put())); dev = i.as<wdx::Direct3D11::IDirect3DDevice>();
        fmt = p.hdr ? wdx::DirectXPixelFormat::R16G16B16A16Float : wdx::DirectXPixelFormat::B8G8R8A8UIntNormalized;
        tam = item.Size();
        banco = wgc::Direct3D11CaptureFramePool::CreateFreeThreaded(dev, fmt, 4, tam);
        sessao = banco.CreateCaptureSession(item);
        using winrt::Windows::Foundation::Metadata::ApiInformation;
        auto tem = [](const wchar_t* n) { return ApiInformation::IsPropertyPresent(L"Windows.Graphics.Capture.GraphicsCaptureSession", n); };
        try { sessao.IsCursorCaptureEnabled(op("mouse", "1") == "1"); } catch (...) {}
        try { if (tem(L"IsBorderRequired")) { auto x = wgc::GraphicsCaptureAccess::RequestAccessAsync(wgc::GraphicsCaptureAccessKind::Borderless); if (x.wait_for(std::chrono::seconds(2)) == winrt::Windows::Foundation::AsyncStatus::Completed) diz("borda: permissão %d", (int)x.GetResults()); sessao.IsBorderRequired(false); diz("borda: %d", (int)sessao.IsBorderRequired()); } } catch (winrt::hresult_error const& e) { diz("aviso borda %08x", (unsigned)e.code().value); }
        // Sem isto o Windows segura a captura em 60 quadros.
        try { if (tem(L"MinUpdateInterval")) sessao.MinUpdateInterval(std::chrono::milliseconds(1)); else diz("aviso esta versão do Windows pode limitar a captura a 60 quadros"); } catch (...) {}
        banco.FrameArrived([this](auto&&, auto&&) { SetEvent(chegou); });
        item.Closed([this](auto&&, auto&&) { fechou = true; SetEvent(chegou); });
        sessao.StartCapture();
    }
};

// ---------- MP4 ao vivo ----------
struct Mp4 {
    std::mutex m; AVFormatContext* f = nullptr; AVStream *v = nullptr, *a = nullptr; bool pronto = false; int64_t t0 = 0;
    AVPacket* guardado = nullptr; int64_t ultV = -1, ultA = -1;
    void abrir(AVCodecContext* cv, AVCodecContext* ca, AVPacket* primeiro) {
        std::lock_guard l(m);
        OK(avformat_alloc_output_context2(&f, nullptr, "mp4", nullptr));
        f->pb = avio_alloc_context((uint8_t*)av_malloc(1 << 18), 1 << 18, 1, nullptr, nullptr, gravar, nullptr);
        f->flags |= AVFMT_FLAG_CUSTOM_IO | AVFMT_FLAG_FLUSH_PACKETS; f->strict_std_compliance = -2; f->avoid_negative_ts = 0;
        v = avformat_new_stream(f, nullptr); OK(avcodec_parameters_from_context(v->codecpar, cv)); v->time_base = {1, 90000}; v->avg_frame_rate = cv->framerate;
        if (!v->codecpar->extradata_size) {
            size_t n = 0; auto b = av_packet_get_side_data(primeiro, AV_PKT_DATA_NEW_EXTRADATA, &n);
            if (b) { v->codecpar->extradata = (uint8_t*)av_mallocz(n + AV_INPUT_BUFFER_PADDING_SIZE); memcpy(v->codecpar->extradata, b, n); v->codecpar->extradata_size = (int)n; }
            else {
                // Alguns codificadores só contam o formato dentro do primeiro quadro.
                AVBSFContext* x = nullptr; OK(av_bsf_alloc(av_bsf_get_by_name("extract_extradata"), &x)); avcodec_parameters_copy(x->par_in, v->codecpar); OK(av_bsf_init(x));
                auto p = av_packet_clone(primeiro); OK(av_bsf_send_packet(x, p)); OK(av_bsf_receive_packet(x, p));
                if (auto e = av_packet_get_side_data(p, AV_PKT_DATA_NEW_EXTRADATA, &n)) { v->codecpar->extradata = (uint8_t*)av_mallocz(n + AV_INPUT_BUFFER_PADDING_SIZE); memcpy(v->codecpar->extradata, e, n); v->codecpar->extradata_size = (int)n; }
                av_packet_free(&p); av_bsf_free(&x);
            }
        }
        if (cv->codec_id == AV_CODEC_ID_HEVC) v->codecpar->codec_tag = MKTAG('h', 'v', 'c', '1');
        if (ca) { a = avformat_new_stream(f, nullptr); OK(avcodec_parameters_from_context(a->codecpar, ca)); a->time_base = {1, 48000}; }
        AVDictionary* o = nullptr; av_dict_set(&o, "movflags", "empty_moov+default_base_moof+frag_custom+skip_trailer", 0); av_dict_set(&o, "use_editlist", "0", 0);
        OK(avformat_write_header(f, &o)); av_dict_free(&o); avio_flush(f->pb); pronto = true;
    }
    /// Cada quadro sai quando o seguinte chega, com a duração exata: sem buracos, o navegador nunca para.
    void video(AVPacket* p) {
        std::lock_guard l(m);
        if (p->dts == AV_NOPTS_VALUE) p->dts = p->pts;
        if (guardado) {
            if (p->dts <= guardado->dts) p->dts = p->pts = guardado->dts + 1;
            guardado->duration = p->dts - guardado->dts; guardado->stream_index = 0;
            av_write_frame(f, guardado); av_write_frame(f, nullptr); avio_flush(f->pb); av_packet_free(&guardado);
        }
        guardado = av_packet_clone(p);
    }
    void audio(AVPacket* p) { std::lock_guard l(m); if (!pronto) return; if (p->pts <= ultA) return; ultA = p->pts; p->dts = p->pts; p->stream_index = 1; av_write_frame(f, p); }
};

// ---------- Som ----------
struct Ativacao : winrt::implements<Ativacao, IActivateAudioInterfaceCompletionHandler, IAgileObject> {
    HANDLE e = CreateEventW(nullptr, TRUE, FALSE, nullptr); com_ptr<IAudioClient> c; HRESULT r = E_FAIL;
    HRESULT STDMETHODCALLTYPE ActivateCompleted(IActivateAudioInterfaceAsyncOperation* o) noexcept override { HRESULT h = E_FAIL; com_ptr<::IUnknown> u; r = o->GetActivateResult(&h, u.put()); if (SUCCEEDED(r)) r = h; if (SUCCEEDED(r)) c = u.try_as<IAudioClient>(); SetEvent(e); return S_OK; }
};
struct Som {
    AVCodecContext* c = nullptr; AVFrame* q = nullptr; Mp4* saida; std::vector<float> fila; int64_t feitas = 0, recebidas = 0; bool alinhado = false;
    static constexpr int Taxa = 48000;
    void abrir(const std::string& nome) {
        auto k = avcodec_find_encoder_by_name(nome == "opus" ? "libopus" : nome.c_str()); if (!k) throw Falha{"som " + nome};
        c = avcodec_alloc_context3(k); c->sample_rate = Taxa; av_channel_layout_default(&c->ch_layout, 2); c->time_base = {1, Taxa}; c->flags |= AV_CODEC_FLAG_GLOBAL_HEADER; c->strict_std_compliance = -2;
        // FLAC em 24 bits: sem perda nenhuma do que o programa tocou.
        c->sample_fmt = nome == "flac" ? AV_SAMPLE_FMT_S32 : nome == "opus" ? AV_SAMPLE_FMT_FLT : AV_SAMPLE_FMT_FLTP;
        if (nome == "flac") { c->bits_per_raw_sample = 24; c->frame_size = 960; c->compression_level = 5; } else c->bit_rate = nome == "opus" ? 510000 : 320000;
        OK(avcodec_open2(c, k, nullptr));
        q = av_frame_alloc(); q->format = c->sample_fmt; q->nb_samples = c->frame_size; q->sample_rate = Taxa; av_channel_layout_copy(&q->ch_layout, &c->ch_layout); OK(av_frame_get_buffer(q, 0));
    }
    void mandar() {
        const int n = c->frame_size; size_t i = 0; auto p = av_packet_alloc();
        for (; fila.size() - i >= (size_t)n * 2; i += n * 2) {
            if (av_frame_make_writable(q) < 0) break;
            const float* x = &fila[i];
            if (c->sample_fmt == AV_SAMPLE_FMT_S32) for (int j = 0; j < n * 2; j++) ((int32_t*)q->data[0])[j] = (int32_t)std::lrint(std::clamp(x[j], -1.f, 1.f) * 8388607.0) * 256;
            else if (c->sample_fmt == AV_SAMPLE_FMT_FLT) memcpy(q->data[0], x, n * 8);
            else for (int j = 0; j < n; j++) ((float*)q->data[0])[j] = x[j * 2], ((float*)q->data[1])[j] = x[j * 2 + 1];
            q->pts = feitas; q->duration = n; feitas += n;
            if (avcodec_send_frame(c, q) < 0) break;
            while (avcodec_receive_packet(c, p) >= 0) { saida->audio(p); av_packet_unref(p); }
        }
        fila.erase(fila.begin(), fila.begin() + i); av_packet_free(&p);
    }
    /// Encosta o som no relógio da imagem. Só mexe se houver um buraco de verdade.
    void entra(const float* x, int n, int64_t quando) {
        int64_t alvo = (int64_t)((quando - saida->t0) * (Taxa / 1e7)), d = alvo - recebidas;
        if (!alinhado || d > Taxa / 25) { if (d > 0) { fila.insert(fila.end(), (size_t)std::min<int64_t>(d, Taxa * 5) * 2, 0.f); recebidas += std::min<int64_t>(d, Taxa * 5); } alinhado = true; }
        else if (d < -Taxa / 25) { int64_t corta = std::min<int64_t>(-d, n); if (x) x += corta * 2; n -= (int)corta; }
        if (n <= 0) return;
        if (x) fila.insert(fila.end(), x, x + (size_t)n * 2); else fila.insert(fila.end(), (size_t)n * 2, 0.f);
        recebidas += n; mandar();
    }
    void rodar(DWORD pid, bool so) {
        winrt::init_apartment(); DWORD ta = 0; AvSetMmThreadCharacteristicsW(L"Pro Audio", &ta);
        com_ptr<IAudioClient> cl; com_ptr<IAudioCaptureClient> cap; HANDLE ev = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        try {
            AUDIOCLIENT_ACTIVATION_PARAMS p{}; p.ActivationType = AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK; p.ProcessLoopbackParams.TargetProcessId = pid;
            p.ProcessLoopbackParams.ProcessLoopbackMode = so ? PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE : PROCESS_LOOPBACK_MODE_EXCLUDE_TARGET_PROCESS_TREE;
            PROPVARIANT v{}; v.vt = VT_BLOB; v.blob.cbSize = sizeof p; v.blob.pBlobData = (BYTE*)&p;
            auto h = winrt::make_self<Ativacao>(); com_ptr<IActivateAudioInterfaceAsyncOperation> o;
            check_hresult(ActivateAudioInterfaceAsync(VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK, __uuidof(IAudioClient), &v, h.get(), o.put()));
            WaitForSingleObject(h->e, 5000); check_hresult(h->r); cl = h->c;
            WAVEFORMATEX w{WAVE_FORMAT_IEEE_FLOAT, 2, Taxa, Taxa * 8, 8, 32, 0};
            check_hresult(cl->Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK | AUDCLNT_STREAMFLAGS_EVENTCALLBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY, 0, 0, &w, nullptr));
            check_hresult(cl->SetEventHandle(ev)); check_hresult(cl->GetService(IID_PPV_ARGS(cap.put()))); check_hresult(cl->Start()); diz("som ligado");
        } catch (winrt::hresult_error const& e) { cap = nullptr; diz("aviso o som não abriu: %08x", (unsigned)e.code().value); }
        while (!Fim) {
            WaitForSingleObject(ev, 20);
            if (cap) for (UINT32 n = 0; SUCCEEDED(cap->GetNextPacketSize(&n)) && n;) {
                BYTE* b; DWORD fl; UINT64 pos, qpc = 0; if (FAILED(cap->GetBuffer(&b, &n, &fl, &pos, &qpc))) break;
                entra(fl & AUDCLNT_BUFFERFLAGS_SILENT ? nullptr : (float*)b, (int)n, qpc && !(fl & AUDCLNT_BUFFERFLAGS_TIMESTAMP_ERROR) ? (int64_t)qpc : agora() - (int64_t)n * 10000000 / Taxa);
                cap->ReleaseBuffer(n);
            }
            // Programa calado também conta tempo: sem isso a imagem pararia esperando o som.
            int64_t ate = (int64_t)((agora() - saida->t0) * (Taxa / 1e7)) - Taxa / 12;
            if (recebidas < ate) { int n = (int)std::min<int64_t>(ate - recebidas, Taxa); fila.insert(fila.end(), (size_t)n * 2, 0.f); recebidas += n; alinhado = true; mandar(); }
        }
    }
};

// ---------- Codificadores ----------
struct Candidato { const char *familia, *nome; bool naPlaca; };
struct Codificador {
    AVCodecContext* c = nullptr; AVBufferRef *dev = nullptr, *quadros = nullptr; Candidato k{}; Placa* p; int w, h, bits, modo; AVFrame* ultimo = nullptr; int mandados = 0, saidos = 0; int64_t inteiro = 0;
    void fechar() { av_frame_free(&ultimo); avcodec_free_context(&c); av_buffer_unref(&quadros); av_buffer_unref(&dev); mandados = saidos = 0; }
    void abrir(Placa& pl, Candidato cand, int w_, int h_, double fps, int modo_, double mbps) {
        fechar(); p = &pl; k = cand; w = w_; h = h_; modo = modo_; std::string n = k.nome; bool avc = !strcmp(k.familia, "avc"), lib = n.rfind("lib", 0) == 0; bits = avc ? 8 : 10;
        auto e = avcodec_find_encoder_by_name(k.nome); if (!e) throw Falha{"não existe"};
        c = avcodec_alloc_context3(e); c->width = w; c->height = h; c->time_base = {1, 90000}; c->framerate = av_d2q(fps, 100000); c->max_b_frames = 0; c->gop_size = (int)(fps * 5);
        // Para a mesma imagem, os formatos mais antigos precisam de mais.
        mbps *= avc ? 1.3 : !strcmp(k.familia, "hevc") ? 1.2 : 1;
        c->bit_rate = (int64_t)(mbps * 1e6); c->rc_max_rate = (int64_t)(mbps * 1.2e6); c->rc_buffer_size = (int)std::min(2e9, mbps * 1e6 * .4); c->flags |= AV_CODEC_FLAG_GLOBAL_HEADER | AV_CODEC_FLAG_LOW_DELAY;
        c->color_range = AVCOL_RANGE_MPEG; bool hdr = modo == 1; c->colorspace = hdr ? AVCOL_SPC_BT2020_NCL : AVCOL_SPC_BT709; c->color_primaries = hdr ? AVCOL_PRI_BT2020 : AVCOL_PRI_BT709; c->color_trc = hdr ? AVCOL_TRC_SMPTE2084 : AVCOL_TRC_BT709;
        c->pix_fmt = bits == 10 ? (lib ? AV_PIX_FMT_YUV420P10 : AV_PIX_FMT_P010) : (lib ? AV_PIX_FMT_YUV420P : AV_PIX_FMT_NV12);
        if (k.naPlaca) {
            dev = av_hwdevice_ctx_alloc(AV_HWDEVICE_TYPE_D3D11VA); auto x = (AVD3D11VADeviceContext*)((AVHWDeviceContext*)dev->data)->hwctx; x->device = p->d.get(); x->device->AddRef(); OK(av_hwdevice_ctx_init(dev));
            quadros = av_hwframe_ctx_alloc(dev); auto q = (AVHWFramesContext*)quadros->data; q->format = AV_PIX_FMT_D3D11; q->sw_format = c->pix_fmt; q->width = w; q->height = h; q->initial_pool_size = 0;
            ((AVD3D11VAFramesContext*)q->hwctx)->BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE; OK(av_hwframe_ctx_init(quadros));
            c->pix_fmt = AV_PIX_FMT_D3D11; c->hw_frames_ctx = av_buffer_ref(quadros); c->hw_device_ctx = av_buffer_ref(dev);
        }
        AVDictionary* o = nullptr; auto por = [&](const char* a, const char* b) { av_dict_set(&o, a, b, 0); };
        double pontos = (double)w * h * fps;
        if (n.find("_amf") != std::string::npos) { por("usage", "lowlatency_high_quality"); por("quality", pontos < 4.6e8 ? "quality" : pontos < 6e8 ? "balanced" : "speed"); por("rc", "vbr_peak"); por("async_depth", "2"); por("bf", "0"); por("forced_idr", "1"); if (n[0] == 'a') por("latency", "real_time"); else if (n[0] == 'h' && !avc) por("profile", "main10"); }
        else if (n.find("_nvenc") != std::string::npos) { por("preset", pontos < 4.6e8 ? "p5" : "p3"); por("tune", "ull"); por("rc", "vbr"); por("multipass", "qres"); por("delay", "0"); por("zerolatency", "1"); por("rc-lookahead", "0"); por("spatial-aq", "1"); por("forced-idr", "1"); }
        else if (n.find("_qsv") != std::string::npos) { por("preset", "medium"); por("async_depth", "1"); por("low_delay_brc", "1"); por("forced_idr", "1"); }
        else if (n == "libsvtav1") { por("preset", "12"); por("svtav1-params", "pred-struct=1:rc=2:lookahead=0:tune=1"); c->gop_size = (int)(fps * 1.5); c->rc_max_rate = 0; c->rc_buffer_size = 0; }
        else if (n == "libx265") { por("preset", "ultrafast"); por("tune", "zerolatency"); por("forced-idr", "1"); por("x265-params", "log-level=error:repeat-headers=0"); }
        else if (n == "libx264") { por("preset", "superfast"); por("tune", "zerolatency"); por("forced-idr", "1"); }
        int r = avcodec_open2(c, e, &o); while (auto x = av_dict_iterate(o, nullptr)) { diz("aviso %s ignorou %s", k.nome, x->key); av_dict_set(&o, std::string(x->key).c_str(), nullptr, 0); } av_dict_free(&o); OK(r);
        if (!k.naPlaca) {
            auto f1 = bits == 10 ? DXGI_FORMAT_R16_UNORM : DXGI_FORMAT_R8_UNORM, f2 = bits == 10 ? DXGI_FORMAT_R16G16_UNORM : DXGI_FORMAT_R8G8_UNORM;
            p->ty = p->textura(w, h, f1, false); p->tuv = p->textura(w / 2, h / 2, f2, false); p->ly = p->textura(w, h, f1, true); p->luv = p->textura(w / 2, h / 2, f2, true); p->ry = p->alvo(p->ty.get(), f1); p->ruv = p->alvo(p->tuv.get(), f2);
        }
    }
    void metadados(AVFrame* f) {
        f->color_range = c->color_range; f->colorspace = c->colorspace; f->color_primaries = c->color_primaries; f->color_trc = c->color_trc; f->chroma_location = AVCHROMA_LOC_LEFT;
        if (modo != 1) return;
        float mx = p->maximo > 100 ? p->maximo : 1000; auto m = av_mastering_display_metadata_create_side_data(f); if (!m) return;
        const int xy[4][2] = {{35400, 14600}, {8500, 39850}, {6550, 2300}, {15635, 16450}};
        for (int i = 0; i < 3; i++) for (int j = 0; j < 2; j++) m->display_primaries[i][j] = {xy[i][j], 50000}; for (int j = 0; j < 2; j++) m->white_point[j] = {xy[3][j], 50000};
        m->has_primaries = 1; m->max_luminance = {(int)(mx * 10000), 10000}; m->min_luminance = {std::max(1, (int)(p->minimo * 10000)), 10000}; m->has_luminance = 1;
        if (auto l = av_content_light_metadata_create_side_data(f)) { l->MaxCLL = (unsigned)mx; l->MaxFALL = (unsigned)(mx / 2); }
    }
    /// fonte nula repete o último quadro.
    void quadro(ID3D11Texture2D* fonte, int fw, int fh, int64_t pts) {
        if (fonte) {
            auto f = av_frame_alloc();
            if (k.naPlaca) {
                int r = av_hwframe_get_buffer(quadros, f, 0); if (r < 0) { av_frame_free(&f); OK(r); }
                auto t = (ID3D11Texture2D*)f->data[0]; auto a = p->alvo(t, bits == 10 ? DXGI_FORMAT_R16_UNORM : DXGI_FORMAT_R8_UNORM), b = p->alvo(t, bits == 10 ? DXGI_FORMAT_R16G16_UNORM : DXGI_FORMAT_R8G8_UNORM);
                p->converter(fonte, fw, fh, a.get(), b.get(), w, h, modo, bits); p->c->Flush();
            } else {
                p->converter(fonte, fw, fh, p->ry.get(), p->ruv.get(), w, h, modo, bits); p->c->CopyResource(p->ly.get(), p->ty.get()); p->c->CopyResource(p->luv.get(), p->tuv.get());
                f->format = c->pix_fmt; f->width = w; f->height = h; OK(av_frame_get_buffer(f, 0)); int bp = bits == 10 ? 2 : 1; bool sep = c->pix_fmt == AV_PIX_FMT_YUV420P || c->pix_fmt == AV_PIX_FMT_YUV420P10; D3D11_MAPPED_SUBRESOURCE m;
                check_hresult(p->c->Map(p->ly.get(), 0, D3D11_MAP_READ, 0, &m));
                for (int y = 0; y < h; y++) { auto s = (uint8_t*)m.pData + (size_t)y * m.RowPitch; auto d = f->data[0] + (size_t)y * f->linesize[0]; if (sep && bp == 2) for (int x = 0; x < w; x++) ((uint16_t*)d)[x] = ((uint16_t*)s)[x] >> 6; else memcpy(d, s, (size_t)w * bp); }
                p->c->Unmap(p->ly.get(), 0); check_hresult(p->c->Map(p->luv.get(), 0, D3D11_MAP_READ, 0, &m));
                for (int y = 0; y < h / 2; y++) {
                    auto s = (uint8_t*)m.pData + (size_t)y * m.RowPitch;
                    if (!sep) memcpy(f->data[1] + (size_t)y * f->linesize[1], s, (size_t)w * bp);
                    else { auto u = f->data[1] + (size_t)y * f->linesize[1], v = f->data[2] + (size_t)y * f->linesize[2]; for (int x = 0; x < w / 2; x++) if (bp == 2) ((uint16_t*)u)[x] = ((uint16_t*)s)[x * 2] >> 6, ((uint16_t*)v)[x] = ((uint16_t*)s)[x * 2 + 1] >> 6; else u[x] = s[x * 2], v[x] = s[x * 2 + 1]; }
                }
                p->c->Unmap(p->luv.get(), 0);
            }
            metadados(f); av_frame_free(&ultimo); ultimo = f;
        }
        if (!ultimo) return;
        // Um quadro inteiro a cada 5 segundos de relógio. Contar quadros não serve: um filme de 24 numa tela de 120 levaria 25
        // segundos, e o navegador de quem assiste só consegue descartar o que já passou até o último quadro inteiro.
        bool chave = mandados == 0 || pts - inteiro >= 5 * 90000; if (chave) inteiro = pts;
        ultimo->pts = pts; ultimo->pict_type = chave ? AV_PICTURE_TYPE_I : AV_PICTURE_TYPE_NONE; OK(avcodec_send_frame(c, ultimo)); mandados++;
    }
};

static HMONITOR acharTela(const std::wstring& n) {
    struct X { std::wstring n; HMONITOR m; } x{n, nullptr};
    EnumDisplayMonitors(nullptr, nullptr, [](HMONITOR m, HDC, LPRECT, LPARAM l) -> BOOL { auto x = (X*)l; MONITORINFOEXW i{}; i.cbSize = sizeof i; GetMonitorInfoW(m, &i); if (x->n == i.szDevice) x->m = m; return TRUE; }, (LPARAM)&x);
    return x.m ? x.m : MonitorFromPoint({0, 0}, MONITOR_DEFAULTTOPRIMARY);
}

/// Uma linha por tela: nome|x|y|largura|altura|hz|hdr
static int consulta() {
    com_ptr<IDXGIFactory1> f; check_hresult(CreateDXGIFactory1(IID_PPV_ARGS(f.put()))); com_ptr<IDXGIAdapter1> a; com_ptr<IDXGIOutput> o;
    for (UINT i = 0; f->EnumAdapters1(i, a.put()) == S_OK; i++, a = nullptr)
        for (UINT j = 0; a->EnumOutputs(j, o.put()) == S_OK; j++, o = nullptr) {
            DXGI_OUTPUT_DESC x; o->GetDesc(&x); bool hdr = false;
            if (auto o6 = o.try_as<IDXGIOutput6>()) { DXGI_OUTPUT_DESC1 y; if (SUCCEEDED(o6->GetDesc1(&y))) hdr = y.ColorSpace == DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020; }
            DEVMODEW d{}; d.dmSize = sizeof d; EnumDisplaySettingsW(x.DeviceName, ENUM_CURRENT_SETTINGS, &d); auto& q = x.DesktopCoordinates;
            printf("%s|%ld|%ld|%ld|%ld|%lu|%d\n", winrt::to_string(x.DeviceName).c_str(), q.left, q.top, q.right - q.left, q.bottom - q.top, d.dmDisplayFrequency, hdr);
        }
    fflush(stdout); return 0;
}

/// Confere a conta das cores com valores conhecidos, sem precisar de uma tela HDR.
static int prova() {
    Placa p; p.abrir(MonitorFromPoint({0, 0}, MONITOR_DEFAULTTOPRIMARY)); const int N = 64;
    for (int modo : {1, 2}) for (auto c : {std::array{1.f, 1.f, 1.f}, {125.f, 125.f, 125.f}, {1.25f, 1.25f, 1.25f}, {2.5f, 2.5f, 2.5f}, {5.f, 5.f, 5.f}, {10.f, 10.f, 10.f}, {2.5f, 0.f, 0.f}, {0.f, 0.f, 0.f}}) {
        std::vector<float> v(N * N * 4); for (int i = 0; i < N * N; i++) { for (int k = 0; k < 3; k++) v[i * 4 + k] = c[k]; v[i * 4 + 3] = 1; }
        D3D11_SUBRESOURCE_DATA sd{v.data(), N * 16, 0}; CD3D11_TEXTURE2D_DESC t(DXGI_FORMAT_R32G32B32A32_FLOAT, N, N, 1, 1, D3D11_BIND_SHADER_RESOURCE); com_ptr<ID3D11Texture2D> f; check_hresult(p.d->CreateTexture2D(&t, &sd, f.put()));
        auto y = p.textura(N, N, DXGI_FORMAT_R16_UNORM, false), uv = p.textura(N / 2, N / 2, DXGI_FORMAT_R16G16_UNORM, false), ly = p.textura(N, N, DXGI_FORMAT_R16_UNORM, true), luv = p.textura(N / 2, N / 2, DXGI_FORMAT_R16G16_UNORM, true);
        p.branco = 2.5f; auto a = p.alvo(y.get(), DXGI_FORMAT_R16_UNORM), b = p.alvo(uv.get(), DXGI_FORMAT_R16G16_UNORM);
        p.pico = 4; p.np = 0; p.converter(f.get(), N, N, a.get(), b.get(), N, N, modo, 10); p.c->CopyResource(ly.get(), y.get()); p.c->CopyResource(luv.get(), uv.get());
        D3D11_MAPPED_SUBRESOURCE m, n; check_hresult(p.c->Map(ly.get(), 0, D3D11_MAP_READ, 0, &m)); check_hresult(p.c->Map(luv.get(), 0, D3D11_MAP_READ, 0, &n)); auto q = (uint16_t*)((char*)n.pData + 8 * n.RowPitch) + 16;
        diz("prova modo %d entra %.2f %.2f %.2f sai %d %d %d", modo, c[0], c[1], c[2], ((uint16_t*)((char*)m.pData + 16 * m.RowPitch))[16] >> 6, q[0] >> 6, q[1] >> 6); p.c->Unmap(ly.get(), 0); p.c->Unmap(luv.get(), 0);
    }
    return 0;
}

static int rodar() {
    if (op("prova") == "1") return prova();
    if (op("consulta") == "1") return consulta();
    HWND jan = (HWND)(intptr_t)_strtoi64(op("janela", "0").c_str(), nullptr, 10); if (jan && !IsWindow(jan)) { diz("fechou"); return 4; }
    HMONITOR mon = jan ? MonitorFromWindow(jan, MONITOR_DEFAULTTONEAREST) : acharTela(std::wstring(winrt::to_hstring(op("tela"))));
    Placa p; p.abrir(mon); Captura cap; cap.abrir(p, mon, jan);
    int fw = cap.tam.Width, fh = cap.tam.Height; if (fw < 16 || fh < 16) throw Falha{"janela pequena demais"};
    double fps = num("quadros", 60), mbps = num("mbps", 40); int teto = (int)num("altura");
    if (fps == 24) fps = 24000 / 1001.0; // o cinema roda a 23,976
    int modo = !p.hdr ? 0 : op("hdr", "1") == "1" ? 1 : 2;
    double e = teto > 0 && fh > teto ? (double)teto / fh : 1; int w = (int)std::lround(fw * e), h = (int)std::lround(fh * e);
    // Placas AMD só codificam AV1 em blocos inteiros; uma janela de tamanho qualquer ganha uma borda preta mínima.
    if (jan) { w = (w + 63) & ~63; h = (h + 15) & ~15; } w = std::max(128, w & ~1); h = std::max(128, h & ~1);
    std::vector<Candidato> lista; std::string quer = op("codecs", "av1,hevc,avc"); bool cpu = op("processador") == "1";
    const Candidato todos[] = {{"av1", "av1_amf", true}, {"av1", "av1_nvenc", true}, {"av1", "av1_amf", false}, {"av1", "av1_nvenc", false}, {"av1", "av1_qsv", false}, {"av1", "libsvtav1", false},
        {"hevc", "hevc_amf", true}, {"hevc", "hevc_nvenc", true}, {"hevc", "hevc_amf", false}, {"hevc", "hevc_nvenc", false}, {"hevc", "hevc_qsv", false}, {"hevc", "libx265", false},
        {"avc", "h264_amf", true}, {"avc", "h264_nvenc", true}, {"avc", "h264_amf", false}, {"avc", "h264_nvenc", false}, {"avc", "h264_qsv", false}, {"avc", "libx264", false}};
    for (size_t i = 0; i <= quer.size();) { auto v = quer.find(',', i); if (v == std::string::npos) v = quer.size(); for (auto& t : todos) if (quer.substr(i, v - i) == t.familia) { bool lib = !strncmp(t.nome, "lib", 3); if (cpu ? lib : !lib || !strcmp(t.nome, "libx264")) lista.push_back(t); } i = v + 1; }
    diz("captura %dx%d em %dx%d, tela %.0f Hz, %s, branco %.0f nits, pico %.0f nits, placa %s", fw, fh, w, h, p.hz, p.hdr ? modo == 1 ? "HDR" : "HDR para comum" : "comum", p.branco * 80, p.maximo, p.nome.c_str());

    Mp4 mp4; mp4.t0 = agora() - 1000000; Som som; som.saida = &mp4; std::thread ts;
    DWORD pid = (DWORD)num("som-de", num("som-menos", GetCurrentProcessId())); bool so = !op("som-de").empty(), comSom = op("som", "flac") != "nao"; if (comSom) som.abrir(op("som", "flac"));
    Codificador cod; size_t qual = 0; auto proximo = [&](const std::string& por) {
        if (!por.empty()) { diz("aviso %s: %s", lista[qual].nome, por.c_str()); qual++; }
        for (; qual < lista.size(); qual++) try {
            auto k = lista[qual]; int ww = w, hh = h; if (!strcmp(k.familia, "avc")) { double z = std::min({1.0, 4096.0 / w, 2304.0 / h}); ww = (int)(w * z) & ~1; hh = (int)(h * z) & ~1; }
            cod.abrir(p, k, ww, hh, fps, !strcmp(k.familia, "avc") && modo == 1 ? 2 : modo, mbps); return;
        } catch (Falha& f) { diz("aviso %s%s: %s", lista[qual].nome, lista[qual].naPlaca ? "" : " pela memória", f.t.c_str()); } catch (winrt::hresult_error const& x) { diz("aviso %s: %08x", lista[qual].nome, (unsigned)x.code().value); }
        throw Falha{"nenhum codificador funcionou"};
    }; proximo("");

    AVPacket* pk = av_packet_alloc(); int64_t ultimo = 0, devido = 0, relato = agora(), diferente = 0, bytesAntes = 0, presoAntes = 0; int novos = 0, repetidos = 0, perdidos = 0; double atrasoSoma = 0; const double passo = 1e7 / fps, folga = 5e6 / p.hz; const int64_t espera = (int64_t)std::max(400000.0, passo * 2.2);
    while (!Fim) {
        WaitForSingleObject(cap.chegou, 10);
        if (cap.fechou || (jan && !IsWindow(jan))) { diz("fechou"); return 4; }
        wgc::Direct3D11CaptureFrame q{nullptr};
        for (;;) {
            q = cap.banco.TryGetNextFrame(); if (!q) break;
            int64_t t = q.SystemRelativeTime().count(); auto cs = q.ContentSize();
            if (cs.Width != fw || cs.Height != fh) { // mudou de tamanho: recomeça no tamanho novo depois que assentar
                if (cs.Width >= 16 && cs.Height >= 16) { if (!diferente) diferente = t; cap.banco.Recreate(cap.dev, cap.fmt, 4, cs); if (t - diferente > 4000000) { diz("tamanho"); return 3; } }
            } else diferente = 0;
            // Escolhe os quadros pela hora em que a tela os mostrou, para o movimento sair no passo certo.
            if (devido && t + folga < devido) { q = nullptr; continue; }
            devido = (int64_t)std::max(devido + passo, t - passo * .5); if (t - devido > passo * 4) devido = (int64_t)(t + passo); break;
        }
        int64_t n = agora(); if (diferente && n - diferente > 5000000) { diz("tamanho"); return 3; }
        int64_t t = q ? q.SystemRelativeTime().count() : n; bool repete = !q;
        if (repete && (n - ultimo < espera || !cod.ultimo)) continue; // tela parada: poucas repetições bastam
        if (t <= ultimo) { if (q) perdidos++; continue; }
        // O tempo da transmissão começa no primeiro quadro; som e imagem contam a partir dele.
        if (!cod.mandados) mp4.t0 = t;
        try {
            if (q) {
                com_ptr<ID3D11Texture2D> tx; check_hresult(q.Surface().as<Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>()->GetInterface(IID_PPV_ARGS(tx.put()))); auto cs = q.ContentSize();
                cod.quadro(tx.get(), std::min(cs.Width, 16384), std::min(cs.Height, 16384), av_rescale(t - mp4.t0, 90000, 10000000)); novos++;
            } else { cod.quadro(nullptr, 0, 0, av_rescale(t - mp4.t0, 90000, 10000000)); repetidos++; }
            ultimo = t;
            for (;;) {
                int r = avcodec_receive_packet(cod.c, pk); if (r == AVERROR(EAGAIN)) break; OK(r);
                if (!mp4.pronto) {
                    mp4.abrir(cod.c, comSom ? som.c : nullptr, pk); diz("usando %s %s %dx%d %.3f %s", cod.k.familia, cod.k.nome, cod.w, cod.h, fps, cod.modo == 1 ? "hdr" : "sdr");
                    if (comSom) ts = std::thread([&] { try { som.rodar(pid, so); } catch (...) { diz("aviso o som parou"); } });
                }
                cod.saidos++; mp4.video(pk); atrasoSoma += (agora() - mp4.t0) / 1e4 - pk->pts / 90.0; av_packet_unref(pk);
            }
            if (!mp4.pronto && cod.mandados > 60) throw Falha{"não entrega quadros"};
        } catch (Falha& f) { if (mp4.pronto) throw; proximo(f.t); } catch (winrt::hresult_error const& x) { if (mp4.pronto) throw; char b[20]; sprintf_s(b, "%08x", (unsigned)x.code().value); proximo(b); }
        if (n - relato > 20000000) {
            double s = (n - relato) / 1e7; int64_t b = Enviados, pr = Preso;
            diz("estado quadros=%.1f repetidos=%.1f mbps=%.1f atraso=%.0f preso=%.0f pico=%.2f", novos / s, repetidos / s, (b - bytesAntes) * 8 / s / 1e6, atrasoSoma / std::max(1, novos + repetidos), (pr - presoAntes) / 1e4 / s / 10, p.pico);
            novos = repetidos = 0; atrasoSoma = 0; bytesAntes = b; presoAntes = pr; relato = n;
        }
    }
    return 0;
}

int wmain(int n, wchar_t** a) {
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); _setmode(1, _O_BINARY); SetPriorityClass(GetCurrentProcess(), HIGH_PRIORITY_CLASS); timeBeginPeriod(1);
    for (int i = 1; i + 1 < n; i += 2) Op[winrt::to_string(a[i]).substr(2)] = winrt::to_string(a[i + 1]);
    av_log_set_level(op("detalhe") == "1" ? AV_LOG_VERBOSE : AV_LOG_WARNING); int r = 1;
    try { winrt::init_apartment(); r = rodar(); }
    catch (Falha& f) { diz("erro %s", f.t.c_str()); } catch (winrt::hresult_error const& e) { diz("erro %08x %s", (unsigned)e.code().value, winrt::to_string(e.message()).c_str()); } catch (std::exception& e) { diz("erro %s", e.what()); }
    // A placa e o som se soltam com o processo; não há o que salvar.
    fflush(stderr); TerminateProcess(GetCurrentProcess(), r); return r;
}
