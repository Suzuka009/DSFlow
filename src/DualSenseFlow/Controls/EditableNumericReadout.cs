using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DualSenseFlow.Controls;

/// <summary>
/// Inline editable numeric readout designed to sit cleanly next to every Slider.
/// Renders as crisp monospace text by default; clicking converts it into a focused TextBox,
/// validates and clamps input to [Minimum, Maximum], and applies immediately on Enter or focus loss.
/// </summary>
public sealed class EditableNumericReadout : ContentControl
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(EditableNumericReadout),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDisplayPropertyChanged));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(EditableNumericReadout),
        new PropertyMetadata(0.0));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(EditableNumericReadout),
        new PropertyMetadata(100.0));

    public static readonly DependencyProperty FormatStringProperty = DependencyProperty.Register(
        nameof(FormatString), typeof(string), typeof(EditableNumericReadout),
        new PropertyMetadata("0", OnDisplayPropertyChanged));

    public static readonly DependencyProperty SuffixProperty = DependencyProperty.Register(
        nameof(Suffix), typeof(string), typeof(EditableNumericReadout),
        new PropertyMetadata(string.Empty, OnDisplayPropertyChanged));

    public static readonly DependencyProperty DisplayMultiplierProperty = DependencyProperty.Register(
        nameof(DisplayMultiplier), typeof(double), typeof(EditableNumericReadout),
        new PropertyMetadata(1.0, OnDisplayPropertyChanged));

    public static readonly DependencyProperty IsIntegerProperty = DependencyProperty.Register(
        nameof(IsInteger), typeof(bool), typeof(EditableNumericReadout),
        new PropertyMetadata(false));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public string FormatString { get => (string)GetValue(FormatStringProperty); set => SetValue(FormatStringProperty, value); }
    public string Suffix { get => (string)GetValue(SuffixProperty); set => SetValue(SuffixProperty, value); }
    public double DisplayMultiplier { get => (double)GetValue(DisplayMultiplierProperty); set => SetValue(DisplayMultiplierProperty, value); }
    public bool IsInteger { get => (bool)GetValue(IsIntegerProperty); set => SetValue(IsIntegerProperty, value); }

    private readonly Grid _root;
    private readonly Border _displayPill;
    private readonly TextBlock _displayText;
    private readonly TextBox _editorBox;
    private bool _isEditing;

    public EditableNumericReadout()
    {
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Center;
        ToolTip = "Click to type an exact value (press Enter to apply)";

        _displayText = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _displayText.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFontFamily");
        _displayText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

        _displayPill = new Border
        {
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 1, 6, 1),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            Cursor = Cursors.IBeam,
            Child = _displayText
        };
        _displayPill.MouseEnter += (_, _) =>
        {
            if (!_isEditing)
            {
                _displayPill.SetResourceReference(Border.BackgroundProperty, "CardElevatedBrush");
                _displayPill.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            }
        };
        _displayPill.MouseLeave += (_, _) =>
        {
            if (!_isEditing)
            {
                _displayPill.Background = Brushes.Transparent;
                _displayPill.BorderBrush = Brushes.Transparent;
            }
        };
        _displayPill.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            BeginEdit();
        };

        _editorBox = new TextBox
        {
            Visibility = Visibility.Collapsed,
            MinWidth = 54,
            Padding = new Thickness(5, 1, 5, 1),
            HorizontalContentAlignment = HorizontalAlignment.Right,
            VerticalContentAlignment = VerticalAlignment.Center,
            FontWeight = FontWeights.SemiBold,
            BorderThickness = new Thickness(1)
        };
        _editorBox.SetResourceReference(TextBox.FontFamilyProperty, "MonoFontFamily");
        _editorBox.SetResourceReference(TextBox.BackgroundProperty, "CardElevatedBrush");
        _editorBox.SetResourceReference(TextBox.ForegroundProperty, "TextPrimaryBrush");
        _editorBox.SetResourceReference(TextBox.BorderBrushProperty, "AccentBrush");
        _editorBox.SetResourceReference(TextBox.CaretBrushProperty, "AccentBrush");

        _editorBox.KeyDown += OnEditorKeyDown;
        _editorBox.LostKeyboardFocus += (_, _) => CommitEdit();

        _root = new Grid();
        _root.Children.Add(_displayPill);
        _root.Children.Add(_editorBox);
        Content = _root;

        UpdateDisplayText();
    }

    private static void OnDisplayPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is EditableNumericReadout ctrl && !ctrl._isEditing)
        {
            ctrl.UpdateDisplayText();
        }
    }

    private void UpdateDisplayText()
    {
        double mult = DisplayMultiplier == 0 ? 1.0 : DisplayMultiplier;
        double shown = Value * mult;
        string formatted = shown.ToString(FormatString, CultureInfo.InvariantCulture);
        _displayText.Text = string.IsNullOrEmpty(Suffix) ? formatted : $"{formatted}{Suffix}";
    }

    private void BeginEdit()
    {
        _isEditing = true;
        double mult = DisplayMultiplier == 0 ? 1.0 : DisplayMultiplier;
        double shown = Value * mult;
        _editorBox.Text = shown.ToString(FormatString, CultureInfo.InvariantCulture);

        _displayPill.Visibility = Visibility.Collapsed;
        _editorBox.Visibility = Visibility.Visible;
        _editorBox.Focus();
        _editorBox.SelectAll();
    }

    private void OnEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CommitEdit();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelEdit();
        }
    }

    private void CommitEdit()
    {
        if (!_isEditing) return;
        _isEditing = false;

        string raw = _editorBox.Text.Trim();
        if (!string.IsNullOrEmpty(Suffix) && raw.EndsWith(Suffix.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            raw = raw[..^Suffix.Trim().Length].Trim();
        }
        raw = raw.TrimEnd('%', 'x', 'X');

        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ||
            double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out parsed))
        {
            double mult = DisplayMultiplier == 0 ? 1.0 : DisplayMultiplier;
            double scaled = parsed / mult;
            double clamped = Math.Clamp(scaled, Minimum, Maximum);
            if (IsInteger)
                clamped = Math.Round(clamped);

            SetCurrentValue(ValueProperty, clamped);
        }

        _editorBox.Visibility = Visibility.Collapsed;
        _displayPill.Visibility = Visibility.Visible;
        _displayPill.Background = Brushes.Transparent;
        _displayPill.BorderBrush = Brushes.Transparent;
        UpdateDisplayText();
    }

    private void CancelEdit()
    {
        _isEditing = false;
        _editorBox.Visibility = Visibility.Collapsed;
        _displayPill.Visibility = Visibility.Visible;
        _displayPill.Background = Brushes.Transparent;
        _displayPill.BorderBrush = Brushes.Transparent;
        UpdateDisplayText();
    }
}
