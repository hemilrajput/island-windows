# Windows development setup

These commands create the first solution **after** extracting the documentation. Run the bootstrap once in an empty source repository containing this Markdown set. If the solution already exists, skip the creation block and use the restore, build and test section.

## Prerequisites

- Windows 11 on an x64 machine with a standard user account.
- A current .NET 10 SDK with Windows Desktop / WPF build support. An IDE is optional. If using Visual Studio, install a version supporting .NET 10 and the .NET desktop development workload.
- Git and a PowerShell terminal. The example commands use full command names.
- For hardware validation, a laptop or desktop plus an external screen. Windows + P opens projection settings. Select Extend when testing independent islands and Duplicate for shared output.
- Test with a plain theme before adding effects. Integrated graphics are a useful baseline.

## 1. Inspect the machine

```powershell
Get-Location
Get-ChildItem -Force
dotnet --list-sdks
dotnet --info
git --version
```

Confirm an installed 10.0 SDK. Keep existing repository files and settings. The next step pins the major and minor SDK family so an installed newer SDK does not change template defaults. If `global.json` already exists, inspect it first.

## 2. Create the solution once

```powershell
dotnet new globaljson --sdk-version 10.0.100 --roll-forward latestFeature
dotnet --version
dotnet new sln --name Island --format slnx

dotnet new classlib --name Island.Core --output src/Island.Core --framework net10.0
dotnet new classlib --name Island.Windows --output src/Island.Windows --framework net10.0
dotnet new wpf --name Island.Desktop --output src/Island.Desktop
dotnet new console --name Island.Cli --output src/Island.Cli --framework net10.0
dotnet new xunit --name Island.Core.Tests --output tests/Island.Core.Tests --framework net10.0
dotnet new xunit --name Island.Windows.Tests --output tests/Island.Windows.Tests --framework net10.0
```

After `dotnet --version`, confirm it begins with `10.0.` before proceeding. The initial Windows library, CLI and Windows test templates are platform-neutral until the following edits. Do not add platform references before setting the target frameworks.

## 3. Set the project targets

Edit the generated project files. Preserve template package references, nullable settings and test project metadata. Replace the existing target framework value rather than adding competing values.

| Project | TargetFramework | Additional properties |
|---|---|---|
| Island.Core, Island.Core.Tests | `net10.0` | Keep portable |
| Island.Windows | `net10.0-windows` | `PlatformTarget=x64` |
| Island.Desktop | `net10.0-windows10.0.19041.0` | `PlatformTarget=x64`, `UseWPF=true`, `OutputType=WinExe`, `ApplicationManifest=app.manifest` |
| Island.Cli | `net10.0-windows` | `PlatformTarget=x64`, `OutputType=Exe`, `AssemblyName=island` |
| Island.Windows.Tests | `net10.0-windows10.0.19041.0` | `PlatformTarget=x64`, `UseWPF=true` for UI tests |

Example properties for the desktop project:

```xml
<PropertyGroup>
  <OutputType>WinExe</OutputType>
  <TargetFramework>net10.0-windows</TargetFramework>
  <PlatformTarget>x64</PlatformTarget>
  <UseWPF>true</UseWPF>
  <ApplicationManifest>app.manifest</ApplicationManifest>
  <Nullable>enable</Nullable>
  <ImplicitUsings>enable</ImplicitUsings>
</PropertyGroup>
```

For the first prototype use a native tray icon through the Windows layer or explicitly add a supported tray library after review. WPF by itself does not provide a notification-area icon. If Windows Forms is later used for that icon, isolate it and qualify ambiguous types.

## 4. Declare DPI awareness

Create `src/Island.Desktop/app.manifest`. This belongs to the executable that owns the WPF HWNDs. Merge with an existing manifest if one is already configured.

```xml
<?xml version="1.0" encoding="utf-8"?>
<assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0">
  <assemblyIdentity version="1.0.0.0" name="Island.Desktop" />
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v3">
    <security>
      <requestedPrivileges>
        <requestedExecutionLevel level="asInvoker" uiAccess="false" />
      </requestedPrivileges>
    </security>
  </trustInfo>
  <application xmlns="urn:schemas-microsoft-com:asm.v3">
    <windowsSettings>
      <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
      <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2</dpiAwareness>
    </windowsSettings>
  </application>
</assembly>
```

Do not mix a late process-awareness change with a manifest. Verify the built executable’s effective awareness at runtime. A test runner has its own executable and DPI context. Launch the actual desktop executable for mixed-DPI tests when the runner’s context differs.

## 5. Add projects and references

```powershell
dotnet sln Island.slnx add src/Island.Core/Island.Core.csproj
dotnet sln Island.slnx add src/Island.Windows/Island.Windows.csproj
dotnet sln Island.slnx add src/Island.Desktop/Island.Desktop.csproj
dotnet sln Island.slnx add src/Island.Cli/Island.Cli.csproj
dotnet sln Island.slnx add tests/Island.Core.Tests/Island.Core.Tests.csproj
dotnet sln Island.slnx add tests/Island.Windows.Tests/Island.Windows.Tests.csproj

dotnet reference add src/Island.Core/Island.Core.csproj --project src/Island.Windows/Island.Windows.csproj
dotnet reference add src/Island.Core/Island.Core.csproj src/Island.Windows/Island.Windows.csproj --project src/Island.Desktop/Island.Desktop.csproj
dotnet reference add src/Island.Core/Island.Core.csproj src/Island.Windows/Island.Windows.csproj --project src/Island.Cli/Island.Cli.csproj
dotnet reference add src/Island.Core/Island.Core.csproj --project tests/Island.Core.Tests/Island.Core.Tests.csproj
dotnet reference add src/Island.Core/Island.Core.csproj src/Island.Windows/Island.Windows.csproj src/Island.Desktop/Island.Desktop.csproj --project tests/Island.Windows.Tests/Island.Windows.Tests.csproj
dotnet sln Island.slnx list
```

Add a repository ignore file for `bin/`, `obj/`, `.vs/`, local profiles, private adapter configuration, test results and logs. Never commit live settings or agent data.

## 6. Restore, build and test

```powershell
dotnet restore Island.slnx
dotnet build Island.slnx --configuration Debug --no-restore
dotnet test tests/Island.Core.Tests/Island.Core.Tests.csproj --configuration Debug --no-build
dotnet test tests/Island.Windows.Tests/Island.Windows.Tests.csproj --configuration Debug --no-build
dotnet run --project src/Island.Desktop/Island.Desktop.csproj --configuration Debug --no-build
```

Initially the template displays a standard WPF window and placeholder tests. Replace those tests with [the geometry fixtures](TEST_PLAN.md). Build the tray and a working Exit command before removing the default `StartupUri` and switching to `ShutdownMode="OnExplicitShutdown"` in `App.xaml`. Otherwise a hidden demo can keep running without a recovery path.

UI tests must use an STA thread with a live dispatcher. An unattended test environment may skip interactive cases with an explicit reason. It must not record those cases as passed.

### Build the setup

```powershell
winget install JRSoftware.InnoSetup   # Once. Version 7 is needed.
.\scripts\package.ps1
```

This writes `artifacts\Island-Setup-<version>.exe` and its SHA-256. The version comes from `Directory.Build.props`; raise it for every setup that you pass on. The setup contains .NET, so the other PC needs only Windows 11 x64. The app has one NuGet dependency, `Microsoft.Web.WebView2`, for the music players. The engine itself comes with Windows 11.

The setup is not signed and meant for a private pilot only. Windows can warn about it, and Smart App Control can refuse it.

| Task | How |
|---|---|
| Install or upgrade | Run the setup. It closes Island first and keeps the settings. |
| Go back one version | Run the older setup. |
| Uninstall | Windows Settings → Apps → Installed apps → Island. It asks whether to delete the settings too. |
| Install without questions | `Island-Setup-<version>.exe /VERYSILENT` |

Island is installed for the current user in `%LOCALAPPDATA%\Programs\Island`, without administrator rights. Installing does not turn on sign-in startup or connect Claude Code. Uninstalling takes the hooks that start this copy out of every Claude Code settings folder. Hooks of a development copy stay.

`python assets\icon.py` draws the icon and the setup's pictures again. It needs Pillow.

## 7. First manual demonstration

1. Use different scaling levels on the laptop and external monitor. Record each Windows resolution, work area and DPI.
2. Start the app. Verify exactly one compact island per extended desktop. Type continuously in an editor while synthetic notifications appear.
3. Move the second monitor to the left in Display settings. Verify negative coordinates. Change the primary monitor and then scale one screen.
4. Disconnect and reconnect the external display. Switch to Duplicate, return to Extend, and perform one sleep/wake cycle.
5. Close the app using the tray. Verify no islands, background process or global hotkeys remain.

Record results using [TEST_PLAN.md](TEST_PLAN.md). The setup commands and manifest are a proposed Windows bootstrap. They have not been executed against a Windows SDK in this documentation workspace.
