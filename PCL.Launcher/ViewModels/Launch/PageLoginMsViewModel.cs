using System.Security.Authentication;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PCL.Core.Minecraft.Profile.Authentication;
using PCL.Core.Minecraft.Profile.Models;
using PCL.Core.Minecraft.IdentityModel;
using PCL.Core.Utils.Secret;
using System.Threading;
using PCL.Core.App.Localization;
using PCL.Core.Minecraft.Profile;
using PCL.Core.UI.Hints;
using PCL.Core.ViewModel;
using PCL.Views.Pages.Launch;

namespace PCL;

/// <summary>微软登录页面的视图模型：登录状态与登录命令（授权代码流或设备代码流）。</summary>
public partial class PageLoginMsViewModel : ViewModelBase
{
    private bool _hasLoginProgress;
    private string _idleLoginTextKey = "Launch.Account.Microsoft.Start";
    private bool _isLoggingIn;
    private double _loginProgress;

    private readonly Func<TokenImportRequest, CancellationToken, Task<AuthenticationResult>> _validateImportedToken;
    private readonly Func<CancellationToken, Task<bool>> _unlockVault;
    private readonly Action<AuthenticationResult> _saveImportedToken;

    public PageLoginMsViewModel() : this(
        (request, ct) => new TokenImportService().ValidateAsync(request, ct),
        ct => CredentialVaultService.EnsureUnlockedAsync(ct),
        result => ProfileService.ApplyAuthenticationResult(result,
            ProfileService.Profiles.FirstOrDefault(p => p.ProfileType == result.ProfileType && p.Uuid == result.Uuid))) { }

    public PageLoginMsViewModel(
        Func<TokenImportRequest, CancellationToken, Task<AuthenticationResult>> validateImportedToken,
        Func<CancellationToken, Task<bool>> unlockVault,
        Action<AuthenticationResult> saveImportedToken)
    {
        _validateImportedToken = validateImportedToken;
        _unlockVault = unlockVault;
        _saveImportedToken = saveImportedToken;
    }

    private CancellationTokenSource? _tokenValidation;
    private AuthenticationResult? _tokenPreview;
    [ObservableProperty] public partial int TokenTypeIndex { get; set; }
    [ObservableProperty] public partial string TokenValue { get; set; } = string.Empty;
    [ObservableProperty] public partial string TokenClientId { get; set; } = string.Empty;
    [ObservableProperty] public partial string TokenStatus { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsTokenValidating { get; set; }
    [ObservableProperty] public partial bool HasTokenPreview { get; set; }
    public bool IsTokenFormEnabled => !IsTokenValidating && !IsLoggingIn;
    public bool TokenNeedsClientId => TokenTypeIndex == (int)TokenImportType.MicrosoftRefreshToken;
    partial void OnTokenTypeIndexChanged(int value) { ClearTokenPreview(); OnPropertyChanged(nameof(TokenNeedsClientId)); }
    partial void OnTokenValueChanged(string value) => ClearTokenPreview();
    partial void OnTokenClientIdChanged(string value) => ClearTokenPreview();
    partial void OnIsTokenValidatingChanged(bool value) => OnPropertyChanged(nameof(IsTokenFormEnabled));
    private void ClearTokenPreview() { _tokenValidation?.Cancel(); _tokenPreview = null; HasTokenPreview = false; TokenStatus = string.Empty; }

    [RelayCommand]
    private async Task ValidateTokenAsync()
    {
        if (!IsTokenFormEnabled) return;
        ClearTokenPreview();
        using var cancellation = new CancellationTokenSource();
        _tokenValidation = cancellation;
        var request = new TokenImportRequest { Type = (TokenImportType)TokenTypeIndex, Token = TokenValue.Trim(), ClientId = TokenClientId.Trim() };
        IsTokenValidating = true;
        try
        {
            if (!await _unlockVault(cancellation.Token)) throw new OperationCanceledException(cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            var result = await _validateImportedToken(request, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            _tokenPreview = result;
            HasTokenPreview = true;
            TokenStatus = Lang.Text("Launch.Account.Token.Preview", result.UserName, result.Uuid,
                Lang.Text(result.RefreshCapability == RefreshCapability.RefreshToken ? "Launch.Account.Token.Refreshable" : "Launch.Account.Token.AccessOnly"));
        }
        catch (OperationCanceledException) { TokenStatus = Lang.Text("Launch.Account.LoginCancelled"); }
        catch (IdentityModelAuthenticationException ex)
        {
            TokenStatus = Lang.Text(ex.Error == "reimport_required" ? "Launch.Account.Token.ReimportRequired"
                : ex.Error == "minecraft_not_owned" ? "Launch.Account.Token.NotOwned" : "Launch.Account.Token.ValidationFailed");
        }
        catch (ArgumentException) { TokenStatus = Lang.Text("Launch.Account.Token.InvalidInput"); }
        catch (Exception) { TokenStatus = Lang.Text("Launch.Account.Token.NetworkFailed"); }
        finally { _tokenValidation = null; IsTokenValidating = false; }
    }

    [RelayCommand]
    private void CancelTokenValidation() => _tokenValidation?.Cancel();

    [RelayCommand]
    private async Task ConfirmTokenAsync()
    {
        var result = _tokenPreview;
        if (result is null || IsTokenValidating) return;
        IsTokenValidating = true;
        try
        {
            if (!await _unlockVault(default) || !ReferenceEquals(result, _tokenPreview)) return;
            _saveImportedToken(result);
            ProfileService.IsCreatingProfile = false;
            TokenValue = string.Empty;
            ClearTokenPreview();
            RefreshRequested?.Invoke();
        }
        catch (OperationCanceledException) { TokenStatus = Lang.Text("Launch.Account.LoginCancelled"); }
        catch (Exception) { TokenStatus = Lang.Text("Launch.Account.Token.ValidationFailed"); }
        finally { IsTokenValidating = false; }
    }

    [ObservableProperty] public partial bool IsLoginEnabled { get; set; } = true;

    [ObservableProperty] public partial bool IsBackVisible { get; set; } = true;

    public string LoginText =>
        _isLoggingIn && _hasLoginProgress
            ? Lang.Number(_loginProgress, "P0")
            : Lang.Text(_idleLoginTextKey);

    public bool IsLoggingIn
    {
        get => _isLoggingIn;
        private set
        {
            if (_isLoggingIn == value)
                return;
            _isLoggingIn = value;
            if (!value)
                _hasLoginProgress = false;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsTokenFormEnabled));
            OnPropertyChanged(nameof(LoginText));
        }
    }

    /// <summary>请求返回上一层登录页。</summary>
    public event Action? BackRequested;

    /// <summary>登录成功后请求启动页刷新。</summary>
    public event Action? RefreshRequested;

    public void ResetLoginState()
    {
        if (IsLoggingIn || IsTokenValidating)
            return;
        IsLoginEnabled = true;
        IsBackVisible = true;
        _idleLoginTextKey = "Launch.Account.Microsoft.Start";
        OnPropertyChanged(nameof(LoginText));
    }

    public void ClearTokenForm()
    {
        _tokenValidation?.Cancel();
        TokenValue = string.Empty;
        ClearTokenPreview();
    }

    [RelayCommand]
    private void Back()
    {
        ClearTokenForm();
        ProfileService.IsCreatingProfile = false;
        BackRequested?.Invoke();
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        if (IsLoggingIn || IsTokenValidating)
            return;
        if (!await CredentialVaultService.EnsureUnlockedAsync(default)) return;
        IsLoggingIn = true;
        IsLoginEnabled = false;
        IsBackVisible = false;

        var previousProfile = ProfileService.Current;
        var loginSucceeded = false;
        try
        {
            void OnProgress(double value, double _) =>
                LauncherCommon.RunInUi(() => UpdateLoginProgress(value));

            try
            {
                ProfileService.Select(null);
                GameLaunch.mcLoginMsLoader.ProgressChanged += OnProgress;
                try
                {
                    await GameLaunch.mcLoginMsLoader
                        .WaitForExitAsync(
                            LaunchLoginHelper.GetLoginData(GameLaunch.McLoginType.Ms),
                            isForceRestart: true);
                    loginSucceeded = true;
                }
                finally
                {
                    GameLaunch.mcLoginMsLoader.ProgressChanged -= OnProgress;
                }
            }
            finally
            {
                ProfileService.IsCreatingProfile = false;
            }
        }
        catch (Exception ex) when (ex is ThreadInterruptedException
            || (ex is OperationCanceledException && ex is not TaskCanceledException))
        {
            if (!loginSucceeded && previousProfile is not null)
                ProfileService.Select(previousProfile);
            HintService.Show(Hints.Info(Lang.Text("Launch.Account.LoginCancelled")));
        }
        catch (Exception ex)
        {
            if (!loginSucceeded && previousProfile is not null)
                ProfileService.Select(previousProfile);
            if (ex is CancelledException or UserAlreadyNotifiedException)
                return;
            if (ex is AuthenticationException && ex.Message.Contains("SSL/TLS"))
            {
                LauncherCommon.Log(
                    ex,
                    $"{Lang.Text("Launch.Account.Microsoft.LoginFailed.Message")}\r\n{ex.Message}",
                    LauncherLogLevel.Msgbox,
                    userSummary: Lang.Text("Launch.Account.Microsoft.Error.OperationFailed"));
            }
            else
            {
                LauncherCommon.Log(
                    ex,
                    Lang.Text("Launch.Account.Microsoft.LoginFailed.Title"),
                    LauncherLogLevel.Msgbox,
                    userSummary: Lang.Text("Launch.Account.Microsoft.LoginFailed.Title"));
            }
        }
        finally
        {
            IsLoggingIn = false;
            IsLoginEnabled = true;
            IsBackVisible = true;
            _idleLoginTextKey = "Launch.Account.Login";
            OnPropertyChanged(nameof(LoginText));
            if (loginSucceeded)
                RefreshRequested?.Invoke();
            else
                ResetLoginState();
        }
    }

    private void UpdateLoginProgress(double progress)
    {
        _loginProgress = progress;
        _hasLoginProgress = true;
        OnPropertyChanged(nameof(LoginText));
    }
}