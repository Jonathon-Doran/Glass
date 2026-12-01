#pragma once
#include <windows.h>
#include <string>
#include "D3DRenderer.h"

// Owns a Win32 display window and its D3D11 renderer for a single session's video feed.
class VideoWindow
{
public:
    VideoWindow();
    ~VideoWindow();

    bool Create(HINSTANCE instance, const std::string& title, int x, int y, int width, int height);
    void Destroy();

    HWND            GetHwnd() const;
    bool            IsValid() const;
    D3DRenderer& GetRenderer();
    void            Render();

private:
    HWND        _hwnd;
    HINSTANCE   _instance;
    D3DRenderer _renderer;
    bool        _ctrlDown = false;
    HWND        _labelHwnd = nullptr;
    HFONT       _labelFont = nullptr;
    std::string _labelText;
    static const char* LabelClassName;

    static const char* ClassName;

    bool CreateLabelWindow();
    void ShowLabel(const std::string& text, const RECT& slotRect);
    void HideLabel();
    void UpdateLabel();

    static LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam);
    void HandleRawInput(LPARAM lParam);
    static LRESULT CALLBACK LabelWndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam);
};