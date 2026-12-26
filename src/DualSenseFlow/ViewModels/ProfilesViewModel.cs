using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
    private readonly IpcClientService _ipc;

    public ObservableCollection<ProfileListItem> Profiles { get; } = [];

    [ObservableProperty] private ProfileListItem? _selectedItem;
    [ObservableProperty] private string _newProfileName = string.Empty;
    [ObservableProperty] private string _editProfileName = string.Empty;
    [ObservableProperty] private string _editProfileDescription = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public ProfilesViewModel(IpcClientService ipc)
    {
        _ipc = ipc;
        RefreshList();
    }

    public void RefreshList()
    {
        string activeId = _ipc.ActiveProfile.Id;
        string? previousSelectedId = SelectedItem?.Id;

        Profiles.Clear();
        foreach (var p in _ipc.Profiles)
        {
            string emuLabel = DualSenseFlow.Core.Models.ControllerCatalog.GetDescriptor(p.EmulationTarget).ShortBadge;
            string badges = $"RGB: {p.Lighting.Mode}  •  Emu: {emuLabel}  •  L2: {p.LeftTrigger.Mode} / R2: {p.RightTrigger.Mode}";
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

    partial void OnSelectedItemChanged(ProfileListItem? value) => SyncEditorFromSelected();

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

        _ipc.SwitchProfile(target.Id);
        StatusMessage = $"Switched to profile \"{target.Name}\".";
        RefreshList();
    }

    [RelayCommand]
    private void CreateProfile()
    {
        string name = string.IsNullOrWhiteSpace(NewProfileName)
            ? $"Custom Profile {Profiles.Count + 1}"
            : NewProfileName.Trim();

        _ipc.CreateProfile(name);
        NewProfileName = string.Empty;
        StatusMessage = $"Created & activated \"{name}\".";
        RefreshList();
    }

    [RelayCommand]
    private void DuplicateSelected()
    {
        if (SelectedItem is null) return;
        string srcName = SelectedItem.Name;
        _ipc.DuplicateProfile(SelectedItem.Id);
        StatusMessage = $"Duplicated \"{srcName}\".";
        RefreshList();
    }

    [RelayCommand]
    private void SaveProfileMetadata()
    {
        if (SelectedItem is null) return;
        _ipc.SaveProfileMetadata(SelectedItem.Id, EditProfileName, EditProfileDescription);
        StatusMessage = $"Saved profile \"{EditProfileName}\".";
        RefreshList();
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedItem is null) return;
        if (_ipc.Profiles.Count <= 1)
        {
            StatusMessage = "At least one profile must remain.";
            return;
        }

        string name = SelectedItem.Name;
        _ipc.DeleteProfile(SelectedItem.Id);
        StatusMessage = $"Deleted profile \"{name}\".";
        RefreshList();
    }

    [RelayCommand]
    private void ResetBuiltInProfiles()
    {
        _ipc.ResetBuiltInProfiles();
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
                FileName = _ipc.StorageDirectory,
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
    }
}
