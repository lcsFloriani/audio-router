# Audio Router

A Windows application that routes audio from one or multiple source devices to multiple output devices simultaneously. This allows you to play the same audio through multiple speakers, headphones, or other audio outputs at the same time.

## Installation

### Option 1: Installer (Recommended)
Download `AudioRouter-Setup.exe` from the [Releases](../../releases) page and run it.

### Option 2: Portable
Download `AudioRouter-portable-win-x64.zip` from the [Releases](../../releases) page and extract it.

## Requirements

- Windows 10/11 (64-bit)
- No additional runtime required (self-contained)

## How It Works

1. **Select Source Devices**: Check the audio devices you want to capture from (left panel)
2. **Adjust Volumes**: Use the volume sliders to balance your sources
3. **Select Destinations**: Check the output devices to route audio to (right panel)
4. **Start Routing**: Click "Start Routing" to begin
5. **Save Profile**: Save your configuration for quick loading later

### Technical Details

The application uses:
- **WASAPI Loopback Capture**: Captures audio playing on output devices
- **WASAPI Input Capture**: Captures audio from input devices (microphones, line-in)
- **Real-time Audio Mixer**: Combines multiple sources with individual volume control
- **Multi-Consumer Ring Buffer**: Allows multiple outputs to read from the same audio stream
- **WASAPI Output**: Low-latency audio output to each destination device

## Building from Source

### Development Build
```powershell
# Clone the repository
git clone <repository-url>
cd audio-router

# Build and run
dotnet run --project AudioRouter
```

### Release Build
```powershell
# Build portable executable
.\build-release.ps1 -Version 1.0.0 -CreateZip

# Build with installer (requires Inno Setup)
.\build-release.ps1 -Version 1.0.0 -CreateInstaller

# Build both
.\build-release.ps1 -Version 1.0.0 -CreateZip -CreateInstaller
```

### Creating Installer Manually

1. Install [Inno Setup 6](https://jrsoftware.org/isdl.php)
2. Build the release: `dotnet publish AudioRouter -c Release -r win-x64 --self-contained -o publish`
3. Run Inno Setup Compiler on `installer.iss`

## GitLab CI/CD

The project includes a `.gitlab-ci.yml` for automated builds:
- **Build Stage**: Compiles the application
- **Package Stage**: Creates installer and portable zip
- **Release Stage**: Creates GitLab release on tags

To create a release:
```bash
git tag v1.0.0
git push origin v1.0.0
```

## Profiles

Profiles are stored in `%LocalAppData%\AudioRouter\Profiles\` as JSON files.

Each profile saves:
- Selected source devices
- Selected destination devices
- Per-source volume levels
- Per-source mute states
- Master volume

## Limitations

- **Latency**: Approximately 20-100ms depending on system
- **Exclusive Mode Apps**: Cannot capture audio from apps using WASAPI exclusive mode
- **DRM Content**: Protected audio content may not be capturable
- **Same Source/Destination**: Cannot route to the same device being captured ..

## Dependencies

- [NAudio](https://github.com/naudio/NAudio) - .NET audio library
- [MaterialDesignThemes](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit) - WPF Material Design
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) - MVVM framework

## License

MIT License
