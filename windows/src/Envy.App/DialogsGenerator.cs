using Envy.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace Envy.App;

public static partial class Dialogs
{
    /// <summary>
    /// A password manager's generator, in a flyout next to a secret's value: a preview to copy or generate again, and the
    /// options for a password, a passphrase or a key. <paramref name="use"/> gets the value the user picked.
    /// </summary>
    static Flyout GeneratorFlyout(AppState state, Action<string> use)
    {
        var options = state.GeneratorOptions;
        var value = "";
        var syncing = false;
        var flyout = new Flyout();

        var kinds = new SelectorBar();
        foreach (var (kind, label) in new[] { (GeneratorKind.Password, "Password"), (GeneratorKind.Passphrase, "Passphrase"), (GeneratorKind.Key, "Key") })
        {
            var item = new SelectorBarItem { Text = label, Tag = kind };
            kinds.Items.Add(item);
            if (kind == options.Kind) kinds.SelectedItem = item;
        }

        var preview = new TextBlock { FontFamily = UI.Mono, FontSize = 14, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        // Copying turns the icon into a check rather than adding a line, which would move Use Value under the pointer.
        Button copy = null!;
        copy = UI.IconButton(UI.Copy, "Copy", () =>
        {
            UI.CopySecret(value);
            ShowCopied(true);
        });
        var buttons = UI.Row(0, UI.IconButton(UI.Refresh, "Generate another", Regenerate), copy);
        var previewBox = new Border
        {
            Child = UI.WrapRow(null, preview, buttons),
            Background = UI.Brush("SubtleFillColorSecondaryBrush"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 6, 6, 6),
        };
        var bits = UI.Caption("");

        // Password
        var length = Number("Length", GeneratorOptions.MinLength, GeneratorOptions.MaxLength);
        var upper = Check("A-Z");
        var lower = Check("a-z");
        var digits = Check("0-9");
        var symbols = Check(GeneratorOptions.SymbolSet);
        var minNumbers = Number("Minimum numbers", 0, GeneratorOptions.MaxMinimum);
        var minSymbols = Number("Minimum special", 0, GeneratorOptions.MaxMinimum);
        var ambiguous = Check("Avoid ambiguous characters (I, O, l, 0, 1)");
        var minimums = new Grid { ColumnSpacing = 12 };
        minimums.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        minimums.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(minSymbols, 1);
        minimums.Children.Add(minNumbers);
        minimums.Children.Add(minSymbols);
        var passwordPanel = UI.Column(12, length, UI.Column(4, UI.Text("Include"), UI.Row(20, upper, lower, digits, symbols)), minimums, ambiguous);

        // Passphrase
        var words = Number("Words", GeneratorOptions.MinWords, GeneratorOptions.MaxWords);
        var separator = new TextBox { Header = "Separator", PlaceholderText = "None", Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
        var capitalize = Check("Capitalize");
        var includeNumber = Check("Include a number");
        var passphrasePanel = UI.Column(12, words, separator, capitalize, includeNumber);

        // Key
        var size = new ComboBox { Header = "Size", MinWidth = 200 };
        foreach (var bytes in GeneratorOptions.ByteSizes) size.Items.Add($"{bytes} bytes ({bytes * 8} bits)");
        var format = new ComboBox { Header = "Format", MinWidth = 200 };
        // In the order of KeyEncoding.
        foreach (var name in new[] { "Hex", "Base64", "Base64 URL-safe" }) format.Items.Add(name);
        var keyPanel = UI.Column(12, size, format);

        var useButton = UI.Button("Use Value", () =>
        {
            flyout.Hide();
            use(value);
        }, accent: true);
        useButton.HorizontalAlignment = HorizontalAlignment.Right;

        flyout.Content = UI.Column(14, kinds, UI.Column(6, previewBox, bits), passwordPanel, passphrasePanel, keyPanel, useButton);
        // Always below the button, extending left over the dialog: with the default (above, or below when it doesn't fit)
        // it jumped from one side to the other as its height changed.
        flyout.Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight;
        // May reach past the window's bottom edge: in a window of the size Envy opens with, the Password options didn't fit
        // below the button inside it, and the flyout still flipped above.
        flyout.ShouldConstrainToRootBounds = false;
        ((FrameworkElement)flyout.Content).Width = 400;

        // Puts the options into the controls.
        void Show()
        {
            syncing = true;
            length.Value = options.Length;
            upper.IsChecked = options.Uppercase;
            lower.IsChecked = options.Lowercase;
            digits.IsChecked = options.Numbers;
            symbols.IsChecked = options.Symbols;
            minNumbers.Value = options.MinNumbers;
            minNumbers.IsEnabled = options.Numbers;
            minSymbols.Value = options.MinSymbols;
            minSymbols.IsEnabled = options.Symbols;
            ambiguous.IsChecked = options.AvoidAmbiguous;
            words.Value = options.Words;
            if (separator.Text != options.Separator)
            {
                separator.Text = options.Separator;
                separator.SelectionStart = separator.Text.Length;
            }
            capitalize.IsChecked = options.Capitalize;
            includeNumber.IsChecked = options.IncludeNumber;
            size.SelectedIndex = Array.IndexOf(GeneratorOptions.ByteSizes, options.Bytes);
            format.SelectedIndex = (int)options.Encoding;
            passwordPanel.Visibility = options.Kind == GeneratorKind.Password ? Visibility.Visible : Visibility.Collapsed;
            passphrasePanel.Visibility = options.Kind == GeneratorKind.Passphrase ? Visibility.Visible : Visibility.Collapsed;
            keyPanel.Visibility = options.Kind == GeneratorKind.Key ? Visibility.Visible : Visibility.Collapsed;
            bits.Text = options.Kind == GeneratorKind.Key ? $"{options.Bits} bits of randomness" : $"About {options.Bits} bits of randomness";
            syncing = false;
        }

        // Reads the controls, keeps every value in range, remembers the options and makes a new value.
        void Read()
        {
            if (syncing) return;
            options = (options with
            {
                Kind = kinds.SelectedItem?.Tag is GeneratorKind kind ? kind : options.Kind,
                Length = Whole(length, options.Length),
                Uppercase = upper.IsChecked == true,
                Lowercase = lower.IsChecked == true,
                Numbers = digits.IsChecked == true,
                Symbols = symbols.IsChecked == true,
                MinNumbers = Whole(minNumbers, options.MinNumbers),
                MinSymbols = Whole(minSymbols, options.MinSymbols),
                AvoidAmbiguous = ambiguous.IsChecked == true,
                Words = Whole(words, options.Words),
                // One character: typing replaces it rather than being cut off after the first.
                Separator = separator.Text.Length > GeneratorOptions.SeparatorLimit ? separator.Text[^GeneratorOptions.SeparatorLimit..] : separator.Text,
                Capitalize = capitalize.IsChecked == true,
                IncludeNumber = includeNumber.IsChecked == true,
                Bytes = size.SelectedIndex >= 0 ? GeneratorOptions.ByteSizes[size.SelectedIndex] : options.Bytes,
                Encoding = format.SelectedIndex >= 0 ? (KeyEncoding)format.SelectedIndex : options.Encoding,
            }).Normalized();
            state.GeneratorOptions = options;
            Show();
            Regenerate();
        }

        void Regenerate()
        {
            value = SecretGenerator.Generate(options);
            ShowCopied(false);
            // Digits in the accent colour and symbols in red, as password managers show them.
            preview.Inlines.Clear();
            foreach (var c in value)
            {
                var run = new Run { Text = c.ToString() };
                if (char.IsAsciiDigit(c)) run.Foreground = UI.Accent;
                else if (!char.IsLetter(c)) run.Foreground = UI.Critical;
                preview.Inlines.Add(run);
            }
        }

        void ShowCopied(bool shown)
        {
            copy.Content = UI.Icon(shown ? UI.Check : UI.Copy, 14);
            var tip = shown ? "Copied. It's kept out of clipboard history." : "Copy";
            ToolTipService.SetToolTip(copy, tip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(copy, tip);
        }

        kinds.SelectionChanged += (_, _) => Read();
        foreach (var box in new[] { length, minNumbers, minSymbols, words }) box.ValueChanged += (_, _) => Read();
        foreach (var check in new[] { upper, lower, digits, symbols, ambiguous, capitalize, includeNumber }) check.Click += (_, _) => Read();
        separator.TextChanged += (_, _) => Read();
        size.SelectionChanged += (_, _) => Read();
        format.SelectionChanged += (_, _) => Read();
        flyout.Opening += (_, _) =>
        {
            Show();
            Regenerate();
        };
        return flyout;

        static NumberBox Number(string header, int minimum, int maximum) => new()
        {
            Header = header,
            Minimum = minimum,
            Maximum = maximum,
            SmallChange = 1,
            LargeChange = 5,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
        };

        static CheckBox Check(string label) => new() { Content = label, MinWidth = 0 };

        static int Whole(NumberBox box, int fallback) => double.IsNaN(box.Value) ? fallback : (int)Math.Round(box.Value);
    }
}
