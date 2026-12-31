// WinArk's XAML diagnostics extension. Only observes taskbar frames; no CLR is
// hosted in Explorer. All XAML access stays on the frame's owning UI thread.
#include <windows.h>
#undef GetCurrentTime
#include <ocidl.h>
#include <dwmapi.h>
#pragma comment(lib, "dwmapi.lib")
#include <xamlom.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Composition.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Hosting.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Shapes.h>
#include <memory>
#include <string_view>
#include <algorithm>
#include <cmath>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Foundation.Numerics.h>
#include "Dock.h"

using namespace winrt;
using namespace winrt::Windows::UI::Xaml;
using namespace winrt::Windows::UI::Xaml::Media;
using namespace winrt::Windows::UI::Xaml::Shapes;

namespace {
constexpr GUID extensionId{0xd0aecc4c,0xdb1e,0x4588,{0x99,0x2b,0x63,0xca,0x6e,0x89,0x8f,0x13}};
constexpr wchar_t channel[] = L"WinArk.TaskbarFrame.6";
constexpr wchar_t setting[] = L"WinArk.TaskbarStyle.6";
constexpr UINT update = WM_APP + 0x352;
extern "C" IMAGE_DOS_HEADER __ImageBase;
auto module() { return reinterpret_cast<HINSTANCE>(&__ImageBase); }

// The taskbar template is private to the shell. Refuse to edit unrelated
// rectangles (e.g. the flyouts and application buttons in the same process).
struct Parts {
    Shape fill{nullptr}, line{nullptr};
    void find(DependencyObject const& root, int depth = 0) {
        if (!root || depth > 12 || (fill && line)) return;
        if (auto element = root.try_as<FrameworkElement>()) {
            auto name = element.Name();
            if (name == L"BackgroundFill") fill = element.try_as<Shape>();
            if (name == L"BackgroundStroke") line = element.try_as<Shape>();
            if (name == L"TaskbarFrameRepeater") return;
        }
        auto count = VisualTreeHelper::GetChildrenCount(root);
        for (int i = 0; i < count && !(fill && line); ++i)
            find(VisualTreeHelper::GetChild(root, i), depth + 1);
    }
};

// Keep a live host backdrop beneath a separate tint. Unlike an XAML
// AcrylicBrush, neither visual selects a fallback colour on deactivation.
struct GlassLayer {
    using Preview = Hosting::ElementCompositionPreview;
    using Sprite = winrt::Windows::UI::Composition::SpriteVisual;
    winrt::Windows::UI::Composition::ContainerVisual surface{nullptr};
    dock::Islands islands;
    Sprite backdrop{nullptr}, tint{nullptr};
    winrt::Windows::UI::Composition::CompositionColorBrush color{nullptr};

    // Shell windows and their XAML frames share the taskbar UI thread.
    // Ask DWM for live host sampling, then let Explorer refresh its window
    // composition policy so the area outside our material remains clear.
    static void hostSampling(bool enable) noexcept {
        EnumThreadWindows(GetCurrentThreadId(), [](HWND window, LPARAM value) -> BOOL {
            wchar_t name[64]{};
            if (GetClassNameW(window, name, ARRAYSIZE(name)) &&
                (wcscmp(name, L"Shell_TrayWnd") == 0 || wcscmp(name, L"Shell_SecondaryTrayWnd") == 0)) {
                BOOL enabled = value != 0;
                if (SUCCEEDED(DwmSetWindowAttribute(window, DWMWA_USE_HOSTBACKDROPBRUSH,
                                                    &enabled, sizeof(enabled))))
                    PostMessageW(window, WM_DWMCOMPOSITIONCHANGED, 0, 0);
            }
            return TRUE;
        }, enable);
    }

    bool attached(Shape const& shape) const {
        return surface && Preview::GetElementChildVisual(shape) == surface;
    }

    void remove(Shape const& shape) noexcept {
        try {
            if (shape && attached(shape))
                Preview::SetElementChildVisual(shape, nullptr);
        } catch (...) {}
        if (backdrop) hostSampling(false);
        islands = {};
        surface = nullptr;
        tint = nullptr;
        color = nullptr;
        backdrop = nullptr;
    }

    bool show(FrameworkElement const& frame, Shape const& shape, bool dark, float transparency, bool dockMode, dock::Dimensions dims) {
        if (!attached(shape)) {
            // Never remove content inserted by another shell component.
            if (Preview::GetElementChildVisual(shape)) return false;
            auto compositor = Preview::GetElementVisual(shape).Compositor();
            surface = compositor.CreateContainerVisual();
            surface.RelativeSizeAdjustment({1,1});
            backdrop = compositor.CreateSpriteVisual();
            hostSampling(true);
            backdrop.RelativeSizeAdjustment({1.f, 1.f});
            backdrop.Brush(compositor.CreateHostBackdropBrush());
            tint = compositor.CreateSpriteVisual();
            tint.RelativeSizeAdjustment({1.f, 1.f});
            color = compositor.CreateColorBrush();
            tint.Brush(color);
            backdrop.Children().InsertAtTop(tint);
            surface.Children().InsertAtTop(backdrop);
            Preview::SetElementChildVisual(shape, surface);
        }

        color.Color(dark ? winrt::Windows::UI::Color{255,24,28,36}
                         : winrt::Windows::UI::Color{255,242,246,252});
        if (dockMode) {
            backdrop.Opacity(0.f);
            return islands.update(frame,shape,surface,color,dark,transparency,dims);
        }
        islands.hide();
        float strength = 1.f - transparency;
        // Keep blur visible through the middle of the slider. Fade the
        // underlying material too so the clear endpoint has no residual blur.
        tint.Opacity(strength * strength);
        backdrop.Opacity(1.f - transparency * transparency);
        return attached(shape);
    }
};

struct Frame {
    weak_ref<FrameworkElement> root;
    weak_ref<Shape> background, stroke;
    Brush original{nullptr}, replacement{nullptr};
    GlassLayer glass;
    bool previousDark = false;
    double strokeOpacity = 1;
    HWND owner{};
    int last = 0;

    explicit Frame(FrameworkElement const& element) : root(element) {}

    // Never replace a new brush installed by the shell since the last update.
    void reset() noexcept {
        try {
            auto shape = background.get();
            glass.remove(shape);
            if (shape && replacement && shape.Fill() == replacement)
                shape.Fill(original);
        } catch (...) {}
        try {
            if (auto line = stroke.get(); line && line.Opacity() == 0)
                line.Opacity(strokeOpacity);
        } catch (...) {}
        background = {};
        stroke = {};

        original = nullptr;
        replacement = nullptr;
        last = 0;
    }

    // 1 = clear, 100..200 = acrylic, 300..400 = rounded Dock.
    LRESULT apply(HWND window, HWND client) {
        const auto value = reinterpret_cast<UINT_PTR>(GetPropW(client, setting));
        const int code = static_cast<int>(value & 0x1ff);
        dock::Dimensions dims{static_cast<float>((value >> 9) & 127),
                              static_cast<float>((value >> 16) & 63)};
        if (owner && owner != client && GetPropW(owner, setting)) return -2;
        if (!code) {
            KillTimer(window, 1);
            owner = nullptr;
            reset();
            return 1;
        }
        bool dockMode = code >= 300 && code <= 400;
        if (dockMode && (dims.height < 40 || dims.height > 72 || dims.radius > dims.height / 2)) return -3;
        if (!dockMode && code != 1 && (code < 100 || code > 200)) return -3;
        auto frame = root.get();
        if (!frame) return -4;
        auto shape = background.get();
        if (!shape || !VisualTreeHelper::GetParent(shape) || shape.Fill() != replacement) {
            reset();
            Parts parts;
            parts.find(frame);
            if (!parts.fill) return -1;
            shape = parts.fill;
            background = shape;
            original = shape.Fill();
            if (parts.line) {
                stroke = parts.line;
                strokeOpacity = parts.line.Opacity();
                parts.line.Opacity(0);
            }
        }
        // If WinArk exits abnormally Windows removes its HWND properties.
        // The timer then restores the original brush even without a close message.
        if (!owner && !SetTimer(window, 1, 750, nullptr)) { reset(); return -5; }
        owner = client;
        bool clear = code == 1 || code == 200 || code == 400;
        bool dark = frame.ActualTheme() == ElementTheme::Dark;
        if (!dockMode && last == code && previousDark == dark && (clear || glass.attached(shape))) return 1;
        if (!replacement) {
            replacement = SolidColorBrush(winrt::Windows::UI::Color{0,0,0,0});
            shape.Fill(replacement);
        }
        if (clear) {
            // Removing a child visual alone may not invalidate the XAML
            // surface. Explicitly hide it so 100% clears on the same frame.
            glass.islands.hide();
            if (glass.backdrop) glass.backdrop.Opacity(0.f);
        } else if (!glass.show(frame, shape, dark, static_cast<float>(code - (dockMode ? 300 : 100)) / 100.f, dockMode, dims)) {
            reset();
            return -8;
        }
        previousDark = dark;
        if (shape.Fill() != replacement) return -6;
        last = code;
        // The controller mirrors the primary widget island in its preview.
        return dockMode && !clear && glass.islands.previous.widgets.valid() ? 2 : 1;
    }

    static LRESULT CALLBACK procedure(HWND window, UINT msg, WPARAM w, LPARAM l) noexcept {
        auto self = reinterpret_cast<Frame*>(GetWindowLongPtrW(window, GWLP_USERDATA));
        if (self) {
            if (msg == WM_NCDESTROY) {
                SetWindowLongPtrW(window, GWLP_USERDATA, 0);
                self->reset();
                delete self;
            } else if (msg == update || (msg == WM_TIMER && w == 1)) {
                try {
                    auto client = msg == update ? reinterpret_cast<HWND>(w) : self->owner;
                    if (!client) return 0;
                    return self->apply(window, client);
                } catch (...) {
                    self->reset();
                    return -7;
                }
            }
        }
        return DefWindowProcW(window, msg, w, l);
    }

    static void observe(FrameworkElement const& frame) {
        static bool const registered = [] {
            WNDCLASSW cls{};
            cls.hInstance = module();
            cls.lpfnWndProc = procedure;
            cls.lpszClassName = channel;
            return RegisterClassW(&cls) != 0;
        }();
        if (!registered) return;
        auto state = std::make_unique<Frame>(frame);
        HWND window = CreateWindowExW(0, channel, L"", 0, 0,0,0,0, HWND_MESSAGE, nullptr, module(), nullptr);
        if (!window) return;
        SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(state.release()));
        frame.Unloaded([window](auto const&, auto const&) noexcept {
            if (GetWindowThreadProcessId(window, nullptr) == GetCurrentThreadId() &&
                GetClassLongPtrW(window, GCLP_HMODULE) == reinterpret_cast<ULONG_PTR>(module()))
                DestroyWindow(window);
        });
    }
};

struct Observer : implements<Observer,IVisualTreeServiceCallback2> {
    com_ptr<IXamlDiagnostics> diagnostics;
    explicit Observer(com_ptr<IXamlDiagnostics> const& site) : diagnostics(site) {}

    HRESULT STDMETHODCALLTYPE OnElementStateChanged(InstanceHandle, VisualElementState,
                                                       LPCWSTR) noexcept override { return S_OK; }

    HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation, VisualElement info,
                                                  VisualMutationType change) noexcept override {
        if (change == Add && info.Type && std::wstring_view(info.Type) == L"Taskbar.TaskbarFrame") {
            try {
                com_ptr<::IInspectable> element;
                check_hresult(diagnostics->GetIInspectableFromHandle(info.Handle,element.put()));
                Frame::observe(element.as<FrameworkElement>());
            } catch (...) {}
        }
        return S_OK;
    }

    fire_and_forget start() {
        auto lifetime = get_strong();
        try {
            co_await resume_background();
            auto service = diagnostics.as<IVisualTreeService>();
            service->AdviseVisualTreeChange(this);
        } catch (...) {}
    }
};

struct Extension : implements<Extension,IObjectWithSite> {
    com_ptr<IXamlDiagnostics> site;
    HRESULT STDMETHODCALLTYPE SetSite(IUnknown* value) noexcept override {
        try {
            if (!value) { site = nullptr; return S_OK; }
            site = nullptr;
            check_hresult(value->QueryInterface(IID_PPV_ARGS(site.put())));
            make_self<Observer>(site)->start();
            return S_OK;
        } catch (...) { return to_hresult(); }
    }
    HRESULT STDMETHODCALLTYPE GetSite(REFIID iid, void** result) noexcept override {
        return site ? site->QueryInterface(iid,result) : E_FAIL;
    }
};

struct Factory : implements<Factory,IClassFactory> {
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID iid, void** result) noexcept override {
        if (outer) return CLASS_E_NOAGGREGATION;
        try { return make_self<Extension>()->QueryInterface(iid,result); }
        catch (...) { return to_hresult(); }
    }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL) noexcept override { return S_OK; }
};
}

STDAPI DllGetClassObject(REFCLSID id, REFIID iid, void** result) {
    if (id != extensionId) return CLASS_E_CLASSNOTAVAILABLE;
    try { return make_self<Factory>()->QueryInterface(iid,result); }
    catch (...) { return to_hresult(); }
}
// Explorer owns the observer and the window class until the shell exits.
STDAPI DllCanUnloadNow() { return S_FALSE; }
