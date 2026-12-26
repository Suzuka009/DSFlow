using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public sealed class ProfileListItem
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public bool IsBuiltIn { get; init; }
    public string SummaryBadges { get; init; } = string.Empty;
}

public sealed partial class ProfilesViewModel : ObservableObject
{
    private readonly ControllerCoordinatorService _coordinator;

    public ObservableCollection<ProfileListItem> Profiles { get; } = [];

    [ObservableProperty] private ProfileListItem? _selectedItem;
    [ObservableProperty] private string _newProfileName = string.Empty;
    [ObservableProperty] private string _editProfileName = string.Empty;
    [ObservableProperty] private string _editProfileDescription = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public ProfilesViewModel(ControllerCoordinatorService coordinator)
    {
        _coordinator = coordinator;
        RefreshList();
    }

    public void RefreshList()
    {
        string activeId = _coordinator.ActiveProfile.Id;
        string? previousSelectedId = SelectedItem?.Id;

        Profiles.Clear();
        foreach (var p in _coordinator.ProfileStorage.Profiles)
        {
            string badges = $"RGB: {p.Lighting.Mode}  •  Emu: {p.EmulationMode}  •  L2: {p.LeftTrigger.Mode} / R2: {p.RightTrigger.Mode}";
            Profiles.Add(new ProfileListItem
            {
                Id = p.Id,
                Name = p.Name,
                Description = p.Description,
                IsActive = p.Id == activeId,
                IsBuiltIn = p.IsBuiltIn,
                SummaryBadges = badges
            });
        }

        SelectedItem = Profiles.FirstOrDefault(x => x.Id == previousSelectedId)
                       ?? Profiles.FirstOrDefault(x => x.IsActive)
                       ?? Profiles.FirstOrDefault();

        SyncEditorFromSelected();
    }

    partial void OnSelectedItemChanged(ProfileListItem? value)
    {
        SyncEditorFromSelected();
    }

    private void SyncEditorFromSelected()
    {
        if (SelectedItem is null)
            return;

        EditProfileName = SelectedItem.Name;
        EditProfileDescription = SelectedItem.Description;
    }

    [RelayCommand]
    private void ActivateProfile(ProfileListItem? item)
    {
        var target = item ?? SelectedItem;
        if (target is null) return;

        _coordinator.SwitchProfile(target.Id);
        StatusMessage = $"Switched to profile \"{target.Name}\".";
        RefreshList();
    }

    [RelayCommand]
    private void CreateProfile()
    {
        string name = string.IsNullOrWhiteSpace(NewProfileName)
            ? $"Custom Profile {Profiles.Count + 1}"
            : NewProfileName.Trim();

        var created = _coordinator.ProfileStorage.CreateNewProfile(name);
        NewProfileName = string.Empty;
        _coordinator.SwitchProfile(created.Id);
        StatusMessage = $"Created & activated \"{created.Name}\".";
        RefreshList();
    }

    [RelayCommand]
    private void DuplicateSelected()
    {
        if (SelectedItem is null) return;
        var source = _coordinator.ProfileStorage.Profiles.FirstOrDefault(p => p.Id == SelectedItem.Id);
        if (source is null) return;

        var copy = _coordinator.ProfileStorage.DuplicateProfile(source);
        _coordinator.SwitchProfile(copy.Id);
        StatusMessage = $"Duplicated \"{source.Name}\" as \"{copy.Name}\".";
        RefreshList();
    }

    [RelayCommand]
    private void SaveProfileMetadata()
    {
        if (SelectedItem is null) return;
        var target = _coordinator.ProfileStorage.Profiles.FirstOrDefault(p => p.Id == SelectedItem.Id);
        if (target is null) return;

        if (!string.IsNullOrWhiteSpace(EditProfileName))
            target.Name = EditProfileName.Trim();
        target.Description = EditProfileDescription.Trim();

        _coordinator.ProfileStorage.SaveProfile(target);
        StatusMessage = $"Saved profile \"{target.Name}\".";
        RefreshList();
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedItem is null) return;
        if (_coordinator.ProfileStorage.Profiles.Count <= 1)
        {
            StatusMessage = "At least one profile must remain.";
            return;
        }

        string name = SelectedItem.Name;
        if (_coordinator.ProfileStorage.DeleteProfile(SelectedItem.Id))
        {
            _coordinator.ApplyActiveProfileToHardware();
            StatusMessage = $"Deleted profile \"{name}\".";
            RefreshList();
        }
    }

    [RelayCommand]
    private void ResetBuiltInProfiles()
    {
        _coordinator.ProfileStorage.ResetBuiltInDefaults();
        _coordinator.ApplyActiveProfileToHardware();
        StatusMessage = "Restored built-in profiles and switched to Default (Rainbow Flow).";
        RefreshList();
    }

    [RelayCommand]
    private void OpenProfilesFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _coordinator.ProfileStorage.StorageDirectory,
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
    }
}
