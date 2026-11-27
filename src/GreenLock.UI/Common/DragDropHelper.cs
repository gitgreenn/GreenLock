using System;
using System.IO;
using System.Windows;
using GreenLock.UI.ViewModels;

namespace GreenLock.UI.Common;

/// <summary>
/// Provides attached drag-and-drop behavior for files and directories into ViewModels.
/// </summary>
public static class DragDropHelper
{
    public static readonly DependencyProperty EnableFileDropProperty =
        DependencyProperty.RegisterAttached(
            "EnableFileDrop",
            typeof(bool),
            typeof(DragDropHelper),
            new PropertyMetadata(false, OnEnableFileDropChanged));

    public static bool GetEnableFileDrop(DependencyObject obj) => (bool)obj.GetValue(EnableFileDropProperty);
    public static void SetEnableFileDrop(DependencyObject obj, bool value) => obj.SetValue(EnableFileDropProperty, value);

    private static void OnEnableFileDropChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is UIElement element)
        {
            if ((bool)e.NewValue)
            {
                element.AllowDrop = true;
                element.PreviewDragOver += OnDragOver;
                element.Drop += OnDrop;
            }
            else
            {
                element.AllowDrop = false;
                element.PreviewDragOver -= OnDragOver;
                element.Drop -= OnDrop;
            }
        }
    }

    private static void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private static void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                if (sender is FrameworkElement fe)
                {
                    if (fe.DataContext is EncryptViewModel encryptVm)
                    {
                        foreach (string file in files)
                        {
                            encryptVm.AddPath(file);
                        }
                        e.Handled = true;
                    }
                    else if (fe.DataContext is DecryptViewModel decryptVm)
                    {
                        if (files.Length > 0)
                        {
                            decryptVm.SourcePath = files[0];
                        }
                        e.Handled = true;
                    }
                }
            }
        }
    }
}
