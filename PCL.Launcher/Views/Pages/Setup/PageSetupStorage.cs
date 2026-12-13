using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Threading;
using PCL.Core.App;
using PCL.Core.App.Localization;
using PCL.Core.App.Storage;
using PCL.Core.UI;
using PCL.Core.UI.Dialogs;
using PCL.Core.Utils.Secret;
using PCL.Navigation;
using PCL.UI.Controls;

namespace PCL.Views.Pages.Setup;

/// <summary>Standalone settings page; the setup module mounts this page and calls InstallInteraction at startup.</summary>
public sealed class PageSetupStorage : MyPageRight
{
    private readonly TextBlock _state = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _result = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly MyPasswordBox _password = new();
    private readonly MyPasswordBox _confirmation = new();
    private readonly MyPasswordBox _oldPassword = new();
    private readonly StackPanel _actions = new() { Spacing = 10 };

    public PageSetupStorage()
    {
        InstallInteraction();
        var panel = new StackPanel { Margin = new Thickness(24), Spacing = 14 };
        panel.Children.Add(new TextBlock { Text = Lang.Text("Setup.Storage.Title"), FontSize = 22 });
        panel.Children.Add(new TextBlock { Text = Lang.Text("Setup.Storage.Description"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = StorageLayout.Current.Root, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        panel.Children.Add(_state);
        AddPassword(panel, "Setup.Storage.OldPassword", _oldPassword);
        AddPassword(panel, "Setup.Storage.Password", _password);
        AddPassword(panel, "Setup.Storage.ConfirmPassword", _confirmation);
        AddAction("Setup.Storage.Create", async () => { CheckConfirmation(); await CredentialVaultService.CreateAsync(_password.Text ?? ""); });
        AddAction("Setup.Storage.Unlock", async () => { if (!await CredentialVaultService.UnlockAsync(_password.Text ?? "")) throw new InvalidOperationException(Lang.Text("Setup.Storage.UnlockFailed")); });
        AddAction("Setup.Storage.Lock", () => CredentialVaultService.LockAsync());
        AddAction("Setup.Storage.ChangePassword", async () => { CheckConfirmation(); await CredentialVaultService.ChangePasswordAsync(_oldPassword.Text ?? "", _password.Text ?? ""); });
        AddAction("Setup.Storage.Migrate", MigrateAsync);
        panel.Children.Add(_actions);
        panel.Children.Add(_result);
        var scroll = new MyScrollViewer { Content = panel };
        PanScroll = scroll;
        Child = scroll;
        AttachedToVisualTree += (_, _) => CredentialVaultService.StateChanged += OnStateChanged;
        DetachedFromVisualTree += (_, _) => { CredentialVaultService.StateChanged -= OnStateChanged; ClearPasswords(); };
        Refresh();
    }

    public static void InstallInteraction() => PCL.UI.VaultInteraction.Install();

    private async Task MigrateAsync()
    {
        CheckConfirmation();
        var source = await SystemDialogs.SelectFolderAsync(Lang.Text("Setup.Storage.Migrate.Source"));
        if (string.IsNullOrWhiteSpace(source)) return;
        var data = await SystemDialogs.SelectFolderAsync(Lang.Text("Setup.Storage.Migrate.Data"));
        var local = await SystemDialogs.SelectFolderAsync(Lang.Text("Setup.Storage.Migrate.Local"));
        var minecraft = await SystemDialogs.SelectFolderAsync(Lang.Text("Setup.Storage.Migrate.Minecraft"));
        var java = await SystemDialogs.SelectFolderAsync(Lang.Text("Setup.Storage.Migrate.Java"));
        var targetParent = await SystemDialogs.SelectFolderAsync(Lang.Text("Setup.Storage.Migrate.Destination"));
        if (string.IsNullOrWhiteSpace(targetParent)) return;
        var target = Path.Combine(targetParent, "IceData");
        var answer = await DialogService.Instance.ShowAsync(new TextDialogRequest { Title = Lang.Text("Setup.Storage.Migrate"), Content = Lang.Text("Setup.Storage.Migrate.Confirm", source, target), Buttons = DialogButtons.ConfirmCancel });
        if (!answer.IsConfirmed) return;
        var password = _password.Text ?? "";
        await Task.Run(() => LegacyPortableMigration.Migrate(source, target, password,
            string.IsNullOrWhiteSpace(data) ? null : data, string.IsNullOrWhiteSpace(local) ? null : local,
            sourceMinecraftDirectory: string.IsNullOrWhiteSpace(minecraft) ? null : minecraft, sourceJavaDirectory: string.IsNullOrWhiteSpace(java) ? null : java));
        await DialogService.Instance.ShowAsync(new TextDialogRequest { Title = Lang.Text("Setup.Storage.Migrate"), Content = Lang.Text("Setup.Storage.Migrate.Completed", target) });
    }
    private static void AddPassword(StackPanel panel, string key, MyPasswordBox box)
    {
        panel.Children.Add(new TextBlock { Text = Lang.Text(key) }); panel.Children.Add(box);
    }
    private void CheckConfirmation() { if (_password.Text != _confirmation.Text) throw new InvalidOperationException(Lang.Text("Setup.Storage.PasswordMismatch")); }
    private void AddAction(string key, Func<Task> operation)
    {
        var button = new Button { Content = Lang.Text(key) };
        button.Click += async (_, _) =>
        {
            _actions.IsEnabled = false;
            try { await operation(); _result.Text = Lang.Text("Setup.Storage.OperationCompleted"); }
            catch (Exception ex) { _result.Text = ex is ArgumentException ? Lang.Text("Setup.Storage.PasswordLength") : ex.Message; }
            finally { ClearPasswords(); _actions.IsEnabled = true; Refresh(); }
        };
        _actions.Children.Add(button);
    }
    private void ClearPasswords() { _password.Text = ""; _confirmation.Text = ""; _oldPassword.Text = ""; }
    private void OnStateChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Refresh);
    private void Refresh() => _state.Text = Lang.Text("Setup.Storage.State." + CredentialVaultService.State);
    public override void OnNavigatedTo(PageParameter? parameter) => Refresh();
    public override void OnNavigatedFrom() => ClearPasswords();
}
