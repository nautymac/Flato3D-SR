// Build and run via pixel_smoke.py. An invisible, non-activating window supplies
// a real WGL drawable; no SR output, input events or desktop capture is needed.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <GL/gl.h>
#include <cstdio>

static int W = 1280, H = 720;
static void rect(int x, int y, int w, int h)
{
    const auto vertex = [](int X, int Y) {
        glVertex3f(4.f * X / W - 2.f, 2.f - 4.f * Y / H, -2.f);
    };
    vertex(x,y); vertex(x+w,y); vertex(x+w,y+h); vertex(x,y+h);
}

int main(int argc, char** argv)
{
    const int s = argc == 2 && argv[1][0] >= '1' && argv[1][0] <= '3' ? argv[1][0] - '0' : 1;
    W *= s; H *= s;
    SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX);
    SetProcessDPIAware();
    auto swap = reinterpret_cast<BOOL(WINAPI*)(HDC)>(
        GetProcAddress(GetModuleHandleW(L"opengl32.dll"), "wglSwapBuffers"));
    if (!swap) return 1;
    WNDCLASSW wc{};
    wc.style = CS_OWNDC;
    wc.lpfnWndProc = DefWindowProcW;
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.lpszClassName = L"Flato3DTestHidden";
    if (!RegisterClassW(&wc)) return 2;
    HWND wnd = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, wc.lpszClassName,
        L"", WS_POPUP, 0, 0, W, H, nullptr, nullptr, wc.hInstance, nullptr);
    if (!wnd || IsWindowVisible(wnd)) return 3;
    HDC dc = GetDC(wnd);
    PIXELFORMATDESCRIPTOR p{};
    p.nSize = sizeof(p); p.nVersion = 1;
    p.dwFlags = PFD_SUPPORT_OPENGL | PFD_DRAW_TO_WINDOW | PFD_DOUBLEBUFFER;
    p.iPixelType = PFD_TYPE_RGBA; p.cColorBits = 32; p.cAlphaBits = 8;
    int pf = ChoosePixelFormat(dc, &p);
    if (!pf || !SetPixelFormat(dc, pf, &p)) return 4;
    HGLRC rc = wglCreateContext(dc);
    if (!rc || !wglMakeCurrent(dc, rc)) return 5;
    glViewport(0, 0, W, H);
    glMatrixMode(GL_PROJECTION);
    glLoadIdentity();
    glFrustum(-1, 1, -1, 1, 1, 10);
    glMatrixMode(GL_MODELVIEW);
    glDisable(GL_DITHER);
    for (int i = 0; i < 4; ++i) {
        glClearColor(0, 0, 0, 1);
        glClear(GL_COLOR_BUFFER_BIT);
        glBegin(GL_QUADS);
        // At 720p the proxy shifts this plane by +/-8 native pixels in X.
        // Its 2x2 dump therefore has the pattern translated by +/-4 per eye.
        glColor3ub(255, 255, 255);
        rect(160*s, 80*s, 1, 560*s);
        rect(224*s, 80*s, 2, 560*s);
        rect(256*s, 160*s, 144*s, 1);
        for (int step = 0; step < 64; ++step)
            rect((448 + step * 8)*s, (104 + step * 8)*s, (656 - step * 8)*s, 8*s);
        glColor3ub(37, 107, 203);
        rect(280*s, 280*s, 120*s, 160*s);
        glEnd();
        if (IsWindowVisible(wnd) || !swap(dc)) return 6;
    }
    const GLenum error = glGetError();
    if (error) std::fprintf(stderr, "GL error 0x%x\n", error);
    wglMakeCurrent(nullptr, nullptr);
    wglDeleteContext(rc);
    ReleaseDC(wnd, dc);
    DestroyWindow(wnd);
    return error ? 7 : 0;
}
