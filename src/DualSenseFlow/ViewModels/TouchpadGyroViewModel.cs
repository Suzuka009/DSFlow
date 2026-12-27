using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public sealed record GyroActivationOption(GyroActivationMode Mode, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class TouchpadGyroViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;
    private readonly StickDriftTracker _leftDriftTracker = new();
    private readonly StickDriftTracker _rightDriftTracker = new();

    private bool _isLoading;
    private bool _wasCalibrating;
    private int _lastSelectedSlot = -1;
    private string _lastSelectedDeviceId = string.Empty;
    private ControllerFamily _lastAdaptedFamily = ControllerFamily.Unknown;

    public IReadOnlyList<GyroOutputMode> AvailableGyroModes { get; } = Enum.GetValues<GyroOutputMode>();
    public ObservableCollection<GyroActivationOption> AvailableGyroActivationOptions { get; } = [];

    // Context-aware hardware visibility & adaptive page headers
    [ObservableProperty] private bool _showTouchpadSection = true;
    [ObservableProperty] private bool _showGyroSection = true;
    [ObservableProperty] private string _pageTitle = "Motion, Touchpad & Stick Diagnostics";
    [ObservableProperty] private string _pageSubtitle = "Precision Analog Stick Drift & Circularity Tester, live 6-axis IMU gyro aiming, and capacitive touchpad mouse controls.";
    [ObservableProperty] private string _activeControllerBadge = "No Controller Connected";
    [ObservableProperty] private string _activationTriggerTooltip = "Activate gyro aiming Always On, while holding L2/L1, or while touching the touchpad";

    [ObservableProperty] private bool _enableTouchpadMouse;
    [ObservableProperty] private double _touchpadSensitivity = 1.0;
    [ObservableProperty] private bool _tapToClick = true;
    [ObservableProperty] private bool _twoFingerTapRightClick = true;
    [ObservableProperty] private bool _rightSideClickRightButton = true;
    [ObservableProperty] private bool _twoFingerScroll = true;
    [ObservableProperty] private double _scrollSensitivity = 1.0;
    [ObservableProperty] private bool _invertScroll;

    [ObservableProperty] private GyroOutputMode _gyroOutputMode = GyroOutputMode.Off;
    [ObservableProperty] private GyroActivationMode _gyroActivationMode = GyroActivationMode.HoldL2;
    [ObservableProperty] private GyroActivationOption? _selectedGyroActivationOption;
    [ObservableProperty] private double _gyroSensitivityX = 1.0;
    [ObservableProperty] private double _gyroSensitivityY = 1.0;
    [ObservableProperty] private double _gyroDeadzoneDps = 2.0;
    [ObservableProperty] private bool _invertGyroX;
    [ObservableProperty] private bool _invertGyroY;
    [ObservableProperty] private int _l2ActivationThreshold = 40;

    [ObservableProperty] private string _gyroPitchText = "0.0 °/s";
    [ObservableProperty] private string _gyroYawText = "0.0 °/s";
    [ObservableProperty] private string _gyroRollText = "0.0 °/s";
    [ObservableProperty] private string _accelXText = "0.00 g";
    [ObservableProperty] private string _accelYText = "0.00 g";
    [ObservableProperty] private string _accelZText = "0.00 g";
    [ObservableProperty] private bool _isGyroActiveNow;
    [ObservableProperty] private string _calibrationStatusText = "Factory Calibration Loaded";

    // Analog Stick & Drift Tester + Circularity Test
    [ObservableProperty] private double _leftNormX;
    [ObservableProperty] private double _leftNormY;
    [ObservableProperty] private double _rightNormX;
    [ObservableProperty] private double _rightNormY;
    [ObservableProperty] private double _leftDeadzone = 0.08;
    [ObservableProperty] private double _rightDeadzone = 0.08;

    [ObservableProperty] private string _leftPrecisionText = "LX: +0.000   LY: +0.000";
    [ObservableProperty] private string _rightPrecisionText = "RX: +0.000   RY: +0.000";
    [ObservableProperty] private string _leftDriftPercentText = "0.0% offset";
    [ObservableProperty] private string _rightDriftPercentText = "0.0% offset";
    [ObservableProperty] private string _leftHealthBadge = "Healthy";
    [ObservableProperty] private string _rightHealthBadge = "Healthy";
    [ObservableProperty] private StickHealthStatus _leftHealthStatus = StickHealthStatus.Healthy;
    [ObservableProperty] private StickHealthStatus _rightHealthStatus = StickHealthStatus.Healthy;

    [ObservableProperty] private bool _isCircularityTestEnabled;
    [ObservableProperty] private string _leftCircularityText = "0.0% avg error";
    [ObservableProperty] private string _rightCircularityText = "0.0% avg error";
    [ObservableProperty] private int _circularityTick;
    [ObservableProperty] private string _autoDeadzoneFeedback = "Leave sticks untouched for 1 second to evaluate resting drift, or click Auto-Set Deadzone.";

    public double[] LeftCircularitySectors { get; } = new double[StickDiagnosticsMath.CircularitySectorCount];
    public double[] RightCircularitySectors { get; } = new double[StickDiagnosticsMath.CircularitySectorCount];

    public TouchpadGyroViewModel(IpcClientService ipc)
    {
        _ipc = ipc;
        RebuildActivationOptions(ControllerFamily.PlayStation);
        LoadFromActiveProfile();
    }

    public void LoadFromActiveProfile()
    {
        _isLoading = true;
        try
        {
            var t = _ipc.ActiveProfile.Touchpad;
            EnableTouchpadMouse = t.EnableTouchpadMouse;
            TouchpadSensitivity = t.Sensitivity;
            TapToClick = t.TapToClick;
            TwoFingerTapRightClick = t.TwoFingerTapRightClick;
            RightSideClickRightButton = t.RightSideClickRightButton;
            TwoFingerScroll = t.TwoFingerScroll;
            ScrollSensitivity = t.ScrollSensitivity;
            InvertScroll = t.InvertScroll;

            var g = _ipc.ActiveProfile.Gyro;
            GyroOutputMode = g.OutputMode;
            GyroActivationMode = g.ActivationMode;
            SelectedGyroActivationOption = AvailableGyroActivationOptions.FirstOrDefault(o => o.Mode == g.ActivationMode)
                                           ?? AvailableGyroActivationOptions.FirstOrDefault();
            GyroSensitivityX = g.SensitivityX;
            GyroSensitivityY = g.SensitivityY;
            GyroDeadzoneDps = g.DeadzoneDps;
            InvertGyroX = g.InvertX;
            InvertGyroY = g.InvertY;
            L2ActivationThreshold = g.L2ActivationThreshold;

            LeftDeadzone = _ipc.ActiveProfile.Sticks.LeftDeadzone;
            RightDeadzone = _ipc.ActiveProfile.Sticks.RightDeadzone;
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void RefreshTelemetry()
    {
        var t = _ipc.Telemetry;
        var conn = t.Connection;
        var activeSlot = t.Players?.FirstOrDefault(p => p.SlotNumber == t.SelectedPlayerSlot && p.IsConnected)
                         ?? t.Players?.FirstOrDefault(p => p.IsConnected);

        int currentSlotNum = activeSlot?.SlotNumber ?? t.SelectedPlayerSlot;
        string currentDevId = activeSlot?.DeviceId ?? conn.DevicePath ?? string.Empty;

        // STRICT PER-PLAYER ISOLATION: Instantly reset cached drift trackers & circularity paths on player switch!
        if (currentSlotNum != _lastSelectedSlot || !string.Equals(currentDevId, _lastSelectedDeviceId, StringComparison.OrdinalIgnoreCase))
        {
            _lastSelectedSlot = currentSlotNum;
            _lastSelectedDeviceId = currentDevId;
            _leftDriftTracker.Reset();
            _rightDriftTracker.Reset();
            Array.Clear(LeftCircularitySectors);
            Array.Clear(RightCircularitySectors);
            LeftCircularityText = "0.0% avg error";
            RightCircularityText = "0.0% avg error";
            CircularityTick++;
        }

        if (conn.IsConnected && conn.HardwareType != ControllerHardwareType.None)
        {
            var caps = ControllerCatalog.ForHardware(conn.HardwareType);
            ShowTouchpadSection = caps.HasTouchpad;
            ShowGyroSection = caps.HasGyro;
            ActiveControllerBadge = $"Player {currentSlotNum} • {conn.ControllerName}";

            if (_lastAdaptedFamily != conn.Family)
            {
                _lastAdaptedFamily = conn.Family;
                AdaptPageForFamily(conn.Family);
            }
        }
        else
        {
            ShowTouchpadSection = true;
            ShowGyroSection = true;
            ActiveControllerBadge = "No Controller Connected";
            if (_lastAdaptedFamily != ControllerFamily.PlayStation)
            {
                _lastAdaptedFamily = ControllerFamily.PlayStation;
                AdaptPageForFamily(ControllerFamily.PlayStation);
            }
        }

        // Strict active-slot live input (neutral when disconnected)
        var input = activeSlot is not null && activeSlot.IsConnected
            ? activeSlot.Input
            : (conn.IsConnected ? t.Input : DualSenseInputState.Neutral);

        GyroPitchText = $"{input.GyroPitchDps:+0.0;-0.0;0.0} °/s";
        GyroYawText = $"{input.GyroYawDps:+0.0;-0.0;0.0} °/s";
        GyroRollText = $"{input.GyroRollDps:+0.0;-0.0;0.0} °/s";
        AccelXText = $"{input.AccelXG:+0.00;-0.00;0.00} g";
        AccelYText = $"{input.AccelYG:+0.00;-0.00;0.00} g";
        AccelZText = $"{input.AccelZG:+0.00;-0.00;0.00} g";
        IsGyroActiveNow = t.IsGyroAimActive;

        if (t.IsCalibratingGyro)
        {
            _wasCalibrating = true;
            CalibrationStatusText = "Hold controller completely still — sampling...";
        }
        else if (_wasCalibrating)
        {
            _wasCalibrating = false;
            CalibrationStatusText = "Zero-Bias Calibration Complete";
        }

        // Analog Stick & Idle-Only Stick Drift Diagnostics
        LeftDeadzone = _ipc.ActiveProfile.Sticks.LeftDeadzone;
        RightDeadzone = _ipc.ActiveProfile.Sticks.RightDeadzone;

        long nowMs = Environment.TickCount64;
        var leftReport = _leftDriftTracker.Update(input.LeftStickX, input.LeftStickY, LeftDeadzone, nowMs, IsCircularityTestEnabled);
        var rightReport = _rightDriftTracker.Update(input.RightStickX, input.RightStickY, RightDeadzone, nowMs, IsCircularityTestEnabled);

        LeftNormX = leftReport.NormalizedX;
        LeftNormY = leftReport.NormalizedY;
        RightNormX = rightReport.NormalizedX;
        RightNormY = rightReport.NormalizedY;

        LeftPrecisionText = $"LX: {leftReport.NormalizedX:+0.000;-0.000;0.000}   LY: {leftReport.NormalizedY:+0.000;-0.000;0.000}";
        RightPrecisionText = $"RX: {rightReport.NormalizedX:+0.000;-0.000;0.000}   RY: {rightReport.NormalizedY:+0.000;-0.000;0.000}";
        LeftDriftPercentText = leftReport.Health == StickHealthStatus.ActiveMoving
            ? $"{leftReport.DriftPercent:0.0}% deflection (moving)"
            : $"{leftReport.DriftPercent:0.0}% resting offset";
        RightDriftPercentText = rightReport.Health == StickHealthStatus.ActiveMoving
            ? $"{rightReport.DriftPercent:0.0}% deflection (moving)"
            : $"{rightReport.DriftPercent:0.0}% resting offset";

        LeftHealthStatus = leftReport.Health;
        RightHealthStatus = rightReport.Health;
        LeftHealthBadge = FormatHealthBadge(leftReport.Health);
        RightHealthBadge = FormatHealthBadge(rightReport.Health);

        if (IsCircularityTestEnabled)
        {
            StickDiagnosticsMath.RecordCircularitySample(LeftCircularitySectors, LeftNormX, LeftNormY);
            StickDiagnosticsMath.RecordCircularitySample(RightCircularitySectors, RightNormX, RightNormY);

            var (lErr, lCnt) = StickDiagnosticsMath.ComputeCircularityError(LeftCircularitySectors);
            var (rErr, rCnt) = StickDiagnosticsMath.ComputeCircularityError(RightCircularitySectors);

            LeftCircularityText = lCnt > 0 ? $"{lErr:0.0}% avg error ({lCnt * 5}° swept)" : "Rotate L stick 360°...";
            RightCircularityText = rCnt > 0 ? $"{rErr:0.0}% avg error ({rCnt * 5}° swept)" : "Rotate R stick 360°...";
            CircularityTick++;
        }
    }

    private void AdaptPageForFamily(ControllerFamily family)
    {
        switch (family)
        {
            case ControllerFamily.NintendoSwitch:
                PageTitle = "Motion & Stick Diagnostics";
                PageSubtitle = "Precision Analog Stick Drift & Circularity Tester plus live Nintendo Switch 6-axis IMU gyro aiming.";
                ActivationTriggerTooltip = "Activate Switch gyro aiming Always On, while holding ZL, or while holding L";
                break;
            case ControllerFamily.Xbox:
                PageTitle = "Analog Stick Diagnostics";
                PageSubtitle = "Precision Analog Stick Drift & Circularity Tester with one-click Auto-Set Deadzone calibration.";
                ActivationTriggerTooltip = "Gyro aiming is available on PlayStation and Nintendo Switch controllers";
                break;
            default:
                PageTitle = "Motion, Touchpad & Stick Diagnostics";
                PageSubtitle = "Precision Analog Stick Drift & Circularity Tester, live 6-axis IMU gyro aiming, and capacitive touchpad mouse controls.";
                ActivationTriggerTooltip = "Activate gyro aiming Always On, while holding L2/L1, or while touching the touchpad";
                break;
        }

        RebuildActivationOptions(family);
    }

    private void RebuildActivationOptions(ControllerFamily family)
    {
        _isLoading = true;
        try
        {
            AvailableGyroActivationOptions.Clear();
            if (family == ControllerFamily.NintendoSwitch)
            {
                AvailableGyroActivationOptions.Add(new GyroActivationOption(GyroActivationMode.AlwaysOn, "Always On"));
                AvailableGyroActivationOptions.Add(new GyroActivationOption(GyroActivationMode.HoldL2, "Hold ZL"));
                AvailableGyroActivationOptions.Add(new GyroActivationOption(GyroActivationMode.HoldL1, "Hold L"));
            }
            else
            {
                AvailableGyroActivationOptions.Add(new GyroActivationOption(GyroActivationMode.AlwaysOn, "Always On"));
                AvailableGyroActivationOptions.Add(new GyroActivationOption(GyroActivationMode.HoldL2, "Hold L2"));
                AvailableGyroActivationOptions.Add(new GyroActivationOption(GyroActivationMode.HoldL1, "Hold L1"));
                AvailableGyroActivationOptions.Add(new GyroActivationOption(GyroActivationMode.TouchpadTouch, "Touchpad Touch"));
            }

            SelectedGyroActivationOption = AvailableGyroActivationOptions.FirstOrDefault(o => o.Mode == GyroActivationMode)
                                           ?? AvailableGyroActivationOptions.FirstOrDefault();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private static string FormatHealthBadge(StickHealthStatus status) => status switch
    {
        StickHealthStatus.Healthy => "Healthy",
        StickHealthStatus.ActiveMoving => "Active / Moving",
        StickHealthStatus.MinorDrift => "Minor Offset (Masked)",
        _ => "Stick Drift Detected"
    };

    [RelayCommand]
    private void ResetCircularityTest()
    {
        Array.Clear(LeftCircularitySectors);
        Array.Clear(RightCircularitySectors);
        LeftCircularityText = "0.0% avg error";
        RightCircularityText = "0.0% avg error";
        CircularityTick++;
    }

    [RelayCommand]
    private void AutoSetDeadzones()
    {
        var activeSlot = _ipc.Telemetry.Players?.FirstOrDefault(p => p.SlotNumber == _ipc.Telemetry.SelectedPlayerSlot && p.IsConnected);
        if (activeSlot is null && !_ipc.Telemetry.Connection.IsConnected)
        {
            AutoDeadzoneFeedback = "Connect a controller first, then let go of both sticks.";
            return;
        }
        var input = activeSlot?.Input ?? _ipc.Telemetry.Input;
        var l = StickDiagnosticsMath.EvaluateRestingDrift(input.LeftStickX, input.LeftStickY, LeftDeadzone);
        var r = StickDiagnosticsMath.EvaluateRestingDrift(input.RightStickX, input.RightStickY, RightDeadzone);

        _ipc.ActiveProfile.Sticks.LeftDeadzone = l.RecommendedDeadzone;
        _ipc.ActiveProfile.Sticks.RightDeadzone = r.RecommendedDeadzone;
        LeftDeadzone = l.RecommendedDeadzone;
        RightDeadzone = r.RecommendedDeadzone;
        _ipc.PushActiveProfile();

        AutoDeadzoneFeedback = $"Auto-calibrated deadzones: Left {l.RecommendedDeadzone:P0} • Right {r.RecommendedDeadzone:P0} (saved to profile).";
    }

    private void SaveTouchpad()
    {
        if (_isLoading) return;
        var t = _ipc.ActiveProfile.Touchpad;
        t.EnableTouchpadMouse = EnableTouchpadMouse;
        t.Sensitivity = TouchpadSensitivity;
        t.TapToClick = TapToClick;
        t.TwoFingerTapRightClick = TwoFingerTapRightClick;
        t.RightSideClickRightButton = RightSideClickRightButton;
        t.TwoFingerScroll = TwoFingerScroll;
        t.ScrollSensitivity = ScrollSensitivity;
        t.InvertScroll = InvertScroll;
        _ipc.PushActiveProfile();
    }

    private void SaveGyro()
    {
        if (_isLoading) return;
        var g = _ipc.ActiveProfile.Gyro;
        g.OutputMode = GyroOutputMode;
        g.ActivationMode = GyroActivationMode;
        g.SensitivityX = GyroSensitivityX;
        g.SensitivityY = GyroSensitivityY;
        g.DeadzoneDps = GyroDeadzoneDps;
        g.InvertX = InvertGyroX;
        g.InvertY = InvertGyroY;
        g.L2ActivationThreshold = L2ActivationThreshold;
        _ipc.PushActiveProfile();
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
    partial void OnSelectedGyroActivationOptionChanged(GyroActivationOption? value)
    {
        if (value is null || _isLoading) return;
        GyroActivationMode = value.Mode;
        SaveGyro();
    }
    partial void OnGyroSensitivityXChanged(double value) => SaveGyro();
    partial void OnGyroSensitivityYChanged(double value) => SaveGyro();
    partial void OnGyroDeadzoneDpsChanged(double value) => SaveGyro();
    partial void OnInvertGyroXChanged(bool value) => SaveGyro();
    partial void OnInvertGyroYChanged(bool value) => SaveGyro();
    partial void OnL2ActivationThresholdChanged(int value) => SaveGyro();

    [RelayCommand]
    private void RecalibrateGyroZero()
    {
        if (!_ipc.Telemetry.Connection.IsConnected)
        {
            CalibrationStatusText = "Connect controller first to calibrate.";
            return;
        }
        CalibrationStatusText = "Hold controller completely still — sampling...";
        _ipc.BeginGyroCalibration();
    }
}
