## PCProfilesApp — Copilot Instructions

Keep this short and specific so an AI coding agent can be productive immediately.

### Big picture
- This is a .NET MAUI single-project app that targets multiple platforms (Android, iOS, Windows, MacCatalyst). Key platform code lives under `Platforms/` and shared UI under XAML pages (`MainPage.xaml`, `ProfilePage.xaml`).
- Data model: `Models/📄 Profile.cs` (watch the emoji in filename when scripting). Profiles are persisted as JSON in `FileSystem.AppDataDirectory` via `Services/ProfileService.cs`.
- UI pattern: primarily code-behind (no MVVM framework). Pages populate controls in `OnAppearing` and use direct `BindingContext` assignments (see `MainPage.xaml.cs` and `ProfilePage.xaml.cs`).

### Key files and what they show
- `MauiProgram.cs` — standard MAUI builder; no extra DI registrations. Use this to add services if needed.
- `Models/📄 Profile.cs` — canonical shape for profiles (Name, volumes, brightness, ringtone fields, toggles).
- `Services/ProfileService.cs` — single, static service that loads/saves `profiles.json`. It performs migration from legacy fields (`Ringtone`) and normalizes placeholder values. Use its methods when changing persistence logic.
- `ProfilePage.xaml.cs` — platform-guarded Android ringtone picker implementation (`#if ANDROID`) that interacts with `MainActivity` via `TaskCompletionSource`.
- `Platforms/Android/MainActivity.cs` — handles `OnActivityResult` for ringtone picker and runtime permission result for Bluetooth. If modifying the ringtone flow or permissions, update this file accordingly.
- `tools/ReadProfiles/Program.cs` — a small helper CLI to inspect `profiles.json`. Run it with `dotnet run --project tools/ReadProfiles -- <path-to-profiles.json>`.

### Project-specific patterns and conventions
- Persistence: profiles stored as `profiles.json` in `FileSystem.AppDataDirectory`. ProfileService uses a temp file rename strategy to avoid corruption.
- Backwards compatibility: code often checks for legacy fields and migrates them in-memory (see `ProfileService.LoadProfilesAsync`). Preserve these checks when changing schema.
- Platform code: use compile-time guards (`#if ANDROID`) for Android-specific behavior. Interaction with native activities uses `Platform.CurrentActivity` and `MainActivity` helpers.
- Minimal DI: the app relies on static helper classes rather than registered services. If you add DI, update `MauiProgram.cs` and search code for static usages to migrate.
- UI updates: pages refresh the list on `OnAppearing` rather than responding to INotifyCollectionChanged — simple, but be aware when adding long-running work to avoid blocking the UI thread.

### Build / run / debug (developer workflows)
- Requirements: .NET SDK with MAUI workloads or Visual Studio with MAUI workload installed. To install workloads (CLI):

```powershell
dotnet workload install maui
```

- Build for Windows (example):

```powershell
dotnet build -c Debug -f net8.0-windows10.0.19041.0
dotnet build -c Debug -f net8.0-windows10.0.19041.0 -t:Run
```

- Build and run on Android emulator/device:

```powershell
dotnet build -c Debug -f net8.0-android
dotnet build -c Debug -f net8.0-android -t:Run
```

- Use Visual Studio (recommended) for deploying and debugging platform-specific features like the ringtone picker and runtime permissions.

### Handy commands and examples
- Inspect the saved profiles with the helper tool:

```powershell
dotnet run --project tools/ReadProfiles -- "C:\path\to\profiles.json"
```

- Locate the actual file used at runtime: check `ProfileService` which sets `filePath = Path.Combine(FileSystem.AppDataDirectory, "profiles.json")`.

### Integration points & external behaviors
- Ringtone picker flow (Android): `ProfilePage` starts the ringtone picker intent and awaits `MainActivity.RingtonePickerTcs`. `MainActivity.OnActivityResult` resolves the TaskCompletionSource.
- Bluetooth permission (Android 12+): `MainActivity.RequestBluetoothConnectPermissionAsync()` exposes a Task-based permission helper and sets `BluetoothPermissionTcs` for the result.
- No network or external cloud dependencies — all data is local JSON; tests and CI should be able to run without secrets.

### When making changes — practical advice for an AI agent
- If you modify `Profile` shape, update `ProfileService.LoadProfilesAsync` migration code and `tools/ReadProfiles/Program.cs`.
- Avoid renaming `Models/📄 Profile.cs` casually — the filename includes an emoji which can break simple globbing or scripts.
- Preserve the temp-file write pattern in `ProfileService.SaveProfilesAsync` to avoid data loss.
- For new platform features, follow existing pattern: add `#if PLATFORM` guards, extend `MainActivity` only for Android native callbacks.
- Prefer making UI changes in XAML + code-behind to match the existing style rather than introducing MVVM unless you migrate consistently across all pages.

### Files to inspect for context
- `MauiProgram.cs`, `App.xaml(.cs)`, `MainPage.xaml(.cs)`, `ProfilePage.xaml(.cs)`
- `Services/ProfileService.cs`, `Models/📄 Profile.cs`, `Platforms/Android/MainActivity.cs`
- `tools/ReadProfiles/Program.cs` (CLI helper)

---
If anything above is unclear or you want the file to include more examples (e.g., exact `dotnet` args used on your machine or CI), tell me what to add and I will iterate.
