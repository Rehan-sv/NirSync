# NirSync

Windows app (.NET 8, WPF) that plays one audio source on two earpieces and delays one so they match.

## Commands

- Build: `dotnet build NirSync.sln -c Release`
- Test: `dotnet test NirSync.sln -c Release`
- Run: `dotnet run --project src/NirSync.App`
- Portable build: `dotnet publish src/NirSync.App/NirSync.App.csproj -c Release -r win-x64 --self-contained false -o publish/app`

If `dotnet` reports no SDK, try `%USERPROFILE%\.dotnet\dotnet.exe`. Close NirSync before building; a running copy locks its files.

## Layout

- `src/NirSync.Core`: models, settings and saved pairs. No UI or audio code, so logic worth testing goes here.
- `src/NirSync.Audio`: WASAPI engine and device list.
- `src/NirSync.Sync`: chirp and delay maths for Auto-Sync.
- `src/NirSync.App`: the UI. `Controls` holds the dial, sliders and meter; `Themes` holds the styles and the two palettes.

## UI conventions

- Colours come from `Themes/Light.xaml` and `Themes/Dark.xaml`. Add each key to both and use `DynamicResource`, or live theme switching breaks.
- Earpiece A is blue and earpiece B is orange everywhere. A positive offset delays A.
- Windows can replace the acrylic blur with flat grey without telling the app, so `WindowTintBrush` has to look right over both.
- Opening or listing audio devices can take seconds over Bluetooth. Call `NirSync.Audio` through `Task.Run`, never directly on the UI thread.
- Controls animate through `FrameClock` and stop it once settled, so an idle window uses no CPU.
