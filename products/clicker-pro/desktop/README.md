# Clicker Pro Desktop Client

Windows 10/11 desktop application built with .NET 8 WinForms.

## Build

Install the .NET 8 SDK on Windows, then run:

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true
```

The published executable will be under `bin\Release\net8.0-windows\win-x64\publish\`.

## Before production

- Set `ApiUrl` in `MainForm.cs` to the deployed HTTPS license API hostname.
- Add the .NET ProtectedData package if your build environment does not provide it as a framework reference.
- Test activation, deactivation, device limit, offline behavior, hotkeys and Windows Defender reputation.
- The current client is an MVP: it requires online activation and does not implement a paid offline grace period.
- CPS is capped at 1,000 in the UI; actual delivered click rate depends on Windows scheduling and target application behavior.
