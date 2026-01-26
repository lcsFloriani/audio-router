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
    private bool _disposed;

    public ObservableCollection<AudioDevice> SourceDevices { get; } = new();
    public ObservableCollection<AudioDeviceViewModel> DestinationDevices { get; } = new();

    [ObservableProperty]
    private AudioDevice? _selectedSourceDevice;

    [ObservableProperty]
    private bool _isRouting;

    [ObservableProperty]
    private float _sourceLevel;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    private bool _hasError;

    public MainViewModel()
    {
        _deviceService = new AudioDeviceService();
        _routerService = new AudioRouterService(_deviceService);

        // Subscribe to device changes
        _deviceService.DevicesChanged += OnDevicesChanged;

        // Subscribe to router events
        _routerService.SourceLevelChanged += OnSourceLevelChanged;
        _routerService.OutputLevelChanged += OnOutputLevelChanged;
        _routerService.RoutingStarted += OnRoutingStarted;
        _routerService.RoutingStopped += OnRoutingStopped;
        _routerService.RoutingError += OnRoutingError;

        // Initialize devices
        RefreshDevices();
    }

    private void RefreshDevices()
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            // Update source devices
            SourceDevices.Clear();
            foreach (var device in _deviceService.OutputDevices)
            {
                SourceDevices.Add(device);
            }

            // Select default device if none selected
            if (SelectedSourceDevice == null || !SourceDevices.Contains(SelectedSourceDevice))
            {
                SelectedSourceDevice = _deviceService.GetDefaultDevice() ?? SourceDevices.FirstOrDefault();
            }

            // Update destination devices
            UpdateDestinationDevices();
        });
    }

    private void UpdateDestinationDevices()
    {
        // Keep track of currently selected destinations
        var selectedIds = DestinationDevices
            .Where(d => d.IsSelected)
            .Select(d => d.Id)
            .ToHashSet();

        DestinationDevices.Clear();

        foreach (var device in _deviceService.OutputDevices)
        {
            // Skip the source device
            if (device.Id == SelectedSourceDevice?.Id)
                continue;

            var vm = new AudioDeviceViewModel(device)
            {
                IsSelected = selectedIds.Contains(device.Id) || _routerService.IsDestination(device.Id),
                IsRouting = _routerService.IsRouting && _routerService.IsDestination(device.Id)
            };

            vm.PropertyChanged += OnDestinationPropertyChanged;
            DestinationDevices.Add(vm);
        }
    }

    partial void OnSelectedSourceDeviceChanged(AudioDevice? value)
    {
        if (value != null && !IsRouting)
        {
            _routerService.SetSourceDevice(value);
        }
        UpdateDestinationDevices();
    }

    private void OnDestinationPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AudioDeviceViewModel.IsSelected) && sender is AudioDeviceViewModel vm)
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

            UpdateStatus();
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

    private bool CanStartRouting() => !IsRouting && SelectedSourceDevice != null && 
                                       DestinationDevices.Any(d => d.IsSelected);

    [RelayCommand(CanExecute = nameof(CanStopRouting))]
    private void StopRouting()
    {
        _routerService.StopRouting();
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

        var selectedCount = DestinationDevices.Count(d => d.IsSelected);
        
        if (IsRouting)
        {
            StatusMessage = $"Routing active - {selectedCount} destination{(selectedCount != 1 ? "s" : "")}";
        }
        else if (selectedCount > 0)
        {
            StatusMessage = $"Ready - {selectedCount} destination{(selectedCount != 1 ? "s" : "")} selected";
        }
        else
        {
            StatusMessage = "Select destinations to route audio";
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _routerService.Dispose();
        _deviceService.Dispose();

        GC.SuppressFinalize(this);
    }
}
