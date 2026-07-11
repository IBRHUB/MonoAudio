#include "NativeExports.h"
#include <Windows.h>
#include <shellapi.h>
#include <strsafe.h>
#include <memory>
#include <mutex>
#include <new>
#include <string>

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
        tooltip_ = tooltip ? tooltip : L"Mono Audio";
        return AddIcon();
    }

    HRESULT Update(const wchar_t* tooltip, bool active) noexcept {
        active_ = active;
        tooltip_ = tooltip ? tooltip : L"Mono Audio";
        NOTIFYICONDATAW data = Data(NIF_TIP);
        StringCchCopyW(data.szTip, ARRAYSIZE(data.szTip), tooltip_.c_str());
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

    HRESULT AddIcon() noexcept {
        auto data = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        data.uCallbackMessage = kTrayMessage;
        data.hIcon = LoadIconW(nullptr, IDI_APPLICATION);
        StringCchCopyW(data.szTip, ARRAYSIZE(data.szTip), tooltip_.c_str());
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
        AppendMenuW(menu, MF_STRING | (active_ ? 0 : MF_GRAYED),
                    MonoAudioTray_CenterBalance, L"Center balance");
        AppendMenuW(menu, MF_STRING, MonoAudioTray_Settings, L"Settings");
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
            self->AddIcon();
            return 0;
        }
        if (message == kTrayMessage) {
            const UINT event = LOWORD(lParam);
            // NOTIFYICON_VERSION_4 reports one semantic activation notification.
            // Handling the legacy mouse-up message too can toggle the flyout twice.
            if (event == NIN_SELECT || event == NIN_KEYSELECT)
                self->Notify(MonoAudioTray_Open);
            else if (event == WM_CONTEXTMENU)
                self->ShowMenu();
            return 0;
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    HWND window_{};
    MonoAudioTrayCommandCallback callback_{};
    void* context_{};
    UINT taskbarCreated_{};
    bool active_{};
    std::wstring tooltip_{L"Mono Audio"};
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

HRESULT __stdcall MonoAudio_UpdateTrayIcon(const wchar_t* tooltip, std::uint32_t active) noexcept {
    std::scoped_lock lock(trayMutex);
    return trayIcon ? trayIcon->Update(tooltip, active != 0)
                    : CO_E_NOTINITIALIZED;
}

void __stdcall MonoAudio_DestroyTrayIcon() noexcept {
    std::scoped_lock lock(trayMutex);
    trayIcon.reset();
}
