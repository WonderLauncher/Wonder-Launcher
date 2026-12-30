// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Diagnostics;
using System.IO.Pipes;
using System.Reflection;
using Wonder.ToolSdk;
using Wonder.Extensibility.Packages;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Workers;

/// <summary>One activation, one process. Serialize the request/reply stream and never wait for it on the UI thread.</summary>
internal sealed class WorkerProcess(WorkerPackage package) : IDisposable
{
    private readonly SemaphoreSlim _serial = new(1);
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private Child? _child;
    private int _queued;
    private long _next;
    private bool _disposed;
    internal event Action? Stopped;
    internal int? ProcessId { get { lock (_gate) return _child?.Id; } }

    internal async Task<ToolView> RenderAsync(ToolSnapshot input, CancellationToken stop)
    {
        var reply = await CallAsync(new(Interlocked.Increment(ref _next), input, null, null, null), stop).ConfigureAwait(false);
        return reply.View ?? throw new InvalidDataException(Tr("工具没有返回界面。"));
    }

    internal async Task<ToolResult> InvokeAsync(ToolInvocation action, CancellationToken stop)
    {
        var call = new WorkerCall(Interlocked.Increment(ref _next), action.Snapshot, action.Command, action.OperationId, action.Value);
        var reply = await CallAsync(call, stop).ConfigureAwait(false);
        return reply.Result ?? throw new InvalidDataException(Tr("工具没有返回操作结果。"));
    }

    internal async Task<WorkerResponse> QueryAsync(WorkerCall query, CancellationToken stop) =>
        await CallAsync(query with { Id = Interlocked.Increment(ref _next) }, stop).ConfigureAwait(false);

    private async Task<WorkerResponse> CallAsync(WorkerCall call, CancellationToken stop)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop, _stop.Token);
        if (Interlocked.Increment(ref _queued) > 32)
        {
            Interlocked.Decrement(ref _queued);
            throw new InvalidOperationException(Tr("工具繁忙，请稍后再试。"));
        }
        try
        {
            await _serial.WaitAsync(linked.Token).ConfigureAwait(false);
            try
            {
                return await Task.Run(() => Exchange(call), linked.Token)
                    .WaitAsync(TimeSpan.FromSeconds(10), linked.Token).ConfigureAwait(false);
            }
            catch
            {
                Dispose();
                throw;
            }
            finally { _serial.Release(); }
        }
        finally { Interlocked.Decrement(ref _queued); }
    }

    private WorkerResponse Exchange(WorkerCall call)
    {
        // Exchange is serialized. Keep Process.Start out of the lock used by UI stop/status.
        Child? child;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            child = _child;
        }
        if (child is null)
        {
            child = new Child(() => Stopped?.Invoke());
            lock (_gate)
            {
                if (_disposed)
                {
                    _ = Task.Run(child.Close);
                    throw new ObjectDisposedException(nameof(WorkerProcess));
                }
                _child = child;
            }
            WorkerWire.Write(child.Send, package.Archive, ExtensionArchive.MaxZipBytes);
            _ = child.ReceiveReply(0);
        }
        WorkerWire.Send(child.Send, call);
        return child.ReceiveReply(call.Id);
    }

    public void Dispose()
    {
        Child? child;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            child = _child;
            _child = null;
        }
        _stop.Cancel();
        if (child is not null) _ = Task.Run(child.Close);
    }

    private sealed class Child
    {
        internal readonly AnonymousPipeServerStream Send = new(PipeDirection.Out, HandleInheritability.Inheritable);
        private readonly AnonymousPipeServerStream _receive = new(PipeDirection.In, HandleInheritability.Inheritable);
        private readonly Process _process;
        internal int Id => _process.Id;

        internal Child(Action onExit)
        {
            var desktop = Assembly.GetEntryAssembly()?.GetName().Name == "Wonder.Desktop";
            var self = Environment.ProcessPath ?? throw new InvalidOperationException(Tr("无法定位工具宿主。"));
            var useDotnet = !desktop || Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
            var start = new ProcessStartInfo(useDotnet ? "dotnet" : self)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
            };
            if (useDotnet) start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Wonder.Desktop.dll"));
            start.ArgumentList.Add(WorkerEntryPoint.Switch);
            start.ArgumentList.Add(Send.GetClientHandleAsString());
            start.ArgumentList.Add(_receive.GetClientHandleAsString());
            start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // Do not copy arbitrary credentials, launcher options, or per-game tickets into a tool.
            // This limits incidental disclosure. The process still has the OS rights of the current user.
            start.Environment.Clear();
            foreach (var name in new[] {
                "SystemRoot", "WINDIR", "SystemDrive", "ComSpec", "PATH", "PATHEXT",
                "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "ProgramData",
                "TEMP", "TMP", "TMPDIR", "USERPROFILE", "HOME", "APPDATA", "LOCALAPPDATA",
                "LANG", "LANGUAGE", "LC_ALL", "LC_CTYPE", "TZ", "PROCESSOR_ARCHITECTURE",
                "DOTNET_ROOT", "DOTNET_ROOT_X64", "DOTNET_ROOT_X86", "DOTNET_ROOT_ARM64",
                "DOTNET_BUNDLE_EXTRACT_BASE_DIR"
            })
                if (Environment.GetEnvironmentVariable(name) is { } value) start.Environment[name] = value;
            start.WorkingDirectory = AppContext.BaseDirectory;
            try
            {
                _process = Process.Start(start) ?? throw new InvalidOperationException(Tr("无法启动工具进程。"));
                _process.Exited += (_, _) => onExit();
                _process.EnableRaisingEvents = true;
                Send.DisposeLocalCopyOfClientHandle();
                _receive.DisposeLocalCopyOfClientHandle();
                _process.StandardInput.Close();
                _ = _process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
                _ = _process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            }
            catch
            {
                Send.Dispose();
                _receive.Dispose();
                throw;
            }
        }

        internal WorkerResponse ReceiveReply(long id)
        {
            var response = WorkerWire.Receive<WorkerResponse>(_receive);
            if (response.Id != id) throw new InvalidDataException(Tr("工具响应与请求不一致。"));
            if (response.Error is not null) throw new InvalidOperationException(response.Error);
            return response;
        }

        internal void Close()
        {
            try
            {
                Send.Dispose();
                if (!_process.WaitForExit(750)) _process.Kill();
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally
            {
                _receive.Dispose();
                _process.Dispose();
            }
        }
    }
}
