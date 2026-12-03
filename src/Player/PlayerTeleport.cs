using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using FixVectorLeak;

namespace SharpTimer
{
    public partial class SharpTimer
    {
        // CS2 copies a teleport's angles onto the pawn's own rotation, and nothing puts the pitch back afterwards. A /r
        // while looking down, a /setresp or checkpoint saved while looking down, or a replay frame with pitch left the
        // model tilted or lying flat for everyone else, and the player's camera hung off that tilted pawn. Same fix as
        // cs2kz (MovementPlayer::SetAngles): the pawn only gets the yaw, the view gets the pitch through the engine's
        // SnapViewAngles.
        //
        // The "SnapViewAngles" signature is not in stgamedata.json on the servers: CSS merges every gamedata json into
        // one table and jRandomSkills.gamedata.json already carries it (same bytes as cs2kz). Without it the model
        // still stays upright, only the view comes out level instead of at the saved pitch.
        private MemoryFunctionVoid<nint, nint>? snapViewAngles;
        private bool snapViewAnglesResolved;

        private unsafe void TeleportPawn(CCSPlayerPawn? pawn, Vector_t? position, QAngle_t? angles, Vector_t? velocity)
        {
            if (pawn == null || !pawn.IsValid)
                return;

            if (angles is not QAngle_t wanted)
            {
                pawn.Teleport(position, null, velocity);
                return;
            }

            // Roll never goes on the view either: the client can't level a rolled camera by itself.
            var view = new QAngle_t(Math.Clamp(wanted.X, -89f, 89f), wanted.Y, 0);

            pawn.Teleport(position, new QAngle_t(0, view.Y, 0), velocity);

            if (view.X == 0)
                return;

            var snap = ResolveSnapViewAngles();
            if (snap == null)
                return;

            snap.Invoke(pawn.Handle, (nint)(&view));
        }

        private MemoryFunctionVoid<nint, nint>? ResolveSnapViewAngles()
        {
            if (snapViewAnglesResolved)
                return snapViewAngles;

            snapViewAnglesResolved = true;

            try
            {
                snapViewAngles = new MemoryFunctionVoid<nint, nint>(GameData.GetSignature("SnapViewAngles"));
            }
            catch (Exception ex)
            {
                Utils.LogError($"SnapViewAngles signature not found, teleports keep the model upright but level the view: {ex.Message}");
                snapViewAngles = null;
            }

            return snapViewAngles;
        }
    }
}
