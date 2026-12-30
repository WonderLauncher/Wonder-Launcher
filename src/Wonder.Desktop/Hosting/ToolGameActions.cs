// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Extensibility.Games;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Hosting;

/// <summary>The shell and all desktop applications share one in-flight action per tool, target and channel.
/// Keep the last receipt when a view closes or its worker is restarted. Never replay an unknown action.</summary>
internal sealed class ToolGameActions
{
    internal sealed record Receipt(GameWorld World, string Id, bool Sending, bool Unknown, string Message);
    private readonly Dictionary<(string Instance, GameProtocol Protocol), Receipt> _receipts = [];
    internal event Action? Changed;

    internal Receipt? Find(GameWorld world, GameProtocol protocol) =>
        _receipts.GetValueOrDefault((world.InstanceId, protocol)) is { } found && found.World == world ? found : null;

    internal async Task SendAsync(GameSessions games, GameWorld world, GameProtocol channel, string action, object body, string id)
    {
        var last = Find(world, channel);
        if (last?.Sending == true || last?.Unknown == true && action != "inspect" ||
            action == "inspect" && (last?.Unknown != true || last.Id != id)) return;
        var key = (world.InstanceId, channel);
        var pending = new Receipt(world, id, true, false, Tr("正在等待游戏确认…"));
        _receipts[key] = pending;
        Changed?.Invoke();
        GameReply reply = new(id, GameOutcome.Unknown);
        try { reply = await games.SendAsync(world, channel, action, body, id); }
        finally
        {
            if (ReferenceEquals(_receipts.GetValueOrDefault(key), pending))
            {
                _receipts[key] = pending with
                {
                    Sending = false,
                    Unknown = reply.Outcome == GameOutcome.Unknown && reply.Detail != "expired",
                    Message = Describe(reply)
                };
                Changed?.Invoke();
            }
        }
    }

    private static string Describe(GameReply reply) => reply.Outcome switch
    {
        GameOutcome.Applied => Tr("游戏已确认操作。"),
        GameOutcome.Unknown when reply.Detail == "expired" => Tr("原操作记录已过期，请核对游戏状态。"),
        GameOutcome.Unknown => Tr("结果尚未确认，请回到游戏后查询原操作。"),
        GameOutcome.StaleTarget => Tr("游戏目标已变化，请重新确认。"),
        GameOutcome.Busy => Tr("游戏繁忙，请稍后再试。"),
        _ => Tr("游戏拒绝或无法执行此操作。")
    };
}
