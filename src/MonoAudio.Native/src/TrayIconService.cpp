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

    HRESULT Update(const wchar_t* tooltip, bool active, bool enabled) noexcept {
        if (active_ != active || enabled_ != enabled) SetIcon(active, enabled);
        tooltip_ = tooltip ? tooltip : L"Mono Audio";
        NOTIFYICONDATAW data = Data(NIF_TIP | NIF_ICON);
        data.hIcon = icon_;
        StringCchCopyW(data.szTip, ARRAYSIZE(data.szTip), tooltip_.c_str());
        return Shell_NotifyIconW(NIM_MODIFY, &data) ? S_OK : HRESULT_FROM_WIN32(GetLastError());
    }

    void Destroy() noexcept {
        if (!window_) return;
        auto data = Data(0);
        Shell_NotifyIconW(NIM_DELETE, &data);
        DestroyWindow(window_);
        window_ = nullptr;
        if (icon_) {
            DestroyIcon(icon_);
            icon_ = nullptr;
        }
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
        SetIcon(active_, enabled_);
        if (!icon_) return E_OUTOFMEMORY;
        auto data = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        data.uCallbackMessage = kTrayMessage;
        data.hIcon = icon_;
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
        AppendMenuW(menu, MF_STRING | (enabled_ ? 0 : MF_GRAYED),
                    MonoAudioTray_CenterBalance, L"Center balance");
        AppendMenuW(menu, MF_STRING, MonoAudioTray_ToggleProcessing,
                    enabled_ ? L"Disable audio processing" : L"Enable audio processing");
        AppendMenuW(menu, MF_STRING, MonoAudioTray_Settings, L"Settings");
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        AppendMenuW(menu, MF_STRING, MonoAudioTray_Exit, L"Exit");
        POINT point{};
        GetCursorPos(&point);
        SetForegroundWindow(window_);
        const UINT command = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTBUTTON,
                                            point.x, point.y, 0, window_, nullptr);
        DestroyMenu(menu);
        if (command >= MonoAudioTray_Open && command <= MonoAudioTray_ToggleProcessing)
            Notify(static_cast<MonoAudioTrayCommand>(command));
    }

    void SetIcon(bool active, bool enabled) noexcept {
        if (icon_) {
            DestroyIcon(icon_);
            icon_ = nullptr;
        }
        active_ = active;
        enabled_ = enabled;
        icon_ = CreateStatusIcon(active, enabled);
    }

    static HICON CreateStatusIcon(bool active, bool enabled) noexcept {
        constexpr int size = 32;
        HDC screen = GetDC(nullptr);
        if (!screen) return nullptr;
        HDC colorDc = CreateCompatibleDC(screen);
        HDC maskDc = CreateCompatibleDC(screen);
        HBITMAP color = CreateCompatibleBitmap(screen, size, size);
        HBITMAP mask = CreateBitmap(size, size, 1, 1, nullptr);
        ReleaseDC(nullptr, screen);
        if (!colorDc || !maskDc || !color || !mask) {
            if (colorDc) DeleteDC(colorDc);
            if (maskDc) DeleteDC(maskDc);
            if (color) DeleteObject(color);
            if (mask) DeleteObject(mask);
            return nullptr;
        }

        HGDIOBJ previousColor = SelectObject(colorDc, color);
        HGDIOBJ previousMask = SelectObject(maskDc, mask);
        PatBlt(colorDc, 0, 0, size, size, BLACKNESS);
        PatBlt(maskDc, 0, 0, size, size, WHITENESS);
        const wchar_t glyph[] = {static_cast<wchar_t>(enabled ? 0xE767 : 0xE74F), L'\0'};
        HFONT font = CreateFontW(-24, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
                                 DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                                 ANTIALIASED_QUALITY, DEFAULT_PITCH, L"Segoe Fluent Icons");
        if (!font) {
            SelectObject(colorDc, previousColor);
            SelectObject(maskDc, previousMask);
            DeleteObject(color);
            DeleteObject(mask);
            DeleteDC(colorDc);
            DeleteDC(maskDc);
            return nullptr;
        }

        const auto drawGlyph = [font, &glyph](HDC dc, COLORREF colorValue) noexcept {
            HGDIOBJ previousFont = SelectObject(dc, font);
            SetBkMode(dc, TRANSPARENT);
            SetTextColor(dc, colorValue);
            RECT bounds{0, 0, size, size};
            DrawTextW(dc, glyph, 1, &bounds,
                      DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX);
            SelectObject(dc, previousFont);
        };
        const COLORREF iconColor = !enabled ? RGB(86, 86, 87)
                                            : active ? RGB(1, 156, 254)
                                                     : RGB(229, 229, 229);
        drawGlyph(colorDc, iconColor);
        drawGlyph(maskDc, RGB(0, 0, 0));
        DeleteObject(font);
        SelectObject(colorDc, previousColor);
        SelectObject(maskDc, previousMask);

        ICONINFO info{};
        info.fIcon = TRUE;
        info.hbmColor = color;
        info.hbmMask = mask;
        HICON result = CreateIconIndirect(&info);
        DeleteObject(color);
        DeleteObject(mask);
        DeleteDC(colorDc);
        DeleteDC(maskDc);
        return result;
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
    bool enabled_{true};
    HICON icon_{};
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

HRESULT __stdcall MonoAudio_UpdateTrayIcon(const wchar_t* tooltip, std::uint32_t active,
                                           std::uint32_t enabled) noexcept {
    std::scoped_lock lock(trayMutex);
    if (!trayIcon) return CO_E_NOTINITIALIZED;
    return trayIcon->Update(tooltip, active != 0, enabled != 0);
}

void __stdcall MonoAudio_DestroyTrayIcon() noexcept {
    std::scoped_lock lock(trayMutex);
    trayIcon.reset();
}
