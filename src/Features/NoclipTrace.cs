using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;

namespace SharpTimer;

// Temporary diagnostic for "/nc holds the player in place": for 4 seconds after a toggle, every usercmd the game
// runs for that player is written to <server root>/noclip-trace.log with the input, and the position and velocity
// before and after the game's own movement. "T" lines are the same pawn at the tick loop, between usercmds, so a
// teleport back from somewhere else shows up as a jump between one P line and the next T line.
public partial class SharpTimer
{
    const int NoclipTraceTicks = 256;
    const string NoclipTracePath = "/home/container/noclip-trace.log";

    readonly Dictionary<int, int> noclipTraceUntil = new();
    readonly Dictionary<int, string> noclipTracePre = new();

    void StartNoclipTrace(CCSPlayerController player)
    {
        noclipTraceUntil[player.Slot] = Server.TickCount + NoclipTraceTicks;
        WriteNoclipTrace($"=== {DateTime.UtcNow:HH:mm:ss} {player.PlayerName} toggled noclip, tick {Server.TickCount}");
    }

    bool IsNoclipTraced(CCSPlayerController player) =>
        noclipTraceUntil.TryGetValue(player.Slot, out var until) && Server.TickCount <= until;

    static string DescribePawn(CCSPlayerPawn pawn)
    {
        var o = pawn.AbsOrigin;
        var v = pawn.AbsVelocity;
        var ms = pawn.MovementServices?.As<CCSPlayer_MovementServices>();
        return $"pos {o?.X:F1},{o?.Y:F1},{o?.Z:F1} vel {v.X:F0},{v.Y:F0},{v.Z:F0} " +
               $"mt {(int)pawn.MoveType}/{(int)pawn.ActualMoveType} fl 0x{pawn.Flags:X} vm {pawn.VelocityModifier:F2} " +
               $"max {ms?.Maxspeed:F0} fwd {ms?.ForwardMove:F2} left {ms?.LeftMove:F2} up {ms?.UpMove:F2} " +
               $"grp {pawn.Collision?.CollisionGroup} solid {pawn.Collision?.SolidType}";
    }

    void TraceNoclipPre(CCSPlayerController player, CUserCmd userCmd, CBaseUserCmd baseCmd)
    {
        if (!IsNoclipTraced(player)) return;
        var pawn = player.PlayerPawn.Value;
        if (pawn == null || !pawn.IsValid) return;

        ulong mask = 0;
        float fwd = 0, side = 0;
        try
        {
            mask = userCmd.GetInputMask();
            fwd = baseCmd.GetForwardMove();
            side = baseCmd.GetSideMove();
        }
        catch { }

        noclipTracePre[player.Slot] = $"btn 0x{mask:X} cmdfwd {fwd:F2} cmdside {side:F2} | pre {DescribePawn(pawn)}";
    }

    HookResult OnRunCommandPostTrace(DynamicHook h)
    {
        try
        {
            var player = h.GetParam<CCSPlayer_MovementServices>(movementServices).Pawn.Value.Controller.Value
                ?.As<CCSPlayerController>();
            if (player == null || !player.IsValid || player.IsBot) return HookResult.Continue;
            if (!noclipTracePre.Remove(player.Slot, out var pre)) return HookResult.Continue;

            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid) return HookResult.Continue;

            WriteNoclipTrace($"P {Server.TickCount} {pre} | post {DescribePawn(pawn)}");
        }
        catch (Exception ex)
        {
            WriteNoclipTrace($"post hook error: {ex.Message}");
        }

        return HookResult.Continue;
    }

    void TraceNoclipTick(CCSPlayerController player)
    {
        if (!IsNoclipTraced(player)) return;
        var pawn = player.PlayerPawn.Value;
        if (pawn == null || !pawn.IsValid) return;
        WriteNoclipTrace($"T {Server.TickCount} btn {player.Buttons} {DescribePawn(pawn)}");
    }

    static void WriteNoclipTrace(string line)
    {
        try
        {
            File.AppendAllText(NoclipTracePath, line + "\n");
        }
        catch
        {
            // diagnostic only
        }
    }
}
