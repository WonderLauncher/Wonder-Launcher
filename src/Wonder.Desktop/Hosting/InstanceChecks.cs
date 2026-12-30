// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Wonder.Application;
using Wonder.Core;
using Wonder.Extensibility.Packages;
using Wonder.ToolSdk;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

internal sealed class InstanceChecks : IDisposable
{
    private readonly WorkerTools _tools;
    private readonly InstanceService _service;
    private readonly TabControl _tabs;
    private readonly TabItem _tab = new() { Header = Tr("扩展诊断") };
    private readonly StackPanel _rows = new() { Spacing = 12 };
    private readonly Button _run;
    private GameInstance? _instance;
    private CancellationTokenSource? _reading;
    private long _revision = -1;

    internal InstanceChecks(WorkerTools tools, TabControl tabs, InstanceService service)
    {
        _service = service;
        _tools = tools;
        _tabs = tabs;
        var name = Tr("运行扩展诊断");
        _run = PageStyles.Button(name, name, () => UiOperation.Start(RunAsync));
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(0, 14, 10, 12) };
        body.Children.Add(PageStyles.Hint(Tr("检查当前打开的实例。只向已启用的诊断工具发送配置摘要，不含目录、账号、日志和完整启动参数。")));
        body.Children.Add(_run);
        body.Children.Add(_rows);
        _tab.Content = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        tools.Changed += Update;
        Update();
    }

    internal void Select() { if (_tabs.Items.Contains(_tab)) _tabs.SelectedItem = _tab; }

    internal void Show(GameInstance? instance, long revision)
    {
        if (_instance?.Id != instance?.Id || revision != _revision) Reset();
        _instance = instance;
        _revision = revision;
    }

    private void Update()
    {
        Reset();
        var any = _tools.Active.Any(s => s.Package.Manifest.Contributions.Diagnostics.Length > 0);
        if (any && !_tabs.Items.Contains(_tab)) _tabs.Items.Add(_tab);
        else if (!any && _tabs.Items.Contains(_tab))
        {
            if (_tabs.SelectedItem == _tab) _tabs.SelectedIndex = 0;
            _tabs.Items.Remove(_tab);
        }
    }

    private void Reset()
    {
        _reading?.Cancel();
        _reading = null;
        _rows.Children.Clear();
        _run.IsEnabled = true;
    }

    private async Task RunAsync()
    {
        if (_instance is not { } instance || _reading != null) return;
        using var scope = _reading = new CancellationTokenSource();
        var stop = scope.Token;
        _run.IsEnabled = false;
        _rows.Children.Clear();
        try
        {
            var facts = await Task.Run(() => Inspect(instance, stop), stop);
            if (stop.IsCancellationRequested) return;
            if (facts.Partial) _rows.Children.Add(PageStyles.Hint(Tr("部分模组无法检查，结果只包含可读文件。")));
            var checkedCount = 0;
            foreach (var slot in _tools.Active.ToArray())
            foreach (var check in slot.Package.Manifest.Contributions.Diagnostics)
            {
                stop.ThrowIfCancellationRequested();
                var block = new StackPanel { Spacing = 6 };
                block.Children.Add(PageStyles.SectionTitle(check.Title));
                block.Children.Add(PageStyles.Hint(slot.Package.Reference.Id + " · " + instance.Name));
                try
                {
                    var report = await _tools.QueryAsync(slot, new(0, Service: check.Id, Diagnose: facts),
                        reply => Validate(reply.Diagnosis), stop);
                    checkedCount++;
                    foreach (var item in report.Findings)
                    {
                        block.Children.Add(item.Warning ? PageStyles.Error(item.Title) : PageStyles.Body(item.Title, TextTone.Accent));
                        block.Children.Add(PageStyles.Body(item.Advice, selectable: true));
                    }
                }
                catch (Exception error) when (!stop.IsCancellationRequested) { block.Children.Add(PageStyles.Error(error.Message)); }
                if (!stop.IsCancellationRequested) _rows.Children.Add(PageStyles.Card(block));
            }
            if (checkedCount > 0 && !stop.IsCancellationRequested)
                AddLaunch(instance, _revision);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception error) when (!stop.IsCancellationRequested) { _rows.Children.Add(PageStyles.Error(error.Message)); }
        catch (Exception) when (stop.IsCancellationRequested) { }
        finally
        {
            if (_reading == scope)
            {
                _reading = null;
                _run.IsEnabled = true;
            }
        }
    }

    private void AddLaunch(GameInstance instance, long revision)
    {
        var label = TrFormat($"启动已检查的实例 · {instance.Name}");
        var status = PageStyles.Hint(Tr("使用当前账户启动，不更改桌面选中的实例。"));
        var target = new LaunchTarget(instance.Id, revision, Guid.NewGuid());
        Button? launch = null;
        launch = PageStyles.Button(label, label, () =>
        {
            var attempt = _service.RequestLaunch(target);
            status.Text = attempt.Decision switch
            {
                LaunchDecision.Busy => Tr("已有任务进行中，请稍后再试。"),
                LaunchDecision.Stale => Tr("实例设置已变化，请重新诊断。"),
                LaunchDecision.Accepted => Tr("已提交启动，可在启动日志查看进度。"),
                _ => _service.Error ?? Tr("无法启动当前实例。")
            };
            if (attempt.Decision == LaunchDecision.Accepted)
            {
                launch!.IsEnabled = false;
                UiOperation.Start(() => attempt.Completion);
            }
        });
        _rows.Children.Add(launch);
        _rows.Children.Add(status);
    }

    private static InstanceFacts Inspect(GameInstance instance, CancellationToken ct)
    {
        var settings = instance.EffectiveSettings;
        var folder = Path.Combine(settings.GameDirectory ?? instance.DefaultGameDirectory, "mods");
        var count = 0;
        var api = false;
        var partial = false;
        if (Directory.Exists(folder))
        {
            if (File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint)) partial = true;
            else foreach (var jar in Directory.EnumerateFiles(folder, "*.jar"))
            {
                ct.ThrowIfCancellationRequested();
                if (count == 1024) { partial = true; break; }
                try
                {
                    var attributes = File.GetAttributes(jar);
                    if (Path.GetFileName(jar).StartsWith('.') || attributes.HasFlag(FileAttributes.Hidden)) continue;
                    if (attributes.HasFlag(FileAttributes.ReparsePoint)) { partial = true; continue; }
                    count++;
                    api |= FabricModule.ReadModId(jar) == "fabric-api";
                }
                catch (Exception error) when (ExtensionStore.IsPackageError(error)) { partial = true; }
            }
        }
        return new(instance.GameVersion, instance.ModLoaders.Select(m => m.Name).ToArray(), settings.MinimumMemoryMb!.Value,
            settings.MaximumMemoryMb!.Value, settings.JavaPath != null, instance.MetadataPaths.Count(p => !File.Exists(p)),
            count, api, partial, System.Globalization.CultureInfo.CurrentUICulture.Name);
    }

    private static DiagnosticReport Validate(DiagnosticReport? output)
    {
        if (output?.Findings is not { Length: > 0 and <= 24 } || output.Findings.Any(item => item == null ||
            !ExtensionArchive.ValidText(item.Title, 100) || !ExtensionArchive.ValidText(item.Advice, 1024)))
            throw new InvalidDataException(Tr("诊断工具返回了无效结果。"));
        return output;
    }

    public void Dispose()
    {
        _tools.Changed -= Update;
        Reset();
    }
}
