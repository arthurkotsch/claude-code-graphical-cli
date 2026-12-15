using System.Windows;
using System.Windows.Controls;

namespace ClaudeCodeGraphicalCLI;

public partial class AccountDialog : Window
{
    public string AccName => txtName.Text.Trim();
    public string AccColor { get; private set; } = Palette.Colors[0];
    public bool Share => chkShare.IsChecked == true;

    public AccountDialog(Window owner, Account edit)
    {
        InitializeComponent();
        Dwm.Dark(this);
        Owner = owner;
        bool isEdit = edit != null;
        Title = tTitle.Text = isEdit ? "Konto bearbeiten" : "Neues Konto anlegen";
        bOk.Content = isEdit ? "Speichern" : "Anlegen";
        if (isEdit)
        {
            txtName.Text = edit.Name; AccColor = edit.Color;
            chkShare.Visibility = Visibility.Collapsed; tHint.Visibility = Visibility.Collapsed;
        }
        else
        {
            AccColor = Palette.Colors[0];
        }
        foreach (var c in Palette.Colors)
        {
            var rb = new RadioButton
            {
                Style = (Style)FindResource("Swatch"), Background = Palette.Brush(c), Tag = c, GroupName = "col",
                IsChecked = string.Equals(c, AccColor, StringComparison.OrdinalIgnoreCase)
            };
            rb.Click += (_, _) => AccColor = (string)rb.Tag;
            pnlColors.Children.Add(rb);
        }
        Loaded += (_, _) => { txtName.Focus(); txtName.SelectAll(); };
    }

    void Ok_Click(object s, RoutedEventArgs e)
    {
        if (AccName.Length == 0) { txtName.Focus(); return; }
        DialogResult = true;
    }
    void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;
}
