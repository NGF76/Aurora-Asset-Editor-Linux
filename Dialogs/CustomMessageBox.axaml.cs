using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using System;
using System.Threading.Tasks;
using AuroraAssetEditorLinux.Classes;

namespace AuroraAssetEditorLinux.Dialogs
{
    public partial class CustomMessageBox : Window
    {
        private TaskCompletionSource<bool?>? _tcs;

        public CustomMessageBox()
        {
            InitializeComponent();
            Localization.Apply(this);

            OkButton.Click += OnOkClick;
            CancelButton.Click += OnCancelClick;
        }

        private void OnOkClick(object? sender, RoutedEventArgs e)
        {
            _tcs?.SetResult(true);
            Close();
        }

        private void OnCancelClick(object? sender, RoutedEventArgs e)
        {
            _tcs?.SetResult(false);
            Close();
        }

        public static async Task<bool?> ShowAsync(Window? parent, string message, string? title = null, bool showCancel = true)
        {
            var dialog = new CustomMessageBox
            {
                Title = title ?? Localization.T("Message"),
                MessageText = { Text = message }
            };

            if (parent != null)
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            if (!showCancel)
            {
                dialog.CancelButton.IsVisible = false;
            }

            dialog._tcs = new TaskCompletionSource<bool?>();

            if (parent != null)
            {
                await dialog.ShowDialog(parent);
            }
            else
            {
                dialog.Show();
            }

            return await dialog._tcs.Task;
        }
    }
}
