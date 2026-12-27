using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using MultiScreenCalc.Services;

namespace MultiScreenCalc.Views;

/// <summary>Save logs…: asks where to save the logs, saves them there in one text file, and says where it is.</summary>
internal static class SaveLogsDialog
{
    public static void Show(Window? owner, IEnumerable<string> setup)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Save logs",
            Filter = "Text files (*.txt)|*.txt",
            FileName = LogReport.FileName,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        };
        if ((owner == null ? dlg.ShowDialog() : dlg.ShowDialog(owner)) != true) return;
        try
        {
            LogReport.Save(dlg.FileName, setup);
            Log.Info("The logs were saved to a file");
            Tell(owner, "The logs were saved to:\n\n" + dlg.FileName + "\n\nPersonal details in them are masked.", MessageBoxImage.Information);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("The logs couldn't be saved to a file", ex);
            Tell(owner, "The logs could not be saved there.\n\n" + ex.Message, MessageBoxImage.Error);
        }
    }

    private static void Tell(Window? owner, string text, MessageBoxImage image)
    {
        if (owner == null) MessageBox.Show(text, "Save logs", MessageBoxButton.OK, image);
        else MessageBox.Show(owner, text, "Save logs", MessageBoxButton.OK, image);
    }
}
