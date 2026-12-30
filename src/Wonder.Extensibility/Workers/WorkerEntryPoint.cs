// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Diagnostics;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.Loader;
using Wonder.ToolSdk;
using Wonder.Extensibility.Packages;

namespace Wonder.Extensibility.Workers;

/// <summary>Runs before desktop initialization. No launcher settings, accounts or services are constructed here.</summary>
internal static class WorkerEntryPoint
{
    internal const string Switch = "--plugin-worker";

    internal static int Run(string[] args)
    {
        if (args.Length != 4 || !int.TryParse(args[3], out var pid) || pid == Environment.ProcessId) return 2;
        try
        {
            using var parent = Process.GetProcessById(pid);
            parent.Exited += (_, _) => Environment.Exit(0);
            parent.EnableRaisingEvents = true;
            using var receive = new AnonymousPipeClientStream(PipeDirection.In, args[1]);
            using var send = new AnonymousPipeClientStream(PipeDirection.Out, args[2]);
            var package = ExtensionArchive.Inspect(WorkerWire.Read(receive, ExtensionArchive.MaxZipBytes)) as WorkerPackage
                ?? throw new InvalidDataException("Expected a tool ZIP.");
            return Serve(package, receive, send);
        }
        catch (EndOfStreamException) { return 0; }
        catch (Exception) { return 1; }
    }

    private static int Serve(WorkerPackage package, Stream receive, Stream send)
    {
        using var lifetime = new CancellationTokenSource();
        var bindings = new Activation();
        IWonderExtension? tool = null;
        long id = 0;
        try
        {
            var loader = new ToolLoader(package);
            var assembly = loader.LoadFromAssemblyName(new AssemblyName(package.Payload.EntryName));
            var type = assembly.GetType(package.Manifest.Worker.Type, throwOnError: true)!;
            if (!type.IsVisible || type.IsAbstract || !typeof(IWonderExtension).IsAssignableFrom(type))
                throw new InvalidDataException("The entry must implement IWonderExtension.");
            tool = (IWonderExtension)Activator.CreateInstance(type)!;
            tool.ActivateAsync(bindings, lifetime.Token).AsTask().GetAwaiter().GetResult();
            var apps = package.Manifest.Contributions.Applications;
            bindings.Complete(apps.Select(app => app.Id), apps.SelectMany(app => app.Commands),
                package.Manifest.Contributions.Importers.Select(item => item.Id),
                package.Manifest.Contributions.Diagnostics.Select(item => item.Id),
                package.Manifest.Contributions.Sources.Select(item => item.Id));
            WorkerWire.Send(send, new WorkerResponse(0));
            while (true)
            {
                var call = WorkerWire.Receive<WorkerCall>(receive);
                id = call.Id;
                if (call.Import is not null)
                {
                    var report = bindings.Importers[call.Service!](call.Import);
                    WorkerWire.Send(send, new WorkerResponse(id, Imported: report));
                }
                else if (call.Diagnose is not null)
                {
                    var report = bindings.Diagnostics[call.Service!](call.Diagnose);
                    WorkerWire.Send(send, new WorkerResponse(id, Diagnosis: report));
                }
                else if (call.Search is not null)
                {
                    var page = bindings.Shelves[call.Service!](call.Search);
                    WorkerWire.Send(send, new WorkerResponse(id, Page: page));
                }
                else if (call.Input is null) throw new InvalidDataException("Missing tool input.");
                else if (call.Command is null)
                {
                    var view = bindings.Views[call.Input.Application](call.Input);
                    WorkerWire.Send(send, new WorkerResponse(id, View: view));
                }
                else
                {
                    var invoke = new ToolInvocation(call.Input, call.Command, call.OperationId!, call.Value);
                    var task = bindings.Commands[call.Command](invoke, lifetime.Token);
                    WorkerWire.Send(send, new WorkerResponse(id, Result: task.AsTask().GetAwaiter().GetResult()));
                }
            }
        }
        catch (EndOfStreamException) { return 0; }
        catch (Exception error)
        {
            var message = error.GetBaseException().Message;
            WorkerWire.Send(send, new WorkerResponse(id, Error: message[..Math.Min(300, message.Length)]));
            return 1;
        }
        finally
        {
            lifetime.Cancel();
            if (tool is IAsyncDisposable asyncDisposable) asyncDisposable.DisposeAsync().AsTask().GetAwaiter().GetResult();
            else (tool as IDisposable)?.Dispose();
        }
    }

    private sealed class ToolLoader(WorkerPackage package) : AssemblyLoadContext(package.Manifest.Id)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name is not { } id || !package.Payload.Assemblies.TryGetValue(id, out var bytes)) return null;
            using var stream = new MemoryStream(bytes, writable: false);
            return LoadFromStream(stream);
        }
    }
}
