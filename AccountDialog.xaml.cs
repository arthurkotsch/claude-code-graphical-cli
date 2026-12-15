using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ClaudeCodeGraphicalCLI;

public partial class AccountDialog : Window
{
    public string AccName => txtName.Text.Trim();
    public string AccColor { get; private set; } = Palette.Colors[0];
    public bool Share => chkShare.IsChecked == true;
    /// <summary>null = unverändert, "" = Bild entfernt, sonst Pfad der neuen Quelldatei.</summary>
    public string NewImage { get; private set; }
    string curImage = "";

    void ShowPreview()
    {
        prevCircle.Background = Palette.Brush(AccColor);
        prevLetter.Text = txtName.Text.Trim().Length > 0 ? txtName.Text.Trim()[..1].ToUpperInvariant() : "?";
        Brush b = string.IsNullOrEmpty(curImage) ? null : Avatars.Brush(curImage);
        prevImg.Fill = b; prevImgBox.Visibility = b != null ? Visibility.Visible : Visibility.Collapsed;
        prevLetter.Visibility = b != null ? Visibility.Collapsed : Visibility.Visible;
        bClearImg.IsEnabled = b != null;
    }

    void PickImage_Click(object s, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Bild oder Logo wählen", Filter = "Bilder|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico;*.webp|Alle Dateien|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        curImage = dlg.FileName; NewImage = dlg.FileName; ShowPreview();
    }

    void ClearImage_Click(object s, RoutedEventArgs e) { curImage = ""; NewImage = ""; ShowPreview(); }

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
            txtName.Text = edit.Name; AccColor = edit.Color; curImage = edit.Image ?? "";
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
            rb.Click += (_, _) => { AccColor = (string)rb.Tag; ShowPreview(); };
            pnlColors.Children.Add(rb);
        }
        txtName.TextChanged += (_, _) => ShowPreview();
        ShowPreview();
        Loaded += (_, _) => { txtName.Focus(); txtName.SelectAll(); };
    }

    void Ok_Click(object s, RoutedEventArgs e)
    {
        if (AccName.Length == 0) { txtName.Focus(); return; }
        DialogResult = true;
    }
    void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;
}
