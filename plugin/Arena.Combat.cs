using System;
using System.Collections.Generic;

namespace Sanctum.Game
{
    internal sealed partial class Arena
    {
        internal readonly List<ArenaFighter> Units = new List<ArenaFighter>();
        float clock;

        internal void AdvanceFighters(float dt)
        {
            if (dt <= 0)
                return;
            clock += dt;
            foreach (var u in Units)
            {
                if (u.Target == 0)
                    continue;
                try
                {
                    if (u.Target == Sanctum.Status.ArenaRules.PlayerId)
                    {
                        TickPlayer(u, clock, dt);
                        continue;
                    }
                    var foe = Units.Find(f => f.Id == u.Target);
                    if (foe == null || u.Root == null || foe.Root == null)
                    {
                        u.Stop();
                        continue;
                    }
                    u.Tick(foe, clock, dt);
                }
                catch (Exception ex)
                {
                    u.Stop();
                    u.Last = "行动中止：" + ex.GetBaseException().Message;
                }
            }
        }
    }
}
