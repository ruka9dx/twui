/* twui launcher (Windows, GUI app, web mode only)
 *
 * - no console window in normal operation
 * - resolves pythonw/python via SearchPath and runs the
 *   checks hidden, with NUL std handles so console
 *   interpreters behave (an invalid stdout makes some
 *   Python shims exit nonzero)
 * - only when setup is needed does it open a console
 *   and run pip install visibly
 * - builds a dedicated runner exe (twui-app.exe: a copy
 *   of the venv launcher with our icon embedded) so the
 *   running process shows as twui, not as Python
 * - launches the app and exits at once, so the taskbar
 *   shows only the app window
 * - NOTE: swprintf format strings must use %ls for wide
 *   strings (MinGW's %s means a narrow string there)
 */
#include <windows.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

static wchar_t PYRUN[1024];  /* windowless python path */
static wchar_t PYARG[64];    /* e.g. " -3" for py launchers */
static wchar_t PYCON[1024];  /* console python path */
static wchar_t APPDIR[MAX_PATH];

/* Append a line to twui-launcher.log in the app folder
 * (narrow strings; diagnostics for silent failures). */
static void log_line(const char *fmt, ...) {
    wchar_t path[MAX_PATH];
    FILE *f;
    va_list ap;
    if (!APPDIR[0]) return;
    swprintf(path, MAX_PATH, L"%ls\\twui-launcher.log",
             APPDIR);
    f = _wfopen(path, L"a");
    if (!f) return;
    va_start(ap, fmt);
    vfprintf(f, fmt, ap);
    va_end(ap);
    fputc('\n', f);
    fclose(f);
}

/* Run hidden (CREATE_NO_WINDOW) with valid NUL std
 * handles. Returns the exit code, or -1 on start failure. */
static int run_hidden(const wchar_t *cmdline, int wait) {
    STARTUPINFOW si;
    PROCESS_INFORMATION pi;
    SECURITY_ATTRIBUTES sa;
    HANDLE nul;
    wchar_t buf[8192];
    DWORD code = (DWORD)-1;

    memset(&si, 0, sizeof si);
    si.cb = sizeof si;
    memset(&sa, 0, sizeof sa);
    sa.nLength = sizeof sa;
    sa.bInheritHandle = TRUE;
    nul = CreateFileW(L"NUL", GENERIC_READ | GENERIC_WRITE,
                      FILE_SHARE_READ | FILE_SHARE_WRITE, &sa,
                      OPEN_EXISTING, 0, NULL);
    if (nul != INVALID_HANDLE_VALUE) {
        si.dwFlags = STARTF_USESTDHANDLES;
        si.hStdInput = nul;
        si.hStdOutput = nul;
        si.hStdError = nul;
    }
    wcsncpy(buf, cmdline, 8191);
    buf[8191] = L'\0';
    if (!CreateProcessW(NULL, buf, NULL, NULL, TRUE,
                        CREATE_NO_WINDOW, NULL, NULL, &si,
                        &pi)) {
        if (nul != INVALID_HANDLE_VALUE) CloseHandle(nul);
        return -1;
    }
    if (wait) {
        WaitForSingleObject(pi.hProcess, INFINITE);
        GetExitCodeProcess(pi.hProcess, &code);
    } else {
        code = 0;
    }
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    if (nul != INVALID_HANDLE_VALUE) CloseHandle(nul);
    return (int)code;
}

/* Run attached to our (allocated) console, waiting. */
static int run_console(const wchar_t *cmdline) {
    STARTUPINFOW si;
    PROCESS_INFORMATION pi;
    wchar_t buf[8192];
    DWORD code = 1;
    memset(&si, 0, sizeof si);
    si.cb = sizeof si;
    wcsncpy(buf, cmdline, 8191);
    buf[8191] = L'\0';
    if (!CreateProcessW(NULL, buf, NULL, NULL, FALSE, 0, NULL,
                        NULL, &si, &pi)) {
        return -1;
    }
    WaitForSingleObject(pi.hProcess, INFINITE);
    GetExitCodeProcess(pi.hProcess, &code);
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    return (int)code;
}

/* Run hidden and capture stdout (trimmed) into out. */
static int run_capture(const wchar_t *cmdline, char *out,
                       size_t cap) {
    STARTUPINFOW si;
    PROCESS_INFORMATION pi;
    SECURITY_ATTRIBUTES sa;
    HANDLE rd = NULL, wr = NULL;
    wchar_t buf[8192];
    DWORD code = (DWORD)-1;

    memset(&sa, 0, sizeof sa);
    sa.nLength = sizeof sa;
    sa.bInheritHandle = TRUE;
    if (!CreatePipe(&rd, &wr, &sa, 0)) return -1;
    SetHandleInformation(rd, HANDLE_FLAG_INHERIT, 0);
    memset(&si, 0, sizeof si);
    si.cb = sizeof si;
    si.dwFlags = STARTF_USESTDHANDLES;
    si.hStdInput = CreateFileW(L"NUL", GENERIC_READ,
                                FILE_SHARE_READ |
                                FILE_SHARE_WRITE, &sa,
                                OPEN_EXISTING, 0, NULL);
    si.hStdOutput = wr;
    si.hStdError = wr;
    wcsncpy(buf, cmdline, 8191);
    buf[8191] = L'\0';
    if (!CreateProcessW(NULL, buf, NULL, NULL, TRUE,
                        CREATE_NO_WINDOW, NULL, NULL, &si,
                        &pi)) {
        CloseHandle(rd);
        CloseHandle(wr);
        if (si.hStdInput != INVALID_HANDLE_VALUE) {
            CloseHandle(si.hStdInput);
        }
        return -1;
    }
    CloseHandle(wr);
    if (si.hStdInput != INVALID_HANDLE_VALUE) {
        CloseHandle(si.hStdInput);
    }
    {
        size_t used = 0;
        char tmp[512];
        DWORD n;
        while (ReadFile(rd, tmp, sizeof tmp, &n, NULL) && n) {
            size_t room = cap - 1 - used;
            size_t take = n < room ? n : room;
            memcpy(out + used, tmp, take);
            used += take;
        }
        out[used] = '\0';
        while (used && (out[used - 1] == '\r' ||
                        out[used - 1] == '\n' ||
                        out[used - 1] == ' ')) {
            out[--used] = '\0';
        }
    }
    CloseHandle(rd);
    WaitForSingleObject(pi.hProcess, INFINITE);
    GetExitCodeProcess(pi.hProcess, &code);
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    return (int)code;
}

static int resolve(const wchar_t *name, wchar_t *out,
                   size_t cap) {
    return SearchPathW(NULL, name, L".exe",
                       (DWORD)cap, out, NULL) > 0;
}

static int version_ok(const wchar_t *path,
                      const wchar_t *arg) {
    wchar_t cmd[2048];
    swprintf(cmd, 2048, L"\"%ls\"%ls --version", path, arg);
    return run_hidden(cmd, 1) == 0;
}

/* Find a Python. Windowless interpreter preferred. */
static int find_python(void) {
    wchar_t w[1024], c[1024];
    if (resolve(L"pythonw", w, 1024) &&
        version_ok(w, L"")) {
        wcscpy(PYRUN, w);
        PYARG[0] = L'\0';
        if (resolve(L"python", c, 1024)) {
            wcscpy(PYCON, c);
        } else {
            wcscpy(PYCON, w);
        }
        return 1;
    }
    if (resolve(L"pyw", w, 1024) && version_ok(w, L" -3")) {
        wcscpy(PYRUN, w);
        wcscpy(PYARG, L" -3");
        wcscpy(PYCON, w);
        return 1;
    }
    if (resolve(L"python", c, 1024) &&
        version_ok(c, L"")) {
        wcscpy(PYRUN, c);
        PYARG[0] = L'\0';
        wcscpy(PYCON, c);
        return 1;
    }
    if (resolve(L"py", c, 1024) && version_ok(c, L" -3")) {
        wcscpy(PYRUN, c);
        wcscpy(PYARG, L" -3");
        wcscpy(PYCON, c);
        return 1;
    }
    return 0;
}

static int deps_ok(void) {
    wchar_t cmd[4096];
    swprintf(cmd, 4096,
             L"\"%ls\"%ls -c \"import twikit, textual, "
             L"webview, textual_image, httpx, PIL\"",
             PYRUN, PYARG);
    return run_hidden(cmd, 1) == 0;
}

static void open_console(void) {
    FILE *f;
    AllocConsole();
    freopen_s(&f, "CONOUT$", "w", stdout);
    freopen_s(&f, "CONIN$", "r", stdin);
}

static void pause_exit(int code) {
    printf("\nPress Enter to close...");
    fflush(stdout);
    getchar();
    exit(code);
}

static const wchar_t *arg_tail(void) {
    const wchar_t *tail = GetCommandLineW();
    if (tail[0] == L'"') {
        tail = wcschr(tail + 1, L'"');
        return tail ? tail + 1 : L"";
    }
    tail = wcschr(tail, L' ');
    return tail ? tail : L"";
}

/* ---- dedicated runner exe (process branding) ---- */

/* Replace the icon resources of exe with the .ico file. */
static int embed_icon(const wchar_t *exe,
                      const wchar_t *ico_path) {
    FILE *f = _wfopen(ico_path, L"rb");
    long sz;
    BYTE *data, *grp;
    WORD count, i;
    HANDLE h;
    DWORD gsize;
    int ok = 1;

    if (!f) return 0;
    fseek(f, 0, SEEK_END);
    sz = ftell(f);
    fseek(f, 0, SEEK_SET);
    data = (BYTE *)malloc(sz > 0 ? sz : 1);
    if (!data || fread(data, 1, sz, f) != (size_t)sz) {
        fclose(f);
        free(data);
        return 0;
    }
    fclose(f);
    if (sz < 6) {
        free(data);
        return 0;
    }
    count = *(WORD *)(data + 4);
    if (count == 0 || count > 32) {
        free(data);
        return 0;
    }
    h = BeginUpdateResourceW(exe, FALSE);
    if (!h) {
        free(data);
        return 0;
    }
    gsize = 6 + 14 * count;
    grp = (BYTE *)malloc(gsize);
    memcpy(grp, data, 6);
    for (i = 0; i < count; i++) {
        BYTE *e = data + 6 + 16 * i;
        BYTE *g = grp + 6 + 14 * i;
        DWORD bytes = *(DWORD *)(e + 8);
        DWORD off = *(DWORD *)(e + 12);
        memcpy(g, e, 12);
        *(WORD *)(g + 12) = (WORD)(i + 1);
        if (off + bytes > (DWORD)sz ||
            !UpdateResourceW(h, MAKEINTRESOURCEW(3),
                             MAKEINTRESOURCEW(i + 1),
                             MAKELANGID(LANG_NEUTRAL,
                                        SUBLANG_NEUTRAL),
                             data + off, bytes)) {
            ok = 0;
        }
    }
    if (!UpdateResourceW(h, MAKEINTRESOURCEW(14),
                         MAKEINTRESOURCEW(1),
                         MAKELANGID(LANG_NEUTRAL,
                                    SUBLANG_NEUTRAL),
                         grp, gsize)) {
        ok = 0;
    }
    free(grp);
    if (!EndUpdateResourceW(h, FALSE)) ok = 0;
    free(data);
    return ok;
}

static void path_join(wchar_t *out, size_t cap,
                      const wchar_t *a, const wchar_t *b) {
    swprintf(out, cap, L"%ls\\%ls", a, b);
}

static int file_exists(const wchar_t *path) {
    return GetFileAttributesW(path) != INVALID_FILE_ATTRIBUTES;
}

static void read_text(const wchar_t *path, char *out,
                      size_t cap) {
    FILE *f = _wfopen(path, L"rb");
    size_t n = 0;
    out[0] = '\0';
    if (!f) return;
    n = fread(out, 1, cap - 1, f);
    fclose(f);
    out[n] = '\0';
    while (n && (out[n - 1] == '\r' || out[n - 1] == '\n')) {
        out[--n] = '\0';
    }
}

static void write_text(const wchar_t *path, const char *s) {
    FILE *f = _wfopen(path, L"wb");
    if (!f) return;
    fputs(s, f);
    fclose(f);
}

/* Build (or reuse) twui-app.exe next to the launcher.
 * Returns 1 when the runner is ready. */
static int ensure_runner(const char *base_prefix) {
    wchar_t runner[MAX_PATH], cfg[MAX_PATH],
            marker[MAX_PATH], venv[MAX_PATH], src[MAX_PATH],
            srccfg[MAX_PATH], ico[MAX_PATH];
    char saved[1024], cmd_a[4096];
    wchar_t cmd[8192];

    path_join(runner, MAX_PATH, APPDIR, L"twui-app.exe");
    path_join(cfg, MAX_PATH, APPDIR, L"pyvenv.cfg");
    path_join(marker, MAX_PATH, APPDIR, L"twui-runner.txt");
    path_join(ico, MAX_PATH, APPDIR, L"twui.ico");

    read_text(marker, saved, sizeof saved);
    if (file_exists(runner) && file_exists(cfg) &&
        strcmp(saved, base_prefix) == 0) {
        return 1;
    }

    /* create a throwaway venv to borrow its launcher */
    path_join(venv, MAX_PATH, APPDIR, L"runner-venv");
    swprintf(cmd, 8192,
             L"\"%ls\"%ls -m venv --without-pip \"%ls\"",
             PYCON, PYARG, venv);
    if (run_hidden(cmd, 1) != 0) return 0;
    path_join(src, MAX_PATH, venv,
              L"Scripts\\pythonw.exe");
    path_join(srccfg, MAX_PATH, venv, L"pyvenv.cfg");
    if (!file_exists(src) || !file_exists(srccfg)) return 0;
    if (!CopyFileW(src, runner, FALSE)) return 0;
    if (!CopyFileW(srccfg, cfg, FALSE)) return 0;

    /* use the base install's site-packages: rewrite the
     * value "false" -> "true" (one char shorter, so shift
     * the rest of the file left by one) */
    read_text(cfg, cmd_a, sizeof cmd_a);
    {
        char *v = strstr(cmd_a,
                         "include-system-site-packages = ");
        if (v) {
            v += strlen("include-system-site-packages = ");
            if (strncmp(v, "false", 5) == 0) {
                memcpy(v, "true", 4);
                memmove(v + 4, v + 5, strlen(v + 5) + 1);
                write_text(cfg, cmd_a);
            }
        }
    }
    log_line("runner: cfg written");

    log_line("runner: embed_icon -> %d",
             embed_icon(runner, ico));

    /* self-test: the runner must import the app deps.
     * If anything about the runner is broken (bad cfg,
     * bad exe), drop it and let the caller fall back. */
    swprintf(cmd, 8192,
             L"\"%ls\" -c \"import webview, twikit, "
             L"textual, textual_image, httpx, PIL\"",
             runner);
    {
        int rc = run_hidden(cmd, 1);
        log_line("runner: self-test rc=%d", rc);
        if (rc != 0) {
            DeleteFileW(runner);
            DeleteFileW(cfg);
            DeleteFileW(marker);
            return 0;
        }
    }
    write_text(marker, base_prefix);
    log_line("runner: ready");
    return 1;
}

/* Launch hidden; wait up to ms and report whether the
 * process is still alive (catches instant crashes). */
static int launch_and_check(const wchar_t *cmdline, int ms) {
    STARTUPINFOW si;
    PROCESS_INFORMATION pi;
    wchar_t buf[8192];
    DWORD code = 0;

    memset(&si, 0, sizeof si);
    si.cb = sizeof si;
    wcsncpy(buf, cmdline, 8191);
    buf[8191] = L'\0';
    if (!CreateProcessW(NULL, buf, NULL, NULL, FALSE,
                        CREATE_NO_WINDOW, NULL, NULL, &si,
                        &pi)) {
        return 0;
    }
    if (WaitForSingleObject(pi.hProcess, ms) ==
        WAIT_TIMEOUT) {
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return 1;
    }
    GetExitCodeProcess(pi.hProcess, &code);
    log_line("launch: exited early, code=%lu",
             (unsigned long)code);
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    return 0;
}

int WINAPI WinMain(HINSTANCE hInst, HINSTANCE hPrev,
                   LPSTR lpCmd, int nShow) {
    wchar_t self[MAX_PATH], *slash;
    wchar_t cmd[8192];
    const wchar_t *tail = arg_tail();
    char base_prefix[1024];
    (void)hInst; (void)hPrev; (void)lpCmd; (void)nShow;

    /* work in the exe's own folder */
    GetModuleFileNameW(NULL, self, MAX_PATH);
    wcscpy(APPDIR, self);
    slash = wcsrchr(APPDIR, L'\\');
    if (slash) {
        *slash = L'\0';
        SetCurrentDirectoryW(APPDIR);
    }

    log_line("---- launch");
    if (!find_python()) {
        log_line("find_python failed");
        open_console();
        printf("Python was not found. Install Python 3.10+ "
               "and add it to PATH.\n");
        pause_exit(1);
    }
    log_line("python found");

    /* first run only: install requirements, with a console */
    if (!deps_ok()) {
        open_console();
        printf("Installing requirements (first run only)..."
               "\n");
        swprintf(cmd, 8192,
                 L"\"%ls\"%ls -m pip install -r "
                 L"requirements.txt", PYCON, PYARG);
        run_console(cmd);
        if (!deps_ok()) {
            printf("Setup failed. Try manually:\n"
                   "  python -m pip install -r "
                   "requirements.txt\n");
            pause_exit(1);
        }
        FreeConsole();
    }

    /* Dedicated runner so the process is "twui-app"
     * with our icon, not "Python". Opt-in via a
     * use-runner.txt file: under the venv-style runner
     * the WebView2 window stayed blank on the target
     * machine (cause unknown), so the plain pythonw
     * route is the default for now. */
    base_prefix[0] = '\0';
    {
        wchar_t flag[MAX_PATH];
        path_join(flag, MAX_PATH, APPDIR,
                  L"use-runner.txt");
        if (!file_exists(flag)) {
            log_line("runner: skipped (no use-runner.txt)");
            base_prefix[0] = '\0';
            goto fallback;
        }
    }
    swprintf(cmd, 8192,
             L"\"%ls\"%ls -c \"import sys; "
             L"print(sys.base_prefix)\"", PYCON, PYARG);
    {
        int cap_rc = run_capture(cmd, base_prefix,
                                 sizeof base_prefix);
        log_line("base_prefix rc=%d value=%s", cap_rc,
                 base_prefix);
    }
    if (base_prefix[0] && ensure_runner(base_prefix)) {
        wchar_t runner[MAX_PATH];
        path_join(runner, MAX_PATH, APPDIR,
                  L"twui-app.exe");
        swprintf(cmd, 8192, L"\"%ls\" twui.py --web%ls",
                 runner, tail);
        if (launch_and_check(cmd, 2000)) {
            log_line("launched via runner");
            return 0;
        }
        log_line("runner launch failed; falling back");
        /* never trust this runner again */
        DeleteFileW(runner);
    }

fallback:
    /* fallback: plain pythonw */
    log_line("launched via pythonw");
    swprintf(cmd, 8192, L"\"%ls\"%ls twui.py --web%ls",
             PYRUN, PYARG, tail);
    run_hidden(cmd, 0);
    return 0;
}
