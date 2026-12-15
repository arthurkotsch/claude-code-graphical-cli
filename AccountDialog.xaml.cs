using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClaudeCodeGraphicalCLI;

public partial class AccountDialog : Window
{
    public string AccName => txtName.Text.Trim();
    public string AccColor { get; private set; } = Palette.Colors[0];
    public bool Share => chkShare.IsChecked == true;
    /// <summary>null = unverändert, "" = Bild entfernt, sonst Pfad der fertig zugeschnittenen PNG-Datei.</summary>
    public string NewImage { get; private set; }

    BitmapSource edSrc;            // aktuell bearbeitetes Bild
    bool dirty;                    // Bild neu gewählt oder verschoben/gezoomt
    double zoom = 1, tx, ty;
    Point? dragFrom; double dragTx, dragTy;
    bool sliderSync;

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
            if (!string.IsNullOrEmpty(edit.Image) && File.Exists(edit.Image)) { try { edSrc = Avatars.LoadRaw(edit.Image); } catch { } }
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
        Loaded += (_, _) => { cropBox.Clip = new RectangleGeometry(new Rect(0, 0, cropBox.ActualWidth, cropBox.ActualHeight), 39, 39); txtName.Focus(); txtName.SelectAll(); };
    }

    public void TestLoad(string path, double z) { edSrc = Avatars.Prepare(path); zoom = z; dirty = true; ShowPreview(); }

    void ShowPreview()
    {
        prevCircle.Background = Palette.Brush(AccColor);
        prevLetter.Text = txtName.Text.Trim().Length > 0 ? txtName.Text.Trim()[..1].ToUpperInvariant() : "?";
        bool img = edSrc != null;
        imgEd.Source = edSrc;
        imgEd.Visibility = img ? Visibility.Visible : Visibility.Collapsed;
        prevCircle.Visibility = prevLetter.Visibility = img ? Visibility.Collapsed : Visibility.Visible;
        bClearImg.IsEnabled = img;
        zoomRow.IsEnabled = img; tCropHint.Visibility = img ? Visibility.Visible : Visibility.Collapsed;
        ApplyView();
    }

    void ApplyView()
    {
        edScale.ScaleX = edScale.ScaleY = zoom; edMove.X = tx; edMove.Y = ty;
        sliderSync = true; sldZoom.Value = Math.Clamp(zoom, sldZoom.Minimum, sldZoom.Maximum); sliderSync = false;
    }

    void PickImage_Click(object s, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Bild oder Logo wählen", Filter = "Bilder|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico;*.webp|Alle Dateien|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        try { edSrc = Avatars.Prepare(dlg.FileName); }
        catch { MsgBox.Info(this, "Bild nicht geladen", "Die Datei konnte nicht als Bild gelesen werden."); return; }
        zoom = 1; tx = ty = 0; dirty = true; ShowPreview();
    }

    void ClearImage_Click(object s, RoutedEventArgs e) { edSrc = null; dirty = true; NewImage = ""; zoom = 1; tx = ty = 0; ShowPreview(); }

    void ResetView_Click(object s, RoutedEventArgs e) { zoom = 1; tx = ty = 0; dirty = true; ApplyView(); }

    void Zoom_Changed(object s, RoutedPropertyChangedEventArgs<double> e)
    {
        if (sliderSync || edSrc == null) return;
        zoom = e.NewValue; dirty = true; ApplyView();
    }

    void Crop_Wheel(object s, MouseWheelEventArgs e)
    {
        if (edSrc == null) return;
        zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.12 : 1 / 1.12), 0.5, 8); dirty = true; ApplyView(); e.Handled = true;
    }

    void Crop_Down(object s, MouseButtonEventArgs e)
    {
        if (edSrc == null) return;
        dragFrom = e.GetPosition(cropBox); dragTx = tx; dragTy = ty; cropBox.CaptureMouse();
    }

    void Crop_Move(object s, MouseEventArgs e)
    {
        if (dragFrom == null) return;
        var p = e.GetPosition(cropBox);
        tx = dragTx + (p.X - dragFrom.Value.X); ty = dragTy + (p.Y - dragFrom.Value.Y); dirty = true; ApplyView();
    }

    void Crop_Up(object s, MouseButtonEventArgs e) { dragFrom = null; cropBox.ReleaseMouseCapture(); }

    /// <summary>Rendert den sichtbaren Ausschnitt scharf (512 px) in eine PNG-Datei.</summary>
    string RenderCrop()
    {
        const int N = 512;
        double W = cropBox.ActualWidth, H = cropBox.ActualHeight, k = N / W;
        double iw = edSrc.PixelWidth, ih = edSrc.PixelHeight, fit = Math.Min(W / iw, H / ih);
        double dw = iw * fit, dh = ih * fit;
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(k, k));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF2, 0xF0, 0xEA)), null, new Rect(0, 0, W, H));
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, H)));
            var m = new TransformGroup();
            m.Children.Add(new ScaleTransform(zoom, zoom, W / 2, H / 2));
            m.Children.Add(new TranslateTransform(tx, ty));
            dc.PushTransform(m);
            dc.DrawImage(edSrc, new Rect((W - dw) / 2, (H - dh) / 2, dw, dh));
        }
        var rtb = new RenderTargetBitmap(N, N, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var path = Path.Combine(Path.GetTempPath(), "ccgui-avatar-" + Guid.NewGuid().ToString("N")[..8] + ".png");
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(path)) enc.Save(fs);
        return path;
    }

    void Ok_Click(object s, RoutedEventArgs e)
    {
        if (AccName.Length == 0) { txtName.Focus(); return; }
        if (dirty && edSrc != null) { try { NewImage = RenderCrop(); } catch { NewImage = null; } }
        else if (dirty && edSrc == null) NewImage = "";
        DialogResult = true;
    }
    void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;
}
