using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Controls;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public sealed partial class SwitchColorsViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;

    [ObservableProperty] private string _bodyHex = "#0AB9E6";
    [ObservableProperty] private string _buttonsHex = "#1E1E22";
    [ObservableProperty] private string _leftGripHex = "#0AB9E6";
    [ObservableProperty] private string _rightGripHex = "#FF3C28";
    [ObservableProperty] private string _controllerName = "Nintendo Switch Controller";
    [ObservableProperty] private ControllerHardwareType _hardwareType = ControllerHardwareType.SwitchProController;
    [ObservableProperty] private string _statusMessage = "Factory colors are backed up automatically on connect.";
    [ObservableProperty] private bool _isSwitchConnected;

    private string _syncedDeviceId = string.Empty;

    public SwitchControllerColors PreviewColors => new(BodyHex, ButtonsHex, LeftGripHex, RightGripHex);

    public SwitchColorsViewModel(IpcClientService ipc)
    {
        _ipc = ipc;
        RefreshFromTelemetry();
    }

    public void RefreshFromTelemetry()
    {
        var t = _ipc.Telemetry;
        var slot = t.Players?.FirstOrDefault(p => p.SlotNumber == t.SelectedPlayerSlot && p.IsConnected)
                   ?? t.Players?.FirstOrDefault(p => p.IsConnected && p.Capabilities.HasSwitchSpiColors);

        if (slot is not null && slot.Capabilities.HasSwitchSpiColors)
        {
            // Reload when another controller is selected, so its colors aren't replaced by the previous one's
            bool newController = !IsSwitchConnected || slot.DeviceId != _syncedDeviceId;
            IsSwitchConnected = true;
            ControllerName = slot.ControllerName;
            HardwareType = slot.HardwareType;

            if (newController && slot.SwitchColors is not null)
            {
                BodyHex = slot.SwitchColors.BodyHex;
                ButtonsHex = slot.SwitchColors.ButtonsHex;
                LeftGripHex = slot.SwitchColors.LeftGripHex;
                RightGripHex = slot.SwitchColors.RightGripHex;
                OnPropertyChanged(nameof(PreviewColors));
                _syncedDeviceId = slot.DeviceId;
            }
        }
        else
        {
            IsSwitchConnected = false;
        }
    }

    partial void OnBodyHexChanged(string value) => OnPropertyChanged(nameof(PreviewColors));
    partial void OnButtonsHexChanged(string value) => OnPropertyChanged(nameof(PreviewColors));
    partial void OnLeftGripHexChanged(string value) => OnPropertyChanged(nameof(PreviewColors));
    partial void OnRightGripHexChanged(string value) => OnPropertyChanged(nameof(PreviewColors));

    [RelayCommand]
    private void PickColor(string part)
    {
        string current = part switch
        {
            "Body" => BodyHex,
            "Buttons" => ButtonsHex,
            "LeftGrip" => LeftGripHex,
            "RightGrip" => RightGripHex,
            _ => BodyHex
        };

        var dlg = new ColorPickerDialog(current, $"Pick Switch {part} Color")
        {
            Owner = Application.Current?.MainWindow
        };

        if (dlg.ShowDialog() == true)
        {
            switch (part)
            {
                case "Body": BodyHex = dlg.SelectedHex; break;
                case "Buttons": ButtonsHex = dlg.SelectedHex; break;
                case "LeftGrip": LeftGripHex = dlg.SelectedHex; break;
                case "RightGrip": RightGripHex = dlg.SelectedHex; break;
            }
        }
    }

    [RelayCommand]
    private void ApplyPreset(string presetName)
    {
        switch (presetName)
        {
            case "Neon":
                BodyHex = "#0AB9E6"; ButtonsHex = "#1E1E22"; LeftGripHex = "#0AB9E6"; RightGripHex = "#FF3C28";
                break;
            case "OledWhite":
                BodyHex = "#F0F2F5"; ButtonsHex = "#1C1E24"; LeftGripHex = "#F0F2F5"; RightGripHex = "#F0F2F5";
                break;
            case "Splatoon":
                BodyHex = "#242428"; ButtonsHex = "#E6E8EE"; LeftGripHex = "#6A38FF"; RightGripHex = "#C8FF2E";
                break;
            case "Zelda":
                BodyHex = "#D4AF37"; ButtonsHex = "#1B1B1F"; LeftGripHex = "#2E6F40"; RightGripHex = "#D4AF37";
                break;
            case "Stealth":
                BodyHex = "#23252C"; ButtonsHex = "#D8DDE6"; LeftGripHex = "#17181E"; RightGripHex = "#17181E";
                break;
        }
        StatusMessage = $"Loaded {presetName} preset — click Apply to write to SPI Flash.";
    }

    [RelayCommand]
    private void ApplyToSpiFlash()
    {
        int slot = _ipc.Telemetry.SelectedPlayerSlot;
        var (ok, msg) = _ipc.ApplySwitchColors(slot, PreviewColors);
        StatusMessage = msg;
        if (ok) _ipc.RefreshTelemetry();
    }

    [RelayCommand]
    private void ResetFactoryColors()
    {
        int slot = _ipc.Telemetry.SelectedPlayerSlot;
        var (ok, restored, msg) = _ipc.ResetSwitchColors(slot);
        if (ok)
        {
            BodyHex = restored.BodyHex;
            ButtonsHex = restored.ButtonsHex;
            LeftGripHex = restored.LeftGripHex;
            RightGripHex = restored.RightGripHex;
        }
        StatusMessage = msg;
        _ipc.RefreshTelemetry();
    }
}
