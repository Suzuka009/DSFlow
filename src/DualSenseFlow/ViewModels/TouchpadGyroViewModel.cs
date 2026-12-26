using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public sealed partial class TouchpadGyroViewModel : ObservableObject
{
    private readonly ControllerCoordinatorService _coordinator;
    private bool _isLoading;

    public IReadOnlyList<GyroOutputMode> AvailableGyroModes { get; } = Enum.GetValues<GyroOutputMode>();
    public IReadOnlyList<GyroActivationMode> AvailableGyroActivations { get; } = Enum.GetValues<GyroActivationMode>();

    // Touchpad Mouse settings
    [ObservableProperty] private bool _enableTouchpadMouse;
    [ObservableProperty] private double _touchpadSensitivity = 1.0;
    [ObservableProperty] private bool _tapToClick = true;
    [ObservableProperty] private bool _twoFingerTapRightClick = true;
    [ObservableProperty] private bool _rightSideClickRightButton = true;
    [ObservableProperty] private bool _twoFingerScroll = true;
    [ObservableProperty] private double _scrollSensitivity = 1.0;
    [ObservableProperty] private bool _invertScroll;

    // Gyro settings
    [ObservableProperty] private GyroOutputMode _gyroOutputMode = GyroOutputMode.Off;
    [ObservableProperty] private GyroActivationMode _gyroActivationMode = GyroActivationMode.HoldL2;
    [ObservableProperty] private double _gyroSensitivityX = 1.0;
    [ObservableProperty] private double _gyroSensitivityY = 1.0;
    [ObservableProperty] private double _gyroDeadzoneDps = 2.0;
    [ObservableProperty] private bool _invertGyroX;
    [ObservableProperty] private bool _invertGyroY;
    [ObservableProperty] private int _l2ActivationThreshold = 40;

    // Live IMU telemetry
    [ObservableProperty] private string _gyroPitchText = "0.0 °/s";
    [ObservableProperty] private string _gyroYawText = "0.0 °/s";
    [ObservableProperty] private string _gyroRollText = "0.0 °/s";
    [ObservableProperty] private string _accelXText = "0.00 g";
    [ObservableProperty] private string _accelYText = "0.00 g";
    [ObservableProperty] private string _accelZText = "0.00 g";
    [ObservableProperty] private bool _isGyroActiveNow;
    [ObservableProperty] private string _calibrationStatusText = "Factory Calibration Loaded";

    public TouchpadGyroViewModel(ControllerCoordinatorService coordinator)
    {
        _coordinator = coordinator;
        _coordinator.HidService.GyroCalibrationCompleted += () =>
        {
            CalibrationStatusText = "Zero-Bias Calibration Complete";
        };
        LoadFromActiveProfile();
    }

    public void LoadFromActiveProfile()
    {
        _isLoading = true;
        try
        {
            var t = _coordinator.ActiveProfile.Touchpad;
            EnableTouchpadMouse = t.EnableTouchpadMouse;
            TouchpadSensitivity = t.Sensitivity;
            TapToClick = t.TapToClick;
            TwoFingerTapRightClick = t.TwoFingerTapRightClick;
            RightSideClickRightButton = t.RightSideClickRightButton;
            TwoFingerScroll = t.TwoFingerScroll;
            ScrollSensitivity = t.ScrollSensitivity;
            InvertScroll = t.InvertScroll;

            var g = _coordinator.ActiveProfile.Gyro;
            GyroOutputMode = g.OutputMode;
            GyroActivationMode = g.ActivationMode;
            GyroSensitivityX = g.SensitivityX;
            GyroSensitivityY = g.SensitivityY;
            GyroDeadzoneDps = g.DeadzoneDps;
            InvertGyroX = g.InvertX;
            InvertGyroY = g.InvertY;
            L2ActivationThreshold = g.L2ActivationThreshold;
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void RefreshTelemetry()
    {
        var input = _coordinator.HidService.LatestInput;
        GyroPitchText = $"{input.GyroPitchDps:+0.0;-0.0;0.0} °/s";
        GyroYawText = $"{input.GyroYawDps:+0.0;-0.0;0.0} °/s";
        GyroRollText = $"{input.GyroRollDps:+0.0;-0.0;0.0} °/s";
        AccelXText = $"{input.AccelXG:+0.00;-0.00;0.00} g";
        AccelYText = $"{input.AccelYG:+0.00;-0.00;0.00} g";
        AccelZText = $"{input.AccelZG:+0.00;-0.00;0.00} g";
        IsGyroActiveNow = _coordinator.TouchpadGyro.IsGyroAimActive;

        if (_coordinator.HidService.IsCalibratingGyro)
        {
            CalibrationStatusText = "Hold controller completely still — sampling...";
        }
    }

    private void SaveTouchpad()
    {
        if (_isLoading) return;
        var t = _coordinator.ActiveProfile.Touchpad;
        t.EnableTouchpadMouse = EnableTouchpadMouse;
        t.Sensitivity = TouchpadSensitivity;
        t.TapToClick = TapToClick;
        t.TwoFingerTapRightClick = TwoFingerTapRightClick;
        t.RightSideClickRightButton = RightSideClickRightButton;
        t.TwoFingerScroll = TwoFingerScroll;
        t.ScrollSensitivity = ScrollSensitivity;
        t.InvertScroll = InvertScroll;
        _coordinator.SaveActiveProfile();
    }

    private void SaveGyro()
    {
        if (_isLoading) return;
        var g = _coordinator.ActiveProfile.Gyro;
        g.OutputMode = GyroOutputMode;
        g.ActivationMode = GyroActivationMode;
        g.SensitivityX = GyroSensitivityX;
        g.SensitivityY = GyroSensitivityY;
        g.DeadzoneDps = GyroDeadzoneDps;
        g.InvertX = InvertGyroX;
        g.InvertY = InvertGyroY;
        g.L2ActivationThreshold = L2ActivationThreshold;
        _coordinator.SaveActiveProfile();
    }

    partial void OnEnableTouchpadMouseChanged(bool value) => SaveTouchpad();
    partial void OnTouchpadSensitivityChanged(double value) => SaveTouchpad();
    partial void OnTapToClickChanged(bool value) => SaveTouchpad();
    partial void OnTwoFingerTapRightClickChanged(bool value) => SaveTouchpad();
    partial void OnRightSideClickRightButtonChanged(bool value) => SaveTouchpad();
    partial void OnTwoFingerScrollChanged(bool value) => SaveTouchpad();
    partial void OnScrollSensitivityChanged(double value) => SaveTouchpad();
    partial void OnInvertScrollChanged(bool value) => SaveTouchpad();

    partial void OnGyroOutputModeChanged(GyroOutputMode value) => SaveGyro();
    partial void OnGyroActivationModeChanged(GyroActivationMode value) => SaveGyro();
    partial void OnGyroSensitivityXChanged(double value) => SaveGyro();
    partial void OnGyroSensitivityYChanged(double value) => SaveGyro();
    partial void OnGyroDeadzoneDpsChanged(double value) => SaveGyro();
    partial void OnInvertGyroXChanged(bool value) => SaveGyro();
    partial void OnInvertGyroYChanged(bool value) => SaveGyro();
    partial void OnL2ActivationThresholdChanged(int value) => SaveGyro();

    [RelayCommand]
    private void RecalibrateGyroZero()
    {
        if (!_coordinator.HidService.IsConnected)
        {
            CalibrationStatusText = "Connect controller first to calibrate.";
            return;
        }
        CalibrationStatusText = "Hold controller completely still — sampling...";
        _coordinator.HidService.BeginGyroZeroCalibration(120);
    }
}
