using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AudioRouter.Models;
using AudioRouter.Services;

namespace AudioRouter.ViewModels;

/// <summary>
/// Main ViewModel for the audio router application
/// </summary>
public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly AudioDeviceService _deviceService;
    private readonly AudioRouterService _routerService;
    private readonly ProfileService _profileService;
    private readonly System.Windows.Threading.DispatcherTimer _statusTimer;
    private bool _disposed;

    public ObservableCollection<SourceDeviceViewModel> SourceDevices { get; } = new();
    public ObservableCollection<AudioDeviceViewModel> DestinationDevices { get; } = new();
    public ObservableCollection<RoutingProfile> Profiles { get; } = new();

    [ObservableProperty]
    private bool _isRouting;

    [ObservableProperty]
    private float _sourceLevel;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private RoutingProfile? _selectedProfile;

    [ObservableProperty]
    private string _newProfileName = string.Empty;

    /// <summary>
    /// Master output volume (0.0 to 1.0)
    /// </summary>
    [ObservableProperty]
    private float _masterVolume = 1.0f;

    /// <summary>
    /// Master volume as percentage (0-100) for display
    /// </summary>
    public int MasterVolumePercent
    {
        get => (int)(MasterVolume * 100);
        set => MasterVolume = value / 100f;
    }

    /// <summary>
    /// Available latency mode descriptions for the combo box
    /// </summary>
    public IEnumerable<string> LatencyModeDescriptions => Enum.GetValues<LatencyMode>()
        .Select(m => LatencySettings.GetDescription(m));

    /// <summary>
    /// Selected latency mode
    /// </summary>
    private LatencyMode _selectedLatencyMode = LatencyMode.Medium;
    
    public LatencyMode SelectedLatencyMode
    {
        get => _selectedLatencyMode;
        set
        {
            if (SetProperty(ref _selectedLatencyMode, value) && !IsRouting)
            {
                _routerService.LatencyMode = value;
                OnPropertyChanged(nameof(SelectedLatencyDescription));
            }
        }
    }

    /// <summary>
    /// Selected latency description for combo box binding
    /// </summary>
    public string SelectedLatencyDescription
    {
        get => LatencySettings.GetDescription(_selectedLatencyMode);
        set
        {
            // Find the mode that matches this description
            var mode = Enum.GetValues<LatencyMode>()
                .FirstOrDefault(m => LatencySettings.GetDescription(m) == value);
            SelectedLatencyMode = mode;
        }
    }
    
    public IEnumerable<AudioDevice> SelectedSources => SourceDevices
        .Where(s => s.IsSelected)
        .Select(s => s.Device);

    public MainViewModel()
    {
        _deviceService = new AudioDeviceService();
        _routerService = new AudioRouterService(_deviceService);
        _profileService = new ProfileService();

        // Set up volume provider for the router service
        _routerService.SetSourceVolumeProvider(GetSourceVolume);

        // Subscribe to device changes
        _deviceService.DevicesChanged += OnDevicesChanged;

        // Subscribe to router events
        _routerService.SourceLevelChanged += OnSourceLevelChanged;
        _routerService.OutputLevelChanged += OnOutputLevelChanged;
        _routerService.RoutingStarted += OnRoutingStarted;
        _routerService.RoutingStopped += OnRoutingStopped;
        _routerService.RoutingError += OnRoutingError;

        // Status update timer for showing capture stats
        _statusTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _statusTimer.Tick += (s, e) => UpdateStatus();

        // Initialize devices and profiles
        RefreshDevices();
        RefreshProfiles();
    }

    /// <summary>
    /// Gets the effective volume for a source device (considering mute state)
    /// </summary>
    private float GetSourceVolume(string deviceId)
    {
        var source = SourceDevices.FirstOrDefault(s => s.Id == deviceId);
        return source?.EffectiveVolume ?? 1.0f;
    }

    partial void OnMasterVolumeChanged(float value)
    {
        _routerService.MasterVolume = value;
        OnPropertyChanged(nameof(MasterVolumePercent));
    }

    private void RefreshDevices()
    {
        void DoRefresh()
        {
            // Keep track of currently selected sources and their volumes
            var sourceStates = SourceDevices.ToDictionary(
                s => s.Id,
                s => (IsSelected: s.IsSelected, Volume: s.Volume, IsMuted: s.IsMuted)
            );

            // Update source devices - include both input and output devices
            SourceDevices.Clear();
            
            // Add input devices first (microphones, audio interfaces)
            foreach (var device in _deviceService.InputDevices)
            {
                var vm = new SourceDeviceViewModel(device);
                vm.PropertyChanged += OnSourcePropertyChanged;
                
                // Restore state if it existed
                if (sourceStates.TryGetValue(device.Id, out var state))
                {
                    vm.Volume = state.Volume;
                    vm.IsMuted = state.IsMuted;
                }
                else if (_routerService.IsSource(device.Id))
                {
                    // Device is in router but not in our previous state
                }
                
                SourceDevices.Add(vm);
                
                if ((sourceStates.TryGetValue(device.Id, out var s) && s.IsSelected) || _routerService.IsSource(device.Id))
                {
                    vm.IsSelected = true;
                }
            }
            
            // Add output devices (for loopback capture)
            foreach (var device in _deviceService.OutputDevices)
            {
                var vm = new SourceDeviceViewModel(device);
                vm.PropertyChanged += OnSourcePropertyChanged;
                
                // Restore state if it existed
                if (sourceStates.TryGetValue(device.Id, out var state))
                {
                    vm.Volume = state.Volume;
                    vm.IsMuted = state.IsMuted;
                }
                
                SourceDevices.Add(vm);
                
                if ((sourceStates.TryGetValue(device.Id, out var s) && s.IsSelected) || _routerService.IsSource(device.Id))
                {
                    vm.IsSelected = true;
                }
            }

            // Update destination devices
            UpdateDestinationDevices();
        }

        // Run on UI thread if needed
        if (Application.Current?.Dispatcher?.CheckAccess() == false)
        {
            Application.Current.Dispatcher.Invoke(DoRefresh);
        }
        else
        {
            DoRefresh();
        }
    }
    
    private void OnSourcePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SourceDeviceViewModel.IsSelected) && sender is SourceDeviceViewModel vm)
        {
            try
            {
                if (vm.IsSelected)
                {
                    _routerService.AddSource(vm.Device);
                }
                else
                {
                    _routerService.RemoveSource(vm.Device);
                }
            }
            catch (Exception ex)
            {
                HasError = true;
                StatusMessage = $"Error: {ex.Message}";
                vm.IsSelected = false;
            }

            UpdateStatus();
            UpdateDestinationDevices();
            StartRoutingCommand.NotifyCanExecuteChanged();
        }
    }

    private void UpdateDestinationDevices()
    {
        // Keep track of currently selected destinations
        var selectedIds = DestinationDevices
            .Where(d => d.IsSelected)
            .Select(d => d.Id)
            .ToHashSet();

        // Get selected source IDs to exclude from destinations
        var selectedSourceIds = SourceDevices
            .Where(s => s.IsSelected)
            .Select(s => s.Id)
            .ToHashSet();

        DestinationDevices.Clear();

        foreach (var device in _deviceService.OutputDevices)
        {
            // Skip devices that are selected as sources
            if (selectedSourceIds.Contains(device.Id))
                continue;

            var shouldBeSelected = selectedIds.Contains(device.Id) || _routerService.IsDestination(device.Id);
            
            var vm = new AudioDeviceViewModel(device)
            {
                IsRouting = _routerService.IsRouting && _routerService.IsDestination(device.Id)
            };

            // Attach handler BEFORE setting IsSelected so AddDestination gets called
            vm.PropertyChanged += OnDestinationPropertyChanged;
            DestinationDevices.Add(vm);
            
            // Now set IsSelected - this will trigger the handler properly
            if (shouldBeSelected)
            {
                vm.IsSelected = true;
            }
        }
    }

    private void OnDestinationPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AudioDeviceViewModel.IsSelected) && sender is AudioDeviceViewModel vm)
        {
            try
            {
                if (vm.IsSelected)
                {
                    _routerService.AddDestination(vm.Device);
                    vm.IsRouting = IsRouting;
                }
                else
                {
                    _routerService.RemoveDestination(vm.Device);
                    vm.IsRouting = false;
                    vm.AudioLevel = 0;
                }
            }
            catch (Exception ex)
            {
                HasError = true;
                StatusMessage = $"Error: {ex.Message}";
                vm.IsSelected = false;
            }

            UpdateStatus();
            StartRoutingCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartRouting))]
    private void StartRouting()
    {
        try
        {
            HasError = false;
            _routerService.StartRouting();
        }
        catch (Exception ex)
        {
            HasError = true;
            StatusMessage = $"Error: {ex.Message}";
        }
    }

    private bool CanStartRouting() => !IsRouting && 
                                       SourceDevices.Any(s => s.IsSelected) && 
                                       DestinationDevices.Any(d => d.IsSelected);

    [RelayCommand(CanExecute = nameof(CanStopRouting))]
    private async Task StopRoutingAsync()
    {
        // Run on background thread to avoid UI freeze
        await Task.Run(() => _routerService.StopRouting());
    }

    private bool CanStopRouting() => IsRouting;

    [RelayCommand]
    private void RefreshDeviceList()
    {
        _deviceService.RefreshDevices();
    }

    private void OnDevicesChanged(object? sender, EventArgs e)
    {
        RefreshDevices();
    }

    private void OnSourceLevelChanged(object? sender, float level)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            SourceLevel = level;
        });
    }

    private void OnOutputLevelChanged(object? sender, OutputRouteLevelEventArgs e)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            var vm = DestinationDevices.FirstOrDefault(d => d.Id == e.Device.Id);
            vm?.UpdateLevel(e.Level);
        });
    }

    private void OnRoutingStarted(object? sender, EventArgs e)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            IsRouting = true;
            foreach (var vm in DestinationDevices.Where(d => d.IsSelected))
            {
                vm.IsRouting = true;
            }
            UpdateStatus();
            _statusTimer.Start();
            StartRoutingCommand.NotifyCanExecuteChanged();
            StopRoutingCommand.NotifyCanExecuteChanged();
        });
    }

    private void OnRoutingStopped(object? sender, EventArgs e)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            IsRouting = false;
            SourceLevel = 0;
            _statusTimer.Stop();
            foreach (var vm in DestinationDevices)
            {
                vm.IsRouting = false;
                vm.AudioLevel = 0;
            }
            UpdateStatus();
            StartRoutingCommand.NotifyCanExecuteChanged();
            StopRoutingCommand.NotifyCanExecuteChanged();
        });
    }

    private void OnRoutingError(object? sender, Exception ex)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            HasError = true;
            StatusMessage = $"Error: {ex.Message}";
        });
    }

    private void UpdateStatus()
    {
        if (HasError) return;

        var sourceCount = SourceDevices.Count(s => s.IsSelected);
        var destCount = DestinationDevices.Count(d => d.IsSelected);
        
        if (IsRouting)
        {
            var callbacks = _routerService.CaptureCallbackCount;
            var nonSilent = _routerService.NonSilentCallbacks;
            var bytesKB = _routerService.CaptureBytesReceived / 1024;
            var hasAudio = nonSilent > 0 ? "AUDIO" : "silence";
            StatusMessage = $"Mixing {sourceCount} sources - cb:{callbacks} ({hasAudio}) {bytesKB}KB";
        }
        else if (sourceCount > 0 && destCount > 0)
        {
            StatusMessage = $"Ready - {sourceCount} source{(sourceCount != 1 ? "s" : "")}, {destCount} destination{(destCount != 1 ? "s" : "")}";
        }
        else if (sourceCount > 0)
        {
            StatusMessage = "Select destination devices";
        }
        else
        {
            StatusMessage = "Select source devices to capture";
        }
    }

    #region Profile Management

    private void RefreshProfiles()
    {
        Profiles.Clear();
        foreach (var profile in _profileService.GetAllProfiles())
        {
            Profiles.Add(profile);
        }
        
        DeleteProfileCommand.NotifyCanExecuteChanged();
        LoadProfileCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSaveProfile))]
    private void SaveProfile()
    {
        if (string.IsNullOrWhiteSpace(NewProfileName))
            return;

        var profile = CreateProfileFromCurrentState(NewProfileName.Trim());

        _profileService.SaveProfile(profile);
        NewProfileName = string.Empty;
        RefreshProfiles();
        
        // Select the newly saved profile
        SelectedProfile = Profiles.FirstOrDefault(p => p.Name == profile.Name);
        
        StatusMessage = $"Profile '{profile.Name}' saved";
    }

    private bool CanSaveProfile() => !string.IsNullOrWhiteSpace(NewProfileName) && !IsRouting;

    [RelayCommand(CanExecute = nameof(CanUpdateProfile))]
    private void UpdateProfile()
    {
        if (SelectedProfile == null)
            return;

        var profile = CreateProfileFromCurrentState(SelectedProfile.Name);
        profile.CreatedAt = SelectedProfile.CreatedAt; // Preserve original creation date

        _profileService.SaveProfile(profile);
        RefreshProfiles();
        
        // Re-select the updated profile
        SelectedProfile = Profiles.FirstOrDefault(p => p.Name == profile.Name);
        
        StatusMessage = $"Profile '{profile.Name}' updated";
    }

    private bool CanUpdateProfile() => SelectedProfile != null && !IsRouting;

    /// <summary>
    /// Creates a profile from the current device selections and volume settings
    /// </summary>
    private RoutingProfile CreateProfileFromCurrentState(string name)
    {
        var profile = new RoutingProfile
        {
            Name = name,
            SourceDeviceIds = SourceDevices
                .Where(s => s.IsSelected)
                .Select(s => s.Id)
                .ToList(),
            DestinationDeviceIds = DestinationDevices
                .Where(d => d.IsSelected)
                .Select(d => d.Id)
                .ToList(),
            MasterVolume = MasterVolume,
            LatencyMode = SelectedLatencyMode
        };

        // Save volume settings for all selected sources
        foreach (var source in SourceDevices.Where(s => s.IsSelected))
        {
            profile.SourceVolumes[source.Id] = source.Volume;
            profile.SourceMuted[source.Id] = source.IsMuted;
        }

        return profile;
    }

    partial void OnNewProfileNameChanged(string value)
    {
        SaveProfileCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanLoadProfile))]
    private void LoadProfile()
    {
        if (SelectedProfile == null)
            return;

        var missingDevices = new List<string>();
        
        // First, deselect all sources and destinations
        foreach (var source in SourceDevices)
        {
            source.IsSelected = false;
        }
        foreach (var dest in DestinationDevices)
        {
            dest.IsSelected = false;
        }

        // Load sources with volume settings
        foreach (var sourceId in SelectedProfile.SourceDeviceIds)
        {
            var sourceVm = SourceDevices.FirstOrDefault(s => s.Id == sourceId);
            if (sourceVm != null)
            {
                // Load volume settings before selecting
                if (SelectedProfile.SourceVolumes.TryGetValue(sourceId, out var volume))
                {
                    sourceVm.Volume = volume;
                }
                if (SelectedProfile.SourceMuted.TryGetValue(sourceId, out var muted))
                {
                    sourceVm.IsMuted = muted;
                }
                sourceVm.IsSelected = true;
            }
            else
            {
                missingDevices.Add($"Source: {sourceId}");
            }
        }

        // Load master volume and latency
        MasterVolume = SelectedProfile.MasterVolume;
        SelectedLatencyMode = SelectedProfile.LatencyMode;

        // Refresh destination list since sources changed
        UpdateDestinationDevices();

        // Load destinations
        foreach (var destId in SelectedProfile.DestinationDeviceIds)
        {
            var destVm = DestinationDevices.FirstOrDefault(d => d.Id == destId);
            if (destVm != null)
            {
                destVm.IsSelected = true;
            }
            else
            {
                missingDevices.Add($"Destination: {destId}");
            }
        }

        // Show message about missing devices
        if (missingDevices.Count > 0)
        {
            var message = $"Profile '{SelectedProfile.Name}' loaded with {missingDevices.Count} unavailable device(s):\n\n" +
                          string.Join("\n", missingDevices.Take(10));
            
            if (missingDevices.Count > 10)
            {
                message += $"\n... and {missingDevices.Count - 10} more";
            }
            
            message += "\n\nThe profile was NOT modified.";
            
            MessageBox.Show(message, "Some Devices Unavailable", MessageBoxButton.OK, MessageBoxImage.Information);
            StatusMessage = $"Profile loaded (with {missingDevices.Count} missing)";
        }
        else
        {
            StatusMessage = $"Profile '{SelectedProfile.Name}' loaded";
        }
    }

    private bool CanLoadProfile() => SelectedProfile != null && !IsRouting;

    partial void OnSelectedProfileChanged(RoutingProfile? value)
    {
        LoadProfileCommand.NotifyCanExecuteChanged();
        DeleteProfileCommand.NotifyCanExecuteChanged();
        UpdateProfileCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanDeleteProfile))]
    private void DeleteProfile()
    {
        if (SelectedProfile == null)
            return;

        var result = MessageBox.Show(
            $"Are you sure you want to delete the profile '{SelectedProfile.Name}'?",
            "Delete Profile",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
        {
            var profileName = SelectedProfile.Name;
            _profileService.DeleteProfile(profileName);
            SelectedProfile = null;
            RefreshProfiles();
            StatusMessage = $"Profile '{profileName}' deleted";
        }
    }

    private bool CanDeleteProfile() => SelectedProfile != null && !IsRouting;

    #endregion

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _statusTimer.Stop();
        _routerService.Dispose();
        _deviceService.Dispose();

        GC.SuppressFinalize(this);
    }
}
