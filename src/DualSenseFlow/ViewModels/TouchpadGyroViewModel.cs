using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public sealed partial class TouchpadGyroViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;
    private bool _isLoading;
    private bool _wasCalibrating;

    public IReadOnlyList<GyroOutputMode> AvailableGyroModes { get; } = Enum.GetValues<GyroOutputMode>();
    public IReadOnlyList<GyroActivationMode> AvailableGyroActivations { get; } = Enum.GetValues<GyroActivationMode>();

    // Context-aware hardware visibility
    [ObservableProperty] private bool _showTouchpadSection = true;
    [ObservableProperty] private bool _showGyroSection = true;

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
    [ObservableProperty] private string _leftDriftPercentText = "0.0% drift";
    [ObservableProperty] private string _rightDriftPercentText = "0.0% drift";
    [ObservableProperty] private string _leftHealthBadge = "Healthy";
    [ObservableProperty] private string _rightHealthBadge = "Healthy";
    [ObservableProperty] private bool _isLeftDriftWarning;
    [ObservableProperty] private bool _isRightDriftWarning;

    [ObservableProperty] private bool _isCircularityTestEnabled;
    [ObservableProperty] private string _leftCircularityText = "0.0% avg error";
    [ObservableProperty] private string _rightCircularityText = "0.0% avg error";
    [ObservableProperty] private int _circularityTick;
    [ObservableProperty] private string _autoDeadzoneFeedback = "Leave sticks untouched and click Auto-Set Deadzone to measure & calibrate safely.";

    public double[] LeftCircularitySectors { get; } = new double[StickDiagnosticsMath.CircularitySectorCount];
    public double[] RightCircularitySectors { get; } = new double[StickDiagnosticsMath.CircularitySectorCount];

    public TouchpadGyroViewModel(IpcClientService ipc)
    {
        _ipc = ipc;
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

        if (conn.IsConnected && conn.HardwareType != ControllerHardwareType.None)
        {
            var caps = ControllerCatalog.ForHardware(conn.HardwareType);
            ShowTouchpadSection = caps.HasTouchpad;
            ShowGyroSection = caps.HasGyro;
        }
        else
        {
            ShowTouchpadSection = true;
            ShowGyroSection = true;
        }

        var input = t.Input;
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

        // Analog Stick & Drift Diagnostics
        LeftDeadzone = _ipc.ActiveProfile.Sticks.LeftDeadzone;
        RightDeadzone = _ipc.ActiveProfile.Sticks.RightDeadzone;

        var leftReport = StickDiagnosticsMath.EvaluateRestingDrift(input.LeftStickX, input.LeftStickY, LeftDeadzone);
        var rightReport = StickDiagnosticsMath.EvaluateRestingDrift(input.RightStickX, input.RightStickY, RightDeadzone);

        LeftNormX = leftReport.NormalizedX;
        LeftNormY = leftReport.NormalizedY;
        RightNormX = rightReport.NormalizedX;
        RightNormY = rightReport.NormalizedY;

        LeftPrecisionText = $"LX: {leftReport.NormalizedX:+0.000;-0.000;0.000}   LY: {leftReport.NormalizedY:+0.000;-0.000;0.000}";
        RightPrecisionText = $"RX: {rightReport.NormalizedX:+0.000;-0.000;0.000}   RY: {rightReport.NormalizedY:+0.000;-0.000;0.000}";
        LeftDriftPercentText = $"{leftReport.DriftPercent:0.0}% offset";
        RightDriftPercentText = $"{rightReport.DriftPercent:0.0}% offset";

        IsLeftDriftWarning = leftReport.Health == StickHealthStatus.DriftDetected;
        IsRightDriftWarning = rightReport.Health == StickHealthStatus.DriftDetected;
        LeftHealthBadge = leftReport.Health switch
        {
            StickHealthStatus.Healthy => "Healthy",
            StickHealthStatus.MinorDrift => "Minor Offset (Masked)",
            _ => "Stick Drift Detected"
        };
        RightHealthBadge = rightReport.Health switch
        {
            StickHealthStatus.Healthy => "Healthy",
            StickHealthStatus.MinorDrift => "Minor Offset (Masked)",
            _ => "Stick Drift Detected"
        };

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
        var input = _ipc.Telemetry.Input;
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
        if (!_ipc.Telemetry.Connection.IsConnected)
        {
            CalibrationStatusText = "Connect controller first to calibrate.";
            return;
        }
        CalibrationStatusText = "Hold controller completely still — sampling...";
        _ipc.BeginGyroCalibration();
    }
}
