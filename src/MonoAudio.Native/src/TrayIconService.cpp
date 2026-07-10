#include "NativeExports.h"
#include <Windows.h>
#include <shellapi.h>
#include <strsafe.h>
#include <memory>
#include <mutex>
#include <new>

namespace {
constexpr wchar_t kWindowClass[] = L"MonoAudio.TrayWindow";
constexpr UINT kTrayMessage = WM_APP + 42;
constexpr UINT kIconId = 1;
const GUID kTrayGuid = {0xAC2A3DD9, 0x0B03, 0x479A, {0x84, 0xA4, 0xEB, 0x26, 0x48, 0xAE, 0x31, 0x3A}};

class TrayIcon final {
public:
    TrayIcon(MonoAudioTrayCommandCallback callback, void* context) noexcept
        : callback_(callback), context_(context), taskbarCreated_(RegisterWindowMessageW(L"TaskbarCreated")) {}
    ~TrayIcon() { Destroy(); }

    HRESULT Create(const wchar_t* tooltip) noexcept {
        WNDCLASSEXW windowClass{sizeof(windowClass)};
        windowClass.lpfnWndProc = WindowProcedure;
        windowClass.hInstance = GetModuleHandleW(nullptr);
        windowClass.lpszClassName = kWindowClass;
        if (RegisterClassExW(&windowClass) == 0 && GetLastError() != ERROR_CLASS_ALREADY_EXISTS)
            return HRESULT_FROM_WIN32(GetLastError());
        window_ = CreateWindowExW(0, kWindowClass, L"Mono Audio", 0, 0, 0, 0, 0,
                                  HWND_MESSAGE, nullptr, windowClass.hInstance, this);
        if (!window_) return HRESULT_FROM_WIN32(GetLastError());
        return AddIcon(tooltip);
    }

    HRESULT Update(const wchar_t* tooltip, bool monoEnabled, bool followDefault) noexcept {
        monoEnabled_ = monoEnabled;
        followDefault_ = followDefault;
        NOTIFYICONDATAW data = Data(NIF_TIP);
        StringCchCopyW(data.szTip, ARRAYSIZE(data.szTip), tooltip ? tooltip : L"Mono Audio");
        return Shell_NotifyIconW(NIM_MODIFY, &data) ? S_OK : HRESULT_FROM_WIN32(GetLastError());
    }

    void Destroy() noexcept {
        if (!window_) return;
        auto data = Data(0);
        Shell_NotifyIconW(NIM_DELETE, &data);
        DestroyWindow(window_);
        window_ = nullptr;
    }

private:
    NOTIFYICONDATAW Data(UINT flags) const noexcept {
        NOTIFYICONDATAW data{sizeof(data)};
        data.hWnd = window_;
        data.uID = kIconId;
        data.uFlags = flags | NIF_GUID;
        data.guidItem = kTrayGuid;
        return data;
    }

    HRESULT AddIcon(const wchar_t* tooltip) noexcept {
        auto data = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        data.uCallbackMessage = kTrayMessage;
        data.hIcon = LoadIconW(nullptr, IDI_APPLICATION);
        StringCchCopyW(data.szTip, ARRAYSIZE(data.szTip), tooltip ? tooltip : L"Mono Audio");
        if (!Shell_NotifyIconW(NIM_ADD, &data)) return HRESULT_FROM_WIN32(GetLastError());
        data.uVersion = NOTIFYICON_VERSION_4;
        Shell_NotifyIconW(NIM_SETVERSION, &data);
        return S_OK;
    }

    void Notify(MonoAudioTrayCommand command) const noexcept {
        if (callback_) callback_(command, context_);
    }

    void ShowMenu() noexcept {
        HMENU menu = CreatePopupMenu();
        if (!menu) return;
        AppendMenuW(menu, MF_STRING, MonoAudioTray_Open, L"Open Mono Audio");
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        AppendMenuW(menu, MF_STRING | (monoEnabled_ ? MF_CHECKED : 0),
                    MonoAudioTray_ToggleMono, monoEnabled_ ? L"Mono: On" : L"Mono: Off");
        AppendMenuW(menu, MF_STRING, MonoAudioTray_CenterBalance, L"Balance: Center");
        AppendMenuW(menu, MF_STRING | (followDefault_ ? MF_CHECKED : 0),
                    MonoAudioTray_Settings, L"Follow default output");
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        AppendMenuW(menu, MF_STRING, MonoAudioTray_Exit, L"Exit");
        POINT point{};
        GetCursorPos(&point);
        SetForegroundWindow(window_);
        const UINT command = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTBUTTON,
                                            point.x, point.y, 0, window_, nullptr);
        DestroyMenu(menu);
        if (command >= MonoAudioTray_Open && command <= MonoAudioTray_Exit)
            Notify(static_cast<MonoAudioTrayCommand>(command));
    }

    static LRESULT CALLBACK WindowProcedure(HWND window, UINT message, WPARAM wParam, LPARAM lParam) noexcept {
        TrayIcon* self = reinterpret_cast<TrayIcon*>(GetWindowLongPtrW(window, GWLP_USERDATA));
        if (message == WM_NCCREATE) {
            const auto* create = reinterpret_cast<const CREATESTRUCTW*>(lParam);
            self = static_cast<TrayIcon*>(create->lpCreateParams);
            SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
        }
        if (!self) return DefWindowProcW(window, message, wParam, lParam);
        if (message == self->taskbarCreated_) {
            self->AddIcon(L"Mono Audio");
            return 0;
        }
        if (message == kTrayMessage) {
            const UINT event = LOWORD(lParam);
            if (event == WM_LBUTTONUP || event == NIN_SELECT) self->Notify(MonoAudioTray_Open);
            else if (event == WM_RBUTTONUP || event == WM_CONTEXTMENU) self->ShowMenu();
            return 0;
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    HWND window_{};
    MonoAudioTrayCommandCallback callback_{};
    void* context_{};
    UINT taskbarCreated_{};
    bool monoEnabled_{};
    bool followDefault_{true};
};

std::mutex trayMutex;
std::unique_ptr<TrayIcon> trayIcon;
}

HRESULT __stdcall MonoAudio_CreateTrayIcon(const wchar_t* tooltip,
                                           MonoAudioTrayCommandCallback callback,
                                           void* context) noexcept {
    std::scoped_lock lock(trayMutex);
    if (trayIcon) return HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED);
    std::unique_ptr<TrayIcon> candidate(new (std::nothrow) TrayIcon(callback, context));
    if (!candidate) return E_OUTOFMEMORY;
    const HRESULT result = candidate->Create(tooltip);
    if (FAILED(result)) return result;
    trayIcon = std::move(candidate);
    return S_OK;
}

HRESULT __stdcall MonoAudio_UpdateTrayIcon(const wchar_t* tooltip, std::uint32_t monoEnabled,
                                           std::uint32_t followDefault) noexcept {
    std::scoped_lock lock(trayMutex);
    return trayIcon ? trayIcon->Update(tooltip, monoEnabled != 0, followDefault != 0)
                    : CO_E_NOTINITIALIZED;
}

void __stdcall MonoAudio_DestroyTrayIcon() noexcept {
    std::scoped_lock lock(trayMutex);
    trayIcon.reset();
}
