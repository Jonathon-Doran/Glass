#include "GlassVideo.h"
#include "VideoWindow.h"
#include "Logger.h"

const char* VideoWindow::ClassName = "GlassVideoWindow";
const char* VideoWindow::LabelClassName = "GlassVideoLabel";

extern bool g_debugNextFrame;

VideoWindow::VideoWindow()
    : _hwnd(nullptr)
    , _instance(nullptr)
{
    if (!CreateLabelWindow())
    {
        Logger::Instance().Write("VideoWindow::Create: label window not created. Slot labels are unavailable.");
    }
}

VideoWindow::~VideoWindow()
{
    Destroy();
}

// Creates and shows the video window. Registers the window class on first call.
// Returns false if registration or creation fails.
bool VideoWindow::Create(HINSTANCE instance, const std::string& title, int x, int y, int width, int height)
{
    const USHORT genericDesktopUsagePage = 0x01;
    const USHORT keyboardUsage = 0x06;

    RAWINPUTDEVICE keyboardDevice = {};

    _instance = instance;
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

    WNDCLASSEXA wc = {};
    wc.cbSize = sizeof(WNDCLASSEXA);
    wc.style = CS_HREDRAW | CS_VREDRAW;
    wc.lpfnWndProc = WndProc;
    wc.hInstance = instance;
    wc.hCursor = LoadCursor(nullptr, IDC_ARROW);
    wc.hbrBackground = (HBRUSH)GetStockObject(BLACK_BRUSH);
    wc.lpszClassName = ClassName;

    if (!RegisterClassExA(&wc))
    {
        DWORD err = GetLastError();
        if (err != ERROR_CLASS_ALREADY_EXISTS)
        {
            Logger::Instance().Write("VideoWindow: RegisterClassEx failed: %d", err);
            return false;
        }
    }

    _hwnd = CreateWindowExA(
        0,
        ClassName,
        title.c_str(),
        WS_OVERLAPPEDWINDOW,
        x, y, width, height,
        nullptr,
        nullptr,
        instance,
        this);

    if (!_hwnd)
    {
        Logger::Instance().Write("VideoWindow: CreateWindowEx failed: %d", GetLastError());
        return false;
    }

    Logger::Instance().Write("VideoWindow: created. hwnd=%p title=%s", _hwnd, title.c_str());

    keyboardDevice.usUsagePage = genericDesktopUsagePage;
    keyboardDevice.usUsage = keyboardUsage;
    keyboardDevice.dwFlags = RIDEV_INPUTSINK;
    keyboardDevice.hwndTarget = _hwnd;

    if (RegisterRawInputDevices(&keyboardDevice, 1, sizeof(RAWINPUTDEVICE)))
    {
        Logger::Instance().Write("VideoWindow::Create: registered raw keyboard input. hwnd=%p", _hwnd);
    }
    else
    {
        Logger::Instance().Write("VideoWindow::Create: RegisterRawInputDevices failed: %d. Ctrl will not be seen without focus.",
            GetLastError());
    }

    ShowWindow(_hwnd, SW_SHOW);
    UpdateWindow(_hwnd);

    RECT clientRect = {};
    GetClientRect(_hwnd, &clientRect);
    int clientWidth = clientRect.right - clientRect.left;
    int clientHeight = clientRect.bottom - clientRect.top;
    Logger::Instance().Write("VideoWindow: client area=%dx%d (window=%dx%d).",
        clientWidth, clientHeight, width, height);

    if (!_renderer.Initialize(_hwnd, clientWidth, clientHeight))
    {
        Logger::Instance().Write("VideoWindow: D3DRenderer initialization failed.");
        Destroy();
        return false;
    }

    return true;
}

// Destroys the window if it exists.
void VideoWindow::Destroy()
{
    if (_labelHwnd)
    {
        Logger::Instance().Write("VideoWindow::Destroy: destroying label window. hwnd=%p", _labelHwnd);
        DestroyWindow(_labelHwnd);
        _labelHwnd = nullptr;
    }

    if (_labelFont)
    {
        Logger::Instance().Write("VideoWindow::Destroy: deleting label font.");
        DeleteObject(_labelFont);
        _labelFont = nullptr;
    }

    if (_hwnd)
    {
        Logger::Instance().Write("VideoWindow: destroying. hwnd=%p", _hwnd);
        DestroyWindow(_hwnd);
        _hwnd = nullptr;
    }
}

// Returns the window handle.
HWND VideoWindow::GetHwnd() const
{
    return _hwnd;
}

// Returns true if the window has been successfully created.
bool VideoWindow::IsValid() const
{
    return (_hwnd != nullptr);
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// VideoWindow::CreateLabelWindow
//
// Registers the label window class, creates the label font, and creates the label window as a
// hidden popup owned by the video window.  A missing font is logged and the label then uses the
// default font.
//
// Returns:  True when the label window was created; false when class registration or window
//           creation fails.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
bool VideoWindow::CreateLabelWindow()
{
    WNDCLASSEXA wc = {};
    wc.cbSize = sizeof(WNDCLASSEXA);
    wc.lpfnWndProc = LabelWndProc;
    wc.hInstance = _instance;
    wc.hCursor = LoadCursor(nullptr, IDC_ARROW);
    wc.lpszClassName = LabelClassName;

    if (RegisterClassExA(&wc))
    {
        Logger::Instance().Write("VideoWindow::CreateLabelWindow: registered class %s.", LabelClassName);
    }
    else
    {
        DWORD err = GetLastError();
        if (err != ERROR_CLASS_ALREADY_EXISTS)
        {
            Logger::Instance().Write("VideoWindow::CreateLabelWindow: RegisterClassEx failed: %d", err);
            return false;
        }
        Logger::Instance().Write("VideoWindow::CreateLabelWindow: class %s already registered.", LabelClassName);
    }

    const int labelFontHeight = 28;
    _labelFont = CreateFontA(-labelFontHeight, 0, 0, 0, FW_BOLD, FALSE, FALSE, FALSE, DEFAULT_CHARSET,
        OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_SWISS, "Segoe UI");
    if (_labelFont)
    {
        Logger::Instance().Write("VideoWindow::CreateLabelWindow: font created. height=%d", labelFontHeight);
    }
    else
    {
        Logger::Instance().Write("VideoWindow::CreateLabelWindow: CreateFont failed: %d. Default font will be used.",
            GetLastError());
    }

    _labelHwnd = CreateWindowExA(
        WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW,
        LabelClassName,
        "",
        WS_POPUP,
        0, 0, 1, 1,
        _hwnd,
        nullptr,
        _instance,
        this);

    if (!_labelHwnd)
    {
        Logger::Instance().Write("VideoWindow::CreateLabelWindow: CreateWindowEx failed: %d", GetLastError());
        return false;
    }

    Logger::Instance().Write("VideoWindow::CreateLabelWindow: created hidden label window. hwnd=%p owner=%p",
        _labelHwnd, _hwnd);
    return true;
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// VideoWindow::ShowLabel
//
// Sets the label text, sizes the label window to fit it, places the label centered at the top of
// the given slot rectangle, and shows it without activating it.
//
// text:      The text to display
// slotRect:  The slot rectangle in video window client coordinates
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
void VideoWindow::ShowLabel(const std::string& text, const RECT& slotRect)
{
    if (!_labelHwnd)
    {
        Logger::Instance().Write("VideoWindow::ShowLabel: no label window, '%s' not shown.", text.c_str());
        return;
    }

    _labelText = text;

    SIZE textSize = {};
    HDC dc = GetDC(_labelHwnd);
    HFONT oldFont = nullptr;
    if (_labelFont)
    {
        oldFont = (HFONT)SelectObject(dc, _labelFont);
    }

    if (!GetTextExtentPoint32A(dc, text.c_str(), (int)text.size(), &textSize))
    {
        Logger::Instance().Write("VideoWindow::ShowLabel: GetTextExtentPoint32 failed: %d", GetLastError());
    }

    if (oldFont)
    {
        SelectObject(dc, oldFont);
    }
    ReleaseDC(_labelHwnd, dc);

    const int padding = 8;
    int width = textSize.cx + (2 * padding);
    int height = textSize.cy + padding;
    int slotWidth = slotRect.right - slotRect.left;

    POINT topLeft = {};
    topLeft.x = slotRect.left + ((slotWidth - width) / 2);
    topLeft.y = slotRect.top;
    ClientToScreen(_hwnd, &topLeft);

    SetWindowPos(_labelHwnd, nullptr, topLeft.x, topLeft.y, width, height,
        SWP_NOACTIVATE | SWP_SHOWWINDOW);
    InvalidateRect(_labelHwnd, nullptr, TRUE);

    Logger::Instance().Write("VideoWindow::ShowLabel: showing '%s' at screen (%d,%d) size %dx%d.",
        text.c_str(), topLeft.x, topLeft.y, width, height);
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// VideoWindow::HideLabel
//
// Hides the label window and clears its text.  Nothing is done when the label window does not
// exist or is already hidden.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
void VideoWindow::HideLabel()
{
    if (!_labelHwnd)
    {
        Logger::Instance().Write("VideoWindow::HideLabel: no label window, nothing hidden.");
        return;
    }

    if (!IsWindowVisible(_labelHwnd))
    {
        Logger::Instance().Write("VideoWindow::HideLabel: label already hidden.");
        return;
    }

    ShowWindow(_labelHwnd, SW_HIDE);
    _labelText.clear();
    Logger::Instance().Write("VideoWindow::HideLabel: label hidden.");
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// VideoWindow::UpdateLabel
//
// Shows the label for the slot under the cursor while Ctrl is held, as "<slotId>:<sessionName>",
// or "<slotId>:(none)" when no session is assigned.  Hides the label when Ctrl is not held or the
// cursor is not over a slot.  The label is redrawn only when its text changes.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
void VideoWindow::UpdateLabel()
{
    if (!_ctrlDown)
    {
        HideLabel();
        return;
    }

    POINT cursor = {};
    if (!GetCursorPos(&cursor))
    {
        Logger::Instance().Write("VideoWindow::UpdateLabel: GetCursorPos failed: %d", GetLastError());
        HideLabel();
        return;
    }
    ScreenToClient(_hwnd, &cursor);

    SlotID slotId = 0;
    std::string sessionName;
    RECT slotRect = {};
    if (!g_slotManager.FindSlotAt(cursor.x, cursor.y, slotId, sessionName, slotRect))
    {
        if (!_labelText.empty())
        {
            Logger::Instance().Write("VideoWindow::UpdateLabel: cursor (%d,%d) is not over a slot.", cursor.x, cursor.y);
        }
        HideLabel();
        return;
    }

    std::string text = std::to_string(slotId) + ":" + (sessionName.empty() ? std::string("(none)") : sessionName);
    if (text == _labelText)
    {
        return;
    }

    Logger::Instance().Write("VideoWindow::UpdateLabel: slot %u under cursor, label '%s'.", slotId, text.c_str());
    ShowLabel(text, slotRect);
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// VideoWindow::Render
//
// Renders all active slots into their viewport rectangles, then renders
// region destinations for each slot that has an active capture.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
void VideoWindow::Render()
{
    std::lock_guard<std::mutex> lock(g_slotManager.GetMutex());

    ID3D11RenderTargetView* rtv = _renderer.GetRenderTargetView();
    _renderer.GetContext()->OMSetRenderTargets(1, &rtv, nullptr);

    _renderer.GetContext()->OMSetRenderTargets(1, &rtv, nullptr);

    float clearColor[4] = { 0.0f, 0.0f, 0.0f, 1.0f };
    _renderer.GetContext()->ClearRenderTargetView(rtv, clearColor);


    const std::multimap<SlotID, std::unique_ptr<SlotInfo>>& slots = g_slotManager.GetSlots();
    const RegionMap& sources = g_slotManager.GetSources();
    const RegionMap& destinations = g_slotManager.GetDestinations();

    for (const std::pair<const SlotID, std::unique_ptr<SlotInfo>>& pair : slots)
    {
        SlotInfo* slot = pair.second.get();

        ID3D11ShaderResourceView* srv = slot->capture.GetShaderResourceView();

        if (!srv)
        {
            srv = _renderer.GetBlackSRV();
            if (!srv)
            {
                continue;
            }
        }

        // Calculate title bar crop for this slot.
        float titleBarUV = 0.0f;
        if (slot->hwnd != NULL)
        {
            RECT clientRect = {};
            if (GetClientRect(slot->hwnd, &clientRect))
            {
                POINT topLeft = { clientRect.left, clientRect.top };
                MapWindowPoints(slot->hwnd, NULL, &topLeft, 1);
                RECT windowRect = {};
                GetWindowRect(slot->hwnd, &windowRect);
                int titleBarHeight = topLeft.y - windowRect.top;
                if ((titleBarHeight > 0) && (slot->capture.GetHeight() > 0))
                {
                    titleBarUV = (float)titleBarHeight / (float)slot->capture.GetHeight();
                }
            }
        }

        // Render full slot.
        D3D11_VIEWPORT vp = {};
        vp.TopLeftX = (float)slot->x;
        vp.TopLeftY = (float)slot->y;
        vp.Width = (float)slot->width;
        vp.Height = (float)slot->height;
        vp.MinDepth = 0.0f;
        vp.MaxDepth = 1.0f;
        _renderer.GetContext()->RSSetViewports(1, &vp);
        _renderer.GetQuadRenderer().Render(_renderer.GetContext(), srv, 0.0f, titleBarUV, 1.0f, 1.0f);

        // Skip region rendering if no active capture.
        if (slot->hwnd == NULL)
        {
            continue;
        }

        ID3D11ShaderResourceView* regionSrv = slot->capture.GetShaderResourceView();
        if (regionSrv == nullptr)
        {
            continue;
        }

        int captureWidth = slot->capture.GetWidth();
        int captureHeight = slot->capture.GetHeight();

        if ((captureWidth <= 0) || (captureHeight <= 0))
        {
            continue;
        }

        for (const std::pair<const std::string, RegionDesc>& destPair : destinations)
        {
            const RegionDesc& dest = destPair.second;

            const RegionMap::const_iterator sourceIt = sources.find(dest.name);
            if (sourceIt == sources.end())
            {
                continue;
            }

            const RegionDesc& source = sourceIt->second;

            // Compute UV rect, offsetting v by title bar crop.
            float u0 = (float)source.x / (float)captureWidth;
            float v0 = titleBarUV + (float)source.y / (float)captureHeight;
            float u1 = (float)(source.x + source.width) / (float)captureWidth;
            float v1 = titleBarUV + (float)(source.y + source.height) / (float)captureHeight;

            // Clamp UVs to valid range.
            u0 = max(0.0f, min(1.0f, u0));
            v0 = max(0.0f, min(1.0f, v0));
            u1 = max(0.0f, min(1.0f, u1));
            v1 = max(0.0f, min(1.0f, v1));

            // Destination offsets and sizes are defined against a 1920x1080 slot and are scaled to this slot.
            const float referenceSlotWidth = 1472.0f;
            const float referenceSlotHeight = 828.0f;
            float scaleX = (float)slot->width / referenceSlotWidth;
            float scaleY = (float)slot->height / referenceSlotHeight;

            D3D11_VIEWPORT destVp = {};
            destVp.TopLeftX = (float)slot->x + ((float)dest.x * scaleX);
            destVp.TopLeftY = (float)slot->y + ((float)dest.y * scaleY);
            destVp.Width = (float)dest.width * scaleX;
            destVp.Height = (float)dest.height * scaleY;
            destVp.MinDepth = 0.0f;
            destVp.MaxDepth = 1.0f;

            if (g_debugNextFrame)
            {
                Logger::Instance().Write("VideoWindow::Render: dest=%s slot=(%d,%d %dx%d) dest=(%d,%d %dx%d) scale=(%.4f,%.4f) titleBarUV=%.4f captureSize=(%dx%d) viewport=(%.0f,%.0f %.0fx%.0f)",
                    dest.name.c_str(),
                    slot->x, slot->y, slot->width, slot->height,
                    dest.x, dest.y, dest.width, dest.height,
                    scaleX, scaleY,
                    titleBarUV,
                    captureWidth, captureHeight,
                    destVp.TopLeftX, destVp.TopLeftY, destVp.Width, destVp.Height);
            }

            _renderer.GetContext()->RSSetViewports(1, &destVp);

            _renderer.GetQuadRenderer().Render(_renderer.GetContext(), regionSrv, u0, v0, u1, v1);
        }
    }

    _renderer.Present();
    if (g_debugNextFrame)
    {
        g_debugNextFrame = false;
    }
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// VideoWindow::GetRenderer
//
// Returns a reference to the D3D11 renderer owned by this window.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
D3DRenderer& VideoWindow::GetRenderer()
{
    return _renderer;
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// VideoWindow::LabelWndProc
//
// Window procedure for the slot label window.  Paints the label text in white on black, refuses
// activation, and passes mouse input through to the window beneath it.
//
// hwnd:    The label window
// msg:     The message
// wParam:  Message parameter
// lParam:  Message parameter; for WM_CREATE, the owning VideoWindow
//
// Returns:  The message result.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
LRESULT CALLBACK VideoWindow::LabelWndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam)
{
    if (msg == WM_CREATE)
    {
        CREATESTRUCTA* cs = (CREATESTRUCTA*)lParam;
        SetWindowLongPtrA(hwnd, GWLP_USERDATA, (LONG_PTR)cs->lpCreateParams);
        Logger::Instance().Write("VideoWindow::LabelWndProc: WM_CREATE. hwnd=%p", hwnd);
        return 0;
    }

    VideoWindow* self = (VideoWindow*)GetWindowLongPtrA(hwnd, GWLP_USERDATA);

    switch (msg)
    {
    case WM_MOUSEACTIVATE:
    {
        return MA_NOACTIVATE;
    }

    case WM_NCHITTEST:
    {
        return HTTRANSPARENT;
    }

    case WM_PAINT:
    {
        PAINTSTRUCT ps;
        HDC dc = BeginPaint(hwnd, &ps);
        RECT client = {};
        GetClientRect(hwnd, &client);
        FillRect(dc, &client, (HBRUSH)GetStockObject(BLACK_BRUSH));

        if (self)
        {
            HFONT oldFont = (HFONT)SelectObject(dc, self->_labelFont);
            SetBkMode(dc, TRANSPARENT);
            SetTextColor(dc, RGB(255, 255, 255));
            DrawTextA(dc, self->_labelText.c_str(), (int)self->_labelText.size(), &client,
                DT_CENTER | DT_VCENTER | DT_SINGLELINE);
            SelectObject(dc, oldFont);
            Logger::Instance().Write("VideoWindow::LabelWndProc: painted '%s'.", self->_labelText.c_str());
        }
        else
        {
            Logger::Instance().Write("VideoWindow::LabelWndProc: WM_PAINT before window data is set, text not drawn.");
        }

        EndPaint(hwnd, &ps);
        return 0;
    }
    }

    return DefWindowProcA(hwnd, msg, wParam, lParam);
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// VideoWindow::HandleRawInput
//
// Reads one raw input event and records whether Ctrl is held.  Only changes in the Ctrl state
// are logged.  Other keys and auto-repeats of a held Ctrl are ignored.
//
// lParam:  The raw input handle delivered with WM_INPUT.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
void VideoWindow::HandleRawInput(LPARAM lParam)
{
    RAWINPUT input = {};
    UINT size = sizeof(RAWINPUT);
    UINT copied = GetRawInputData((HRAWINPUT)lParam, RID_INPUT, &input, &size, sizeof(RAWINPUTHEADER));
    if (copied == (UINT)-1)
    {
        Logger::Instance().Write("VideoWindow::HandleRawInput: GetRawInputData failed: %d", GetLastError());
        return;
    }

    if (input.header.dwType != RIM_TYPEKEYBOARD)
    {
        Logger::Instance().Write("VideoWindow::HandleRawInput: unexpected raw input type %u ignored.", input.header.dwType);
        return;
    }

    if (input.data.keyboard.VKey != VK_CONTROL)
    {
        return;
    }

    bool down = ((input.data.keyboard.Flags & RI_KEY_BREAK) == 0);
    if (down == _ctrlDown)
    {
        return;
    }

    _ctrlDown = down;
    Logger::Instance().Write("VideoWindow::HandleRawInput: Ctrl %s.", down ? "down" : "up");
    UpdateLabel();
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// VideoWindow::WndProc
//
// Window procedure.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
LRESULT CALLBACK VideoWindow::WndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam)
{
    if (msg == WM_CREATE)
    {
        CREATESTRUCTA* cs = (CREATESTRUCTA*)lParam;
        SetWindowLongPtrA(hwnd, GWLP_USERDATA, (LONG_PTR)cs->lpCreateParams);
        return 0;
    }

    VideoWindow* self = (VideoWindow*)GetWindowLongPtrA(hwnd, GWLP_USERDATA);

    switch (msg)
    {
        case WM_DESTROY:
        {
            Logger::Instance().Write("VideoWindow: WM_DESTROY. hwnd=%p", hwnd);
            if (self)
            {
                self->_hwnd = nullptr;
            }
            PostQuitMessage(0);
            return 0;
        }

        case WM_SIZE:
        {
            int width = LOWORD(lParam);
            int height = HIWORD(lParam);
            Logger::Instance().Write("VideoWindow: WM_SIZE. width=%d height=%d", width, height);
            if (self && self->_renderer.GetDevice() && (width > 0) && (height > 0))
            {
                self->_renderer.Resize(width, height);
            }
            return 0;
        }

        case WM_PAINT:
        {
            PAINTSTRUCT ps;
            BeginPaint(hwnd, &ps);
            if (self && self->_renderer.GetDevice())
            {
                self->Render();
            }
            EndPaint(hwnd, &ps);
            return 0;
        }

        case WM_ENTERSIZEMOVE:
        {
            Logger::Instance().Write("VideoWindow: WM_ENTERSIZEMOVE.");
            SetTimer(hwnd, 1, 16, nullptr);
            return 0;
        }

        case WM_EXITSIZEMOVE:
        {
            Logger::Instance().Write("VideoWindow: WM_EXITSIZEMOVE.");
            KillTimer(hwnd, 1);
            return 0;
        }

        case WM_TIMER:
        {
            if (self)
            {
                self->Render();
            }
            return 0;
        }

        case WM_INPUT:
        {
            if (self)
            {
                self->HandleRawInput(lParam);
            }
            else
            {
                Logger::Instance().Write("VideoWindow: WM_INPUT before window data is set, ignored.");
            }
            break;
        }

        case WM_MOUSEMOVE:
        {
            if (self && self->_ctrlDown)
            {
                self->UpdateLabel();
            }
            return 0;
        }

        case WM_LBUTTONDOWN:
        {
            int x = LOWORD(lParam);
            int y = HIWORD(lParam);
            HWND target = g_slotManager.HitTest(x, y);
            if (target)
            {
                Logger::Instance().Write("VideoWindow: WM_LBUTTONDOWN hit slot hwnd=%p, bringing to foreground.", target);
                SetForegroundWindow(target);
            }
            else
            {
                Logger::Instance().Write("VideoWindow:  WM_LBUTTONDOWN could not map mouse (%d,%d) to slot", x, y);
            }
            return 0;
        }
    }

    return DefWindowProcA(hwnd, msg, wParam, lParam);
}