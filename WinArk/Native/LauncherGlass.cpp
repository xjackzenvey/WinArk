// The WPF window draws its own foreground. The compositor supplies only the
// rounded live backdrop below it, in physical pixels, including during resize.
#include <windows.h>
#undef GetCurrentTime
#include <dwmapi.h>
#include <DispatcherQueue.h>
#include <windows.ui.composition.interop.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.System.h>
#include <winrt/Windows.UI.Composition.h>
#include <winrt/Windows.UI.Composition.Desktop.h>
#include <memory>

namespace {
using namespace winrt;
using namespace winrt::Windows::UI::Composition;

struct Glass {
    HWND foreground{}, background{};
    winrt::Windows::System::DispatcherQueueController queue{nullptr};
    Compositor compositor{nullptr};
    Desktop::DesktopWindowTarget target{nullptr};
    SpriteVisual panel{nullptr};
    CompositionRoundedRectangleGeometry clip{nullptr};

    ~Glass() {
        try {
            if (target) { target.Root(nullptr); target.Close(); }
            if (compositor) compositor.Close();
        } catch (...) {}
        if (background) DestroyWindow(background);
        try { if (queue) queue.ShutdownQueueAsync(); } catch (...) {}
    }

    void attach(HWND hwnd) {
        foreground = hwnd;
        if (!winrt::Windows::System::DispatcherQueue::GetForCurrentThread()) {
            DispatcherQueueOptions options{sizeof(options), DQTYPE_THREAD_CURRENT, DQTAT_COM_NONE};
            check_hresult(CreateDispatcherQueueController(options,
                reinterpret_cast<PDISPATCHERQUEUECONTROLLER*>(put_abi(queue))));
        }
        // Composition visuals on a layered WPF HWND cover its client bitmap.
        // Give the live material its own non-interactive surface directly below.
        background = CreateWindowExW(WS_EX_NOREDIRECTIONBITMAP | WS_EX_TOOLWINDOW |
            WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOPMOST, L"Static", L"WinArk Launcher Glass",
            WS_POPUP | WS_DISABLED, 0, 0, 0, 0, nullptr, nullptr, GetModuleHandleW(nullptr), nullptr);
        if (!background) throw_last_error();
        BOOL enable = TRUE;
        check_hresult(DwmSetWindowAttribute(background, DWMWA_USE_HOSTBACKDROPBRUSH, &enable, sizeof(enable)));
        compositor = Compositor();
        auto interop = compositor.as<ABI::Windows::UI::Composition::Desktop::ICompositorDesktopInterop>();
        check_hresult(interop->CreateDesktopWindowTarget(background, TRUE,
            reinterpret_cast<ABI::Windows::UI::Composition::Desktop::IDesktopWindowTarget**>(put_abi(target))));
        panel = compositor.CreateSpriteVisual();
        clip = compositor.CreateRoundedRectangleGeometry();
        panel.Clip(compositor.CreateGeometricClip(clip));
        panel.Brush(compositor.CreateHostBackdropBrush());
        target.Root(panel);
    }
};
}

extern "C" __declspec(dllexport) HRESULT AttachGlass(HWND hwnd, Glass** result) noexcept {
    try {
        auto glass = std::make_unique<Glass>();
        glass->attach(hwnd);
        *result = glass.release();
        return S_OK;
    } catch (...) { return winrt::to_hresult(); }
}

extern "C" __declspec(dllexport) HRESULT PlaceGlass(Glass* glass, float x, float y, float w, float h, float radius) noexcept {
    try {
        if (w <= 0 || h <= 0) {
            ShowWindow(glass->background, SW_HIDE);
            return S_OK;
        }
        RECT bounds{};
        if (!GetWindowRect(glass->foreground, &bounds)) throw_last_error();
        glass->panel.Size({w,h});
        glass->clip.Size({w,h});
        glass->clip.CornerRadius({radius,radius});
        if (!SetWindowPos(glass->background, glass->foreground,
            bounds.left + static_cast<int>(x), bounds.top + static_cast<int>(y),
            static_cast<int>(w), static_cast<int>(h), SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER))
            throw_last_error();
        return S_OK;
    } catch (...) { return winrt::to_hresult(); }
}

extern "C" __declspec(dllexport) void DetachGlass(Glass* glass) noexcept {
    delete glass;
}
