using System.Windows;
using System.Windows.Input;
using DualSenseFlow.Core.Remapping;

namespace DualSenseFlow.Controls;

/// <summary>
/// Interactive key / multi-key combo / mouse button recorder dialog (ported from NovaDock's recorder).
/// Hold any key combination (e.g. Ctrl+Shift+S, Alt+Tab) and release to save,
/// or click inside the capture area with any mouse button to bind it immediately.
/// </summary>
public partial class KeyRecorderDialog : Window
{
    private readonly HashSet<string> _downTokens = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _comboTokens = [];

    public string RecordedAction { get; private set; } = string.Empty;

    public KeyRecorderDialog(string controlDisplayName)
    {
        InitializeComponent();
        TitleText.Text = $"Record action for {controlDisplayName}";
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        Key rawKey = e.Key == Key.System ? e.SystemKey : e.Key;
        string? token = MapWpfKey(rawKey);
        if (token is null)
            return;

        _downTokens.Add(token);
        if (!_comboTokens.Contains(token, StringComparer.OrdinalIgnoreCase))
            _comboTokens.Add(token);

        PreviewText.Text = RemapActionCatalog.FormatCombo(_comboTokens);
    }

    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        Key rawKey = e.Key == Key.System ? e.SystemKey : e.Key;
        string? token = MapWpfKey(rawKey);
        if (token is not null)
            _downTokens.Remove(token);

        if (_downTokens.Count == 0 && _comboTokens.Count > 0)
        {
            RecordedAction = RemapActionCatalog.FormatCombo(_comboTokens);
            DialogResult = true;
            Close();
        }
    }

    private void OnCaptureBoxMouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        string? action = e.ChangedButton switch
        {
            MouseButton.Left => "Mouse Left",
            MouseButton.Right => "Mouse Right",
            MouseButton.Middle => "Mouse Middle",
            MouseButton.XButton1 => "Mouse Back",
            MouseButton.XButton2 => "Mouse Forward",
            _ => null
        };

        if (action is not null)
        {
            RecordedAction = action;
            DialogResult = true;
            Close();
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    public static string? MapWpfKey(Key key)
    {
        if (key is >= Key.A and <= Key.Z)
            return key.ToString();

        if (key is >= Key.D0 and <= Key.D9)
            return ((char)('0' + (key - Key.D0))).ToString();

        if (key is >= Key.NumPad0 and <= Key.NumPad9)
            return $"Num{key - Key.NumPad0}";

        if (key is >= Key.F1 and <= Key.F12)
            return key.ToString();

        return key switch
        {
            Key.Space => "Space",
            Key.Enter or Key.Return => "Enter",
            Key.Tab => "Tab",
            Key.Back => "Backspace",
            Key.Escape => "Esc",
            Key.CapsLock => "CapsLock",
            Key.LeftShift or Key.RightShift => "Shift",
            Key.LeftCtrl or Key.RightCtrl => "Ctrl",
            Key.LeftAlt or Key.RightAlt => "Alt",
            Key.LWin or Key.RWin => "Win",
            Key.Up => "Up",
            Key.Down => "Down",
            Key.Left => "Left",
            Key.Right => "Right",
            Key.Insert => "Insert",
            Key.Delete => "Delete",
            Key.Home => "Home",
            Key.End => "End",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.PrintScreen or Key.Snapshot => "PrintScreen",
            Key.OemMinus => "-",
            Key.OemPlus => "=",
            Key.OemOpenBrackets => "[",
            Key.OemCloseBrackets => "]",
            Key.OemSemicolon => ";",
            Key.OemQuotes => "'",
            Key.OemComma => ",",
            Key.OemPeriod => ".",
            Key.OemQuestion => "/",
            Key.OemPipe => "\\",
            Key.OemTilde => "`",
            Key.MediaPlayPause => "Play/Pause",
            Key.MediaNextTrack => "Next Track",
            Key.MediaPreviousTrack => "Prev Track",
            Key.VolumeUp => "Volume Up",
            Key.VolumeDown => "Volume Down",
            Key.VolumeMute => "Mute",
            _ => null
        };
    }
}
