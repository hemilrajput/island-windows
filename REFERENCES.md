# Engineering references

**Reviewed 30 December 2026.** These are sources for platform behaviour and tool interfaces. Island’s defaults, timeouts, event names, geometry rules, budget targets and release scope are proposed project decisions. A documentation link does not prove that an implementation has passed its hardware tests.

## Windows display discovery

| Official reference | Why it matters |
|---|---|
| [EnumDisplayMonitors](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumdisplaymonitors) | Enumerates logical monitor handles and describes pseudo-monitor behaviour. |
| [GetMonitorInfoW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getmonitorinfow) and [MONITORINFO](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-monitorinfo) | Correct structure sizing, signed virtual coordinates, primary flags and work areas. |
| [MonitorFromWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-monitorfromwindow) | Largest overlap for a source window that crosses two displays. |
| [MonitorFromPoint](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-monitorfrompoint) and [GetCursorPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getcursorpos) | Resolve pointer location without continuous tracking. |
| [GetDisplayConfigBufferSizes](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getdisplayconfigbuffersizes) and [QueryDisplayConfig](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-querydisplayconfig) | Active paths, transient size changes and unsupported or inaccessible display configurations. |
| [DisplayConfigGetDeviceInfo](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-displayconfiggetdeviceinfo) | Retrieve names for the source and target of a display path. |
| [Source device name](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_source_device_name), [target device name](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_target_device_name) and [path information](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_path_info) | Associate GDI display names with display paths and target metadata. |

## Scaling, shell and focus

| Official reference | Design check |
|---|---|
| [High DPI desktop development](https://learn.microsoft.com/en-us/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows) and [application manifests](https://learn.microsoft.com/en-us/windows/win32/sbscs/application-manifests) | Establish process DPI awareness before creating windows. |
| [WM_DPICHANGED](https://learn.microsoft.com/en-us/windows/win32/hidpi/wm-dpichanged) and [GetDpiForWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getdpiforwindow) | Handle a new window scale and its suggested bounds. |
| [SetWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos) | Place a native window without taking focus. |
| [WM_DISPLAYCHANGE](https://learn.microsoft.com/en-us/windows/win32/gdi/wm-displaychange) and [WM_SETTINGCHANGE](https://learn.microsoft.com/en-us/windows/win32/winmsg/wm-settingchange) | Signals for refreshing geometry. Neither alone covers every hardware event. |
| [Extended window styles](https://learn.microsoft.com/en-us/windows/win32/winmsg/extended-window-styles) and [window features](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features) | Non-activation styles, input behaviour and message-only window limitations. |
| [WPF and Win32 interoperation](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/wpf-and-win32-interoperation), [ShowActivated](https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.showactivated?view=windowsdesktop-10.0) and [ShutdownMode](https://learn.microsoft.com/en-us/dotnet/api/system.windows.application.shutdownmode?view=windowsdesktop-10.0) | Window handles, activation and explicit desktop app lifetime. |
| [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey) and [SetWinEventHook](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwineventhook) | Global shortcut conflicts and foreground-window events. |
| [Open-Meteo](https://open-meteo.com/en/docs) and [its terms](https://open-meteo.com/en/terms) | The weather service. No key. Free for non-commercial use, and the data asks for credit, which Home gives in the tooltip of the row. Selling Island would need a paid plan. |
| [LRCLIB](https://lrclib.net/docs) | The lyrics service. Free, without an account or key. It matches title, artist and length, and answers 404 when it has nothing. |
| [WebView2](https://learn.microsoft.com/en-us/microsoft-edge/webview2/) and [its data and privacy](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/data-privacy) | The engine behind the music players. It cannot draw inside a transparent window, so they have one of their own. |
| [SetWindowDisplayAffinity](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity) | Understand capture limitations before adding capture exclusion. |

## Runtime, tooling and local transport

- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) identifies .NET 10 as an LTS release. Use an installed, supported servicing patch.
- [global.json](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json), [dotnet new](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-new), [dotnet sln](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-sln) and [dotnet reference add](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-reference-add) cover SDK resolution and solution creation.
- [CreateNamedPipeW](https://learn.microsoft.com/en-us/windows/win32/api/namedpipeapi/nf-namedpipeapi-createnamedpipew) documents server options including rejection of remote clients.
- [Named pipe security and access rights](https://learn.microsoft.com/en-us/windows/win32/ipc/named-pipe-security-and-access-rights) explains how the native security descriptor controls access.
- [.NET PipeOptions](https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.pipeoptions?view=net-10.0) documents CurrentUserOnly behaviour and its Windows elevation checks.

## Coding-agent hooks

- [OpenAI Codex hooks](https://developers.openai.com/codex/hooks) covers hook events, trust, locations and supported tool matchers. Confirm support in the actual Codex host installed by the user.
- [Anthropic Claude Code hooks](https://code.claude.com/docs/en/hooks) defines lifecycle events, permissions, subagents, output formats and blocking behaviour. Verify the chosen hooks with a disposable project.

Before shipping an adapter, record the exact host, version, platform, tested events, cancellation behaviour and disconnect results. A local hook configured on one machine does not imply access to a different cloud or remote session.

## Related project reading

See [MULTI_MONITOR.md](MULTI_MONITOR.md) for implementation policies, [SECURITY.md](SECURITY.md) for the threat model and [TEST_PLAN.md](TEST_PLAN.md) for evidence requirements.
