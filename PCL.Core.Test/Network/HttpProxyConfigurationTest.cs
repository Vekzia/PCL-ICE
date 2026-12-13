using System;
using System.Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Core.IO.Net.Http;

namespace PCL.Core.Test.Network;

[TestClass]
[DoNotParallelize]
public class HttpProxyConfigurationTest
{
    [TestCleanup]
    public void Cleanup() => HttpProxyManager.Instance.ApplyConfiguration(HttpProxyManager.ProxyMode.SystemProxy, null, null);

    [TestMethod]
    public void CustomProxyAndCredentialsAreAppliedTogetherAndClearedOnLock()
    {
        HttpProxyConfiguration.Apply(2, "proxy.example.test:8080", "synthetic-user", "synthetic-password", true);
        Assert.AreEqual(HttpProxyManager.ProxyMode.CustomProxy, HttpProxyManager.Instance.Mode);
        Assert.AreEqual(new Uri("http://proxy.example.test:8080"), HttpProxyManager.Instance.GetProxy(new Uri("https://api.example.test")));
        var credential = HttpProxyManager.Instance.Credentials!.GetCredential(new Uri("http://proxy.example.test:8080"), "Basic");
        Assert.AreEqual("synthetic-user", credential!.UserName);
        HttpProxyConfiguration.Apply(2, "proxy.example.test:8080", "synthetic-user", "synthetic-password", false);
        Assert.AreEqual(HttpProxyManager.ProxyMode.CustomProxy, HttpProxyManager.Instance.Mode);
        Assert.IsNull(HttpProxyManager.Instance.Credentials);
        Assert.AreEqual(new Uri("http://127.0.0.1:9"), HttpProxyManager.Instance.CustomProxyAddress);
    }

    [TestMethod]
    public void SystemAndDirectModeDoNotRetainCustomSecrets()
    {
        HttpProxyConfiguration.Apply(2, "https://proxy.example.test:8443", "synthetic-user", "synthetic-password", true);
        HttpProxyConfiguration.Apply(0, "", "", "", true);
        Assert.IsNull(HttpProxyManager.Instance.CustomProxyCredentials);
        Assert.IsNull(HttpProxyManager.Instance.CustomProxyAddress);
        Assert.IsNull(HttpProxyManager.Instance.GetProxy(new Uri("https://api.example.test")));
        HttpProxyConfiguration.Apply(1, "", "", "", false);
        Assert.AreEqual(HttpProxyManager.ProxyMode.SystemProxy, HttpProxyManager.Instance.Mode);
    }
}
