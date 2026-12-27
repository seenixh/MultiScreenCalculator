using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MultiScreenCalc.Models;
using MultiScreenCalc.Services;

namespace MultiScreenCalc.Views;

public partial class SessionsWindow : Window
{
    private readonly MainWindow _main;

    public SessionsWindow(MainWindow main)
    {
        InitializeComponent();
        WindowTheming.UseDarkTitleBar(this);
        _main = main;
        NameBox.Text = main.CurrentSessionName ?? $"Session {DateTime.Now:yyyy-MM-dd HH.mm}";
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
        Refresh();
    }

    public sealed class Row
    {
        public Row(SessionInfo info)
        {
            Info = info;
            Name = info.Name;
            Details = $"{info.ScreenCount} screen{(info.ScreenCount == 1 ? "" : "s")} · saved {info.Modified.ToString("g", CultureInfo.CurrentCulture)}";
        }

        public SessionInfo Info { get; }
        public string Name { get; }
        public string Details { get; }
    }

    private void Refresh(string? select = null)
    {
        var rows = Storage.ListSessions().Select(i => new Row(i)).ToList();
        List.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Row? toSelect = select == null ? null : rows.FirstOrDefault(r => string.Equals(r.Name, select, StringComparison.OrdinalIgnoreCase));
        List.SelectedItem = toSelect ?? rows.FirstOrDefault();
        UpdateButtons();
    }

    private Row? Selected => List.SelectedItem as Row;

    private void UpdateButtons() => OpenButton.IsEnabled = RenameButton.IsEnabled = DeleteButton.IsEnabled = Selected != null;

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

    private void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        SaveCurrent();
        e.Handled = true;
    }

    private void Save_Click(object sender, RoutedEventArgs e) => SaveCurrent();

    private void SaveCurrent()
    {
        string name = NameBox.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, "Please type a name for the session.", "Save session", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!string.Equals(name, _main.CurrentSessionName, StringComparison.OrdinalIgnoreCase) && Storage.SessionExists(name)
            && MessageBox.Show(this, $"A session named “{name}” already exists.\nDo you want to replace it?", "Save session",
                               MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _main.SaveSessionAs(name);
        Refresh(name);
    }

    private void Open_Click(object sender, RoutedEventArgs e) => OpenSelected();

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelected();

    private void OpenSelected()
    {
        if (Selected is not { } r) return;
        if (_main.LoadSessionFile(r.Info.Path)) Close();
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } r) return;
        string? newName = InputDialog.Ask(this, "Rename session", "New name:", r.Name)?.Trim();
        if (string.IsNullOrEmpty(newName) || newName == r.Name) return;
        try
        {
            Storage.RenameSession(r.Info.Path, newName);
            _main.OnSessionRenamed(r.Name, newName);
            Refresh(newName);
        }
        catch (Exception ex)
        {
            Log.Warn("A session couldn't be renamed", ex);
            MessageBox.Show(this, ex.Message, "Rename session", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } r) return;
        if (MessageBox.Show(this, $"Delete the saved session “{r.Name}”?\nThis can't be undone.", "Delete session",
                            MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        try
        {
            File.Delete(r.Info.Path);
        }
        catch (Exception ex)
        {
            Log.Warn("A session couldn't be deleted", ex);
            MessageBox.Show(this, ex.Message, "Delete session", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        Refresh();
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Storage.SessionsDir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Storage.SessionsDir}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn("The sessions folder couldn't be opened", ex);
            MessageBox.Show(this, ex.Message, "Open folder", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
