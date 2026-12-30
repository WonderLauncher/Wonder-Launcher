// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Threading;
using Wonder.Extensibility.Workers;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

internal sealed partial class WorkerTools
{
    // One lease covers the call even if the user closes the page. Once dispatched, a read-only
    // query drains its reply so cancellation never breaks another view sharing the same worker.
    internal Task<T> QueryAsync<T>(WorkerSlot slot, WorkerCall query, Func<WorkerResponse, T> validate, CancellationToken ct)
    {
        Dispatcher.UIThread.VerifyAccess();
        ct.ThrowIfCancellationRequested();
        return Run().WaitAsync(ct);

        async Task<T> Run()
        {
            var worker = slot.Worker;
            slot.Retain();
            try
            {
                await slot.BeginAsync();
                var reply = await worker.QueryAsync(query, CancellationToken.None);
                var result = validate(reply);
                if (!slot.Owns(worker)) throw new InvalidOperationException(Tr("工具已停用。"));
                await slot.ConfirmAsync();
                if (!slot.Owns(worker)) throw new InvalidOperationException(Tr("工具已停用。"));
                return result;
            }
            catch (Exception error)
            {
                slot.Fail(worker, error.Message);
                throw;
            }
            finally { slot.Release(); }
        }
    }
}
