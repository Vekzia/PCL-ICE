using System;
using System.Net;
using PCL.Core.App;
using PCL.Core.App.Configuration;
using PCL.Core.Utils.Secret;

namespace PCL.Core.IO.Net.Http;

/// <summary>Rebinds the proxy after configuration edits and releases in-memory credentials on vault lock.</summary>
public static class HttpProxyConfiguration
{
    private static bool _installed;
    private static readonly object Gate = new();

    [RegisterConfigEvent]
    public static ConfigEventRegistry OnProxySettingsChanged => new(Config.Network.HttpProxy,
        _ => { if (_installed) Refresh(); }, ConfigEvent.Update);

    public static void Install()
    {
        lock (Gate)
        {
            if (_installed) return;
            CredentialVaultService.StateChanged += OnVaultChanged;
            CredentialVaultService.Locking += OnVaultLocking;
            ConfigurationPolicy.Changed += Refresh;
            _installed = true;
        }
        Refresh();
    }

    public static void Uninstall()
    {
        lock (Gate)
        {
            if (!_installed) return;
            _installed = false;
            CredentialVaultService.StateChanged -= OnVaultChanged;
            CredentialVaultService.Locking -= OnVaultLocking;
            ConfigurationPolicy.Changed -= Refresh;
            HttpProxyManager.Instance.ApplyConfiguration(HttpProxyManager.ProxyMode.SystemProxy, null, null);
        }
    }

    private static void OnVaultChanged(object? sender, EventArgs e) => Refresh();
    private static void OnVaultLocking(object? sender, EventArgs e) => Apply(Config.Network.HttpProxy.Type, "", "", "", false);

    public static void Refresh()
    {
        if (!ConfigService.IsInitialized) return;
        var unlocked = CredentialVaultService.IsUnlocked;
        Apply(Config.Network.HttpProxy.Type, unlocked ? Config.Network.HttpProxy.CustomAddress : "",
            unlocked ? Config.Network.HttpProxy.CustomUsername : "", unlocked ? Config.Network.HttpProxy.CustomPassword : "", unlocked);
    }

    public static void Apply(int configuredMode, string address, string username, string password, bool credentialsUnlocked)
    {
        var mode = configuredMode switch { 0 => HttpProxyManager.ProxyMode.NoProxy, 2 => HttpProxyManager.ProxyMode.CustomProxy, _ => HttpProxyManager.ProxyMode.SystemProxy };
        Uri? uri = null;
        ICredentials? credentials = null;
        if (mode == HttpProxyManager.ProxyMode.CustomProxy)
        {
            if (credentialsUnlocked && Uri.TryCreate(address.Contains("://", StringComparison.Ordinal) ? address : "http://" + address, UriKind.Absolute, out var candidate)
                && candidate.Scheme is "http" or "https" or "socks4" or "socks5" && !string.IsNullOrWhiteSpace(candidate.Host))
            {
                uri = candidate;
                if (!string.IsNullOrEmpty(username)) credentials = new NetworkCredential(username, password);
            }
            else
            {
                // Keep custom mode closed while its vault is locked instead of silently sending direct requests.
                uri = new Uri("http://127.0.0.1:9");
            }
        }
        HttpProxyManager.Instance.ApplyConfiguration(mode, uri, credentials);
    }
}
