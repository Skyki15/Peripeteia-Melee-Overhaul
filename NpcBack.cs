using System;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// How a swordsman answers when he has thrown her blow back with a perfect block (1.5.13, the user's idea, 2026-12-31: whoever steps aside
/// at once was always safe from his fast slash). For a moment she can neither attack nor block (Stunned), only get out of the way, and
/// he comes with one of two:
///
/// - the fast slash: it's there after about 0.6 s, but doesn't reach far: a side step at once is enough;
/// - his thrust (NpcStab): he draws the sword back, turning after her, and lunges: there after about 0.8 s, up to 7 m far (StabMost: from up to 6.5 m). A side step at
///   once is over by then, and he gets her. She has to wait for the lunge and step aside then; he stands open after it (StabHold).
///
/// Which one shows as soon as he moves. He begins with one as likely as the other and learns (Flees): the more often she is out of the
/// slash's reach by the time it would be there, the more often he thrusts, and the other way round. Never always the same.
///
/// Neither is ever a feint. Out of reach of the one he has chosen he lets it be, as before.
/// </summary>
internal static partial class NpcMelee
{
    internal static (float Least, float Most) Thrusts = (0.2f, 0.8f); // so often it's the thrust if she always stays, and if she never does (the bench sets it)
    private const float FleesBy = 0.4f;        // so much of what he thinks of her comes from the last time
    private const float SlashThere = 0.55f;    // seconds after her blow has bounced off: just before the slash would meet her
    private const float SlashFar = 3.3f;       // metres: farther away it wouldn't (he steps in with it)

    private const float ThrustLeast = 1.2f;    // metres: nearer, the sword's point is past her before he lunges, so there it's the slash

    private static int _backLogs;

    /// <summary>
    /// He has thrown her blow back with a perfect block (Stunned): the guard shows it a moment, then he strikes if she's near
    /// enough. Either way she still can't block when it gets to her (Plugin.StunTime): she has to get out of its way.
    /// </summary>
    public static void StrikeBack(Man m)
    {
        m.Back = true;
        m.BackAt = Time.time;
        m.Thrust = UnityEngine.Random.value < Mathf.Lerp(Thrusts.Least, Thrusts.Most, m.Flees);
        m.Until = Math.Min(m.Until, Time.time + (Expects(m) ? LooksFirst : BackAfter)); // (NpcCatch: is she off again?)
    }

    /// <summary>In Update: has she got away in time, whichever of the two it was? Then he'll sooner thrust the next time.</summary>
    private static void BackTick(Man m)
    {
        if (m.BackAt < 0f || Time.time < m.BackAt + SlashThere) return;
        m.BackAt = -10f;
        if (!FightsHer(m) || !InFight(m)) return;
        float far = Distance(m);
        bool away = far > SlashFar;
        m.Flees = Mathf.Lerp(m.Flees, away ? 1f : 0f, FleesBy);
        if (_backLogs++ < 30)
            Plugin.L.LogInfo($"{m.Ec.gameObject.name}: after her blow bounced off she {(away ? "got away" : "stayed near")} ({far:F1} m); " +
                             $"the next one he answers with his thrust {Mathf.Lerp(Thrusts.Least, Thrusts.Most, m.Flees) * 100f:F0} % of the time.");
    }

    /// <summary>His guard comes down after such a block: the thrust, if he has chosen it and can do it from here. (False: the slash.)</summary>
    private static bool ThrustsBack(Man m)
    {
        if (!m.Thrust) return false;
        m.Thrust = false;
        float far = Distance(m);
        if (!Plugin.Enabled.Value || !Stunned.Now || !FightsHer(m) || !InFight(m) || Refs.Health.dead || !Idle(m) || m.W < 1f
            || far < ThrustLeast || far > StabMost || !Ahead(m, StabAngle) || !Open(m)) return false;
        m.ChanceTill = -10f;
        DrawsBack(m);
        EnemyGuard.Strikes(m);
        if (_backLogs++ < 30) Plugin.L.LogInfo($"{m.Ec.gameObject.name} answers her blow with his thrust, {far:F1} m away.");
        return true;
    }
}
