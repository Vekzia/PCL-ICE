using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Threading;
using PCL.Core.App.Localization;
using PCL.Core.Utils.Secret;
using PCL.UI.Controls;

namespace PCL.UI;

/// <summary>Core vault prompt remains available when the storage settings module is omitted.</summary>
public static class VaultInteraction
{
    public static void Install() => CredentialVaultService.RequestUnlockAsync = RequestUnlockAsync;
    private static async Task<bool> RequestUnlockAsync(CancellationToken ct)
    {
        if (!Dispatcher.UIThread.CheckAccess())
            return await Dispatcher.UIThread.InvokeAsync(() => RequestUnlockAsync(ct));
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return false;
        var create = CredentialVaultService.State == CredentialVaultState.NotCreated;
        var password = new MyPasswordBox();
        var confirm = new MyPasswordBox();
        var error = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var panel = new StackPanel { Margin = new Thickness(24), Spacing = 12 };
        var window = new Window { Title = Lang.Text(create ? "Setup.Storage.Create" : "Setup.Storage.Unlock"), Width = 440, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel };
        panel.Children.Add(new TextBlock { Text = Lang.Text("Setup.Storage.Description"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        AddPassword(panel, "Setup.Storage.Password", password);
        if (create) AddPassword(panel, "Setup.Storage.ConfirmPassword", confirm);
        panel.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        var ok = new Button { Content = Lang.Text("Common.Action.Confirm") };
        var cancel = new Button { Content = Lang.Text("Common.Action.Cancel") };
        buttons.Children.Add(ok); buttons.Children.Add(cancel); panel.Children.Add(buttons);
        ok.Click += async (_, _) =>
        {
            ok.IsEnabled = false;
            try
            {
                if (create)
                {
                    if (password.Text != confirm.Text) throw new InvalidOperationException(Lang.Text("Setup.Storage.PasswordMismatch"));
                    await CredentialVaultService.CreateAsync(password.Text ?? "", ct);
                }
                else if (!await CredentialVaultService.UnlockAsync(password.Text ?? "", ct)) throw new InvalidOperationException(Lang.Text("Setup.Storage.UnlockFailed"));
                window.Close(true);
            }
            catch (Exception ex) { error.Text = ex is ArgumentException ? Lang.Text("Setup.Storage.PasswordLength") : ex.Message; }
            finally { password.Text = ""; confirm.Text = ""; ok.IsEnabled = true; }
        };
        cancel.Click += (_, _) => window.Close(false);
        using var registration = ct.Register(() => Dispatcher.UIThread.Post(() => window.Close(false)));
        try { return await window.ShowDialog<bool>(owner); }
        finally { password.Text = ""; confirm.Text = ""; }
    }

    private static void AddPassword(StackPanel panel, string key, MyPasswordBox box)
    {
        panel.Children.Add(new TextBlock { Text = Lang.Text(key) }); panel.Children.Add(box);
    }
}
