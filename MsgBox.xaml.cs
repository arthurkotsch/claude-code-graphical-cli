using System.Windows;

namespace ClaudeCodeGraphicalCLI;

public partial class MsgBox : Window
{
    MsgBox(Window owner, string title, string text, string ok, string cancel)
    {
        InitializeComponent();
        Dwm.Dark(this);
        Owner = owner; Title = title;
        tTitle.Text = title; tText.Text = text;
        bOk.Content = ok;
        if (cancel == null) bCancel.Visibility = Visibility.Collapsed; else bCancel.Content = cancel;
    }
    void Ok_Click(object s, RoutedEventArgs e) => DialogResult = true;
    void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;

    public static void Info(Window owner, string title, string text) =>
        new MsgBox(owner, title, text, "OK", null).ShowDialog();

    public static bool Ask(Window owner, string title, string text, string ok, string cancel) =>
        new MsgBox(owner, title, text, ok, cancel).ShowDialog() == true;
}
