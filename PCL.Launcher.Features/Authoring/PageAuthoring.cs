using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using PCL.Core.App;
using PCL.Core.App.Configuration;
using PCL.Core.App.Localization;
using PCL.Core.App.Storage;
using PCL.Core.UI;
using PCL.Core.Utils;
using PCL.Core.Utils.Secret;
using PCL.Launcher.Authoring;
using PCL.Navigation;
using PCL.UI.Controls;

namespace PCL.Launcher.Features.Authoring;

/// <summary>Composes precompiled feature files; neither a compiler nor SDK is required on the user's PC.</summary>
public sealed class PageAuthoring : MyPageRight
{
    private readonly TextBlock _identity = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _dependencies = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _featureList = new() { Spacing = 4 };
    private readonly StackPanel _ruleList = new() { Spacing = 4 };
    private readonly TextBox _templatePath = new() { Text = Basics.ExecutableDirectory };
    private readonly TextBox _destination = new();
    private readonly TextBox _name = new() { Text = "PCL Ice Edition" };
    private readonly TextBox _settingKey = new();
    private readonly TextBox _settingValue = new() { Text = "true" };
    private readonly TextBox _settingInstance = new();
    private readonly CheckBox _includeData = new();
    private readonly CheckBox _includeCredentials = new();
    private readonly Button _export = new();
    private readonly Button _cancel = new();
    private readonly StackPanel _form = new() { Spacing = 12 };
    private readonly Dictionary<string, CheckBox> _features = new(StringComparer.Ordinal);
    private readonly List<FixedConfigurationValue> _settings = [];
    private AuthoringService? _service;
    private CancellationTokenSource? _operation;

    public PageAuthoring()
    {
        var panel = new StackPanel { Margin = new Thickness(24), Spacing = 16 };
        panel.Children.Add(new TextBlock { Text = Lang.Text("Authoring.Title"), FontSize = 22 });
        panel.Children.Add(new TextBlock { Text = Lang.Text("Authoring.Description"), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(_form);
        AddField(_form, "Authoring.Template", _templatePath);
        var choose = new Button { Content = Lang.Text("Authoring.ChooseTemplate") };
        choose.Click += async (_, _) =>
        {
            var path = await SystemDialogs.SelectFolderAsync(Lang.Text("Authoring.Template"));
            if (string.IsNullOrWhiteSpace(path)) return;
            _templatePath.Text = path;
            await LoadTemplateAsync();
        };
        _form.Children.Add(choose);
        _form.Children.Add(_identity);
        _form.Children.Add(new TextBlock { Text = Lang.Text("Authoring.Features"), FontSize = 17 });
        var select = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        foreach (var pair in new[] { ("Authoring.SelectAll", true), ("Authoring.SelectNone", false) })
        {
            var button = new Button { Content = Lang.Text(pair.Item1) };
            button.Click += (_, _) => { foreach (var box in _features.Values) box.IsChecked = pair.Item2; RefreshDependencies(); };
            select.Children.Add(button);
        }
        _form.Children.Add(select);
        _form.Children.Add(_featureList);
        _form.Children.Add(_dependencies);
        _form.Children.Add(new TextBlock { Text = Lang.Text("Authoring.Preset"), FontSize = 17 });
        AddField(_form, "Authoring.Name", _name);
        var capture = new Button { Content = Lang.Text("Authoring.CaptureSettings") };
        capture.Click += (_, _) =>
        {
            try
            {
                var instance = string.IsNullOrWhiteSpace(_settingInstance.Text) ? null : _settingInstance.Text.Trim();
                var preset = PresetCapture.Capture(_name.Text ?? "PCL Ice Edition", StorageLayout.Current.Root, instance);
                _settings.Clear(); _settings.AddRange(preset.Settings); RefreshRules();
                _status.Text = Lang.Text("Authoring.SettingsCount") + ": " + _settings.Count;
            }
            catch (Exception ex) { _status.Text = Lang.Text("Authoring.Error") + ": " + ex.Message; }
        };
        _form.Children.Add(capture);
        var clear = new Button { Content = Lang.Text("Authoring.ClearSettings") };
        clear.Click += (_, _) => { _settings.Clear(); RefreshRules(); };
        _form.Children.Add(clear);
        var loadRecipe = new Button { Content = Lang.Text("Authoring.LoadRecipe") };
        loadRecipe.Click += async (_, _) => await LoadRecipeAsync();
        var saveRecipe = new Button { Content = Lang.Text("Authoring.SaveRecipe") };
        saveRecipe.Click += async (_, _) => await SaveRecipeAsync();
        _form.Children.Add(loadRecipe); _form.Children.Add(saveRecipe);
        AddField(_form, "Authoring.SettingKey", _settingKey);
        AddField(_form, "Authoring.SettingValue", _settingValue);
        AddField(_form, "Authoring.SettingInstance", _settingInstance);
        var add = new Button { Content = Lang.Text("Authoring.AddSetting") };
        add.Click += (_, _) => AddSetting();
        _form.Children.Add(add);
        _form.Children.Add(_ruleList);
        _includeData.Content = Lang.Text("Authoring.IncludeData");
        _includeCredentials.Content = Lang.Text("Authoring.IncludeCredentials");
        _includeData.IsCheckedChanged += (_, _) => _includeCredentials.IsEnabled = _includeData.IsChecked == true;
        _includeCredentials.IsEnabled = false;
        _form.Children.Add(_includeData);
        _form.Children.Add(_includeCredentials);
        _form.Children.Add(new TextBlock { Text = Lang.Text("Authoring.DataDescription"), TextWrapping = TextWrapping.Wrap });
        AddField(_form, "Authoring.Destination", _destination);
        var destination = new Button { Content = Lang.Text("Authoring.Destination") };
        destination.Click += async (_, _) =>
        {
            var parent = await SystemDialogs.SelectFolderAsync(Lang.Text("Authoring.Destination"));
            if (!string.IsNullOrWhiteSpace(parent)) _destination.Text = Path.Combine(parent, "PCL-Ice-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        };
        _form.Children.Add(destination);
        _export.Content = Lang.Text("Authoring.Export");
        _export.Click += async (_, _) => await ExportAsync();
        _form.Children.Add(_export);
        _cancel.Content = Lang.Text("Authoring.Cancel");
        _cancel.IsEnabled = false;
        _cancel.Click += (_, _) => _operation?.Cancel();
        panel.Children.Add(_cancel);
        panel.Children.Add(_status);
        var scroll = new MyScrollViewer { Content = panel };
        PanScroll = scroll;
        Child = scroll;
        DetachedFromVisualTree += (_, _) => _operation?.Cancel();
    }

    public override void OnNavigatedTo(PageParameter? parameter)
    {
        if (_service is null && _operation is null) _ = LoadTemplateAsync();
    }

    public override void OnNavigatedFrom() => _operation?.Cancel();

    private async Task LoadTemplateAsync()
    {
        if (_operation is not null) return;
        _form.IsEnabled = false;
        _status.Text = Lang.Text("Authoring.Validating");
        try
        {
            var path = _templatePath.Text ?? "";
            var service = await Task.Run(() => new AuthoringService(path));
            _service = service;
            _identity.Text = Lang.Text("Authoring.TemplateIdentity") + ": " + service.Template.BuildId + " / " + service.Template.Rid + " / " + service.Template.RuntimeFlavor;
            _features.Clear(); _featureList.Children.Clear();
            foreach (var module in service.Template.Modules.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                var box = new CheckBox { Content = module.Id, IsChecked = true };
                box.IsCheckedChanged += (_, _) => RefreshDependencies();
                _features.Add(module.Id, box); _featureList.Children.Add(box);
            }
            RefreshDependencies();
            _status.Text = Lang.Text("Authoring.Ready");
        }
        catch (Exception ex) { _service = null; _status.Text = Lang.Text("Authoring.Error") + ": " + ex.Message; }
        finally { _form.IsEnabled = true; _export.IsEnabled = _service is not null; }
    }

    private string[] SelectedIds() => _features.Where(x => x.Value.IsChecked == true).Select(x => x.Key).ToArray();
    private void RefreshDependencies()
    {
        if (_service is null) return;
        var selected = SelectedIds();
        var required = _service.ResolveSelection(selected).Select(x => x.Id).Except(selected, StringComparer.Ordinal);
        _dependencies.Text = Lang.Text("Authoring.Dependencies") + ": " + string.Join(", ", required);
    }

    private void AddSetting()
    {
        try
        {
            var key = _settingKey.Text?.Trim() ?? "";
            if (!PresetSettingCatalog.IsPreference(key) || !ConfigService.TryGetConfigItemNoType(key, out var item)
                || item.Source == ConfigSource.SharedEncrypt) throw new InvalidOperationException(Lang.Text("Authoring.UnknownSetting"));
            using var document = JsonDocument.Parse(_settingValue.Text ?? "null");
            var value = document.RootElement.Clone();
            _ = value.Deserialize(item.Type, JsonCompat.SerializerOptions);
            var instance = string.IsNullOrWhiteSpace(_settingInstance.Text) ? null : _settingInstance.Text.Trim();
            var rule = new FixedConfigurationValue(key, item.Source, value, instance);
            new PresetConfigurationPolicy(StorageLayout.Current.Root, new[] { rule });
            _settings.RemoveAll(x => x.Key == key && x.Source == item.Source && x.Instance == instance);
            _settings.Add(rule); RefreshRules();
            _status.Text = Lang.Text("Authoring.Ready");
        }
        catch (Exception ex) { _status.Text = Lang.Text("Authoring.InvalidValue") + ": " + ex.Message; }
    }

    private void RefreshRules()
    {
        _ruleList.Children.Clear();
        foreach (var rule in _settings)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            row.Children.Add(new TextBlock { Text = rule.Key + " = " + rule.Value.GetRawText() + (rule.Instance is null ? "" : " @ " + rule.Instance), TextWrapping = TextWrapping.Wrap });
            var remove = new Button { Content = Lang.Text("Authoring.RemoveSetting") };
            remove.Click += (_, _) => { _settings.Remove(rule); RefreshRules(); };
            row.Children.Add(remove); _ruleList.Children.Add(row);
        }
    }

    private async Task LoadRecipeAsync()
    {
        try
        {
            var path = await SystemDialogs.SelectFileAsync("JSON|*.json", Lang.Text("Authoring.LoadRecipe"));
            if (string.IsNullOrWhiteSpace(path)) return;
            var preset = DistributionPreset.Read(path).Validate(StorageLayout.Current.Root);
            _name.Text = preset.Name; _settings.Clear(); _settings.AddRange(preset.Settings); RefreshRules();
        }
        catch (Exception ex) { _status.Text = Lang.Text("Authoring.Error") + ": " + ex.Message; }
    }

    private async Task SaveRecipeAsync()
    {
        try
        {
            var path = await SystemDialogs.SelectSaveFileAsync(Lang.Text("Authoring.SaveRecipe"), DistributionPreset.FileName, "JSON|*.json");
            if (string.IsNullOrWhiteSpace(path)) return;
            new DistributionPreset { Name = _name.Text ?? "PCL Ice Edition", Settings = _settings.ToArray() }.Validate(StorageLayout.Current.Root).Write(path);
        }
        catch (Exception ex) { _status.Text = Lang.Text("Authoring.Error") + ": " + ex.Message; }
    }

    private async Task ExportAsync()
    {
        if (_operation is not null || _service is null) return;
        using var operation = new CancellationTokenSource();
        _operation = operation; _form.IsEnabled = false; _cancel.IsEnabled = true;
        try
        {
            var includeData = _includeData.IsChecked == true;
            var credentials = includeData && _includeCredentials.IsChecked == true;
            if (credentials) await CredentialVaultService.LockAsync(operation.Token);
            var request = new AuthoringRequest
            {
                Destination = _destination.Text ?? "", ModuleIds = SelectedIds(),
                Preset = new DistributionPreset { Name = _name.Text ?? "PCL Ice Edition", Settings = _settings.ToArray() },
                SourceDataRoot = includeData ? StorageLayout.Current.Root : null, PresetSourceRoot = StorageLayout.Current.Root, IncludeCredentials = credentials
            };
            var progress = new Progress<AuthoringProgress>(p => _status.Text = Lang.Text("Authoring.Phase." + p.Phase)
                + $" {p.Completed}/{p.Total}" + (p.RelativePath is null ? "" : "  " + p.RelativePath));
            var result = await _service.ExportAsync(request, progress, operation.Token);
            _status.Text = Lang.Text("Authoring.Completed") + ": " + result.Destination;
        }
        catch (OperationCanceledException) { _status.Text = Lang.Text("Common.Action.Cancel"); }
        catch (Exception ex) { _status.Text = Lang.Text("Authoring.Error") + ": " + ex.Message; }
        finally { _operation = null; _form.IsEnabled = true; _cancel.IsEnabled = false; }
    }

    private static void AddField(StackPanel panel, string key, Control control)
    {
        panel.Children.Add(new TextBlock { Text = Lang.Text(key), TextWrapping = TextWrapping.Wrap }); panel.Children.Add(control);
    }
}
