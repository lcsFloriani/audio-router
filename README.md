# Audio Router

A Windows application that routes audio from one output device to multiple other output devices simultaneously. This allows you to play the same audio through multiple speakers, headphones, or other audio outputs at the same time.

## Features

- **WASAPI Loopback Capture**: Captures audio from any Windows output device using low-latency WASAPI
- **Multi-Output Routing**: Route captured audio to multiple destination devices simultaneously
- **Real-time Level Meters**: Visual feedback showing audio levels for source and all destinations
- **Device Hot-plug Support**: Automatically detects when audio devices are connected or disconnected
- **Modern UI**: Clean Material Design interface with dark theme

## Requirements

- Windows 10/11
- .NET 8.0 Runtime

## How It Works

1. **Select Source Device**: Choose which audio output device to capture from (e.g., your default speakers)
2. **Select Destinations**: Check the devices you want to route the audio to
3. **Start Routing**: Click "Start Routing" to begin capturing and routing audio
4. **Stop Routing**: Click "Stop" to end the routing session

### Technical Details

The application uses:
- **WASAPI Loopback Capture**: Captures whatever audio is playing on the selected output device
- **Multi-Consumer Ring Buffer**: A custom circular buffer that allows multiple output devices to read from the same audio stream without interference
- **WASAPI Output**: Low-latency audio output to each destination device

## Building from Source

```bash
# Clone the repository
git clone <repository-url>
cd audio-router

# Build the project
dotnet build

# Run the application
dotnet run --project AudioRouter
```

## Project Structure

```
AudioRouter/
├── Models/
│   └── AudioDevice.cs          # Audio device model
├── Services/
│   ├── AudioDeviceService.cs   # Device enumeration and monitoring
│   ├── AudioCaptureService.cs  # WASAPI loopback capture
│   ├── AudioRouterService.cs   # Multi-output routing management
│   └── MultiConsumerBuffer.cs  # Thread-safe ring buffer
├── ViewModels/
│   ├── MainViewModel.cs        # Main window view model
│   └── AudioDeviceViewModel.cs # Device item view model
├── Converters/
│   └── BoolToVisibilityConverter.cs
├── App.xaml                    # Application resources and theme
└── MainWindow.xaml             # Main UI
```

## Limitations

- **Latency**: WASAPI shared mode adds approximately 20-100ms latency depending on buffer size
- **Exclusive Mode Apps**: Cannot capture audio from applications using WASAPI exclusive mode
- **DRM Content**: Protected audio content (e.g., some streaming services) may not be capturable
- **Same Source/Destination**: You cannot route audio back to the same device it's being captured from

## Dependencies

- [NAudio](https://github.com/naudio/NAudio) - .NET audio library
- [MaterialDesignThemes](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit) - WPF Material Design
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) - MVVM framework

## License

MIT License
