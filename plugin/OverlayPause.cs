using System;
using Il2CppSiNiSistar2.Manager;
using UnityEngine;

namespace Sanctum.Game
{
    internal sealed class OverlayPause
    {
        Il2CppSystem.Object owner;
        TimeSetting gameplay;
        float previousScale;
        bool changedClock;
        internal bool Held { get; private set; }

        internal void Acquire()
        {
            if (Held)
                return;
            var manager = ManagerList.Time;
            if (manager == null)
                throw new InvalidOperationException("游戏时间管理器尚未就绪");
            gameplay = manager.GetTimeRate(TimeType.InGameAll);
            if (gameplay == null)
                throw new InvalidOperationException("游戏时钟尚未就绪");
            if (owner == null)
                owner = new Il2CppSystem.Object();
            previousScale = Time.timeScale;
            try
            {
                gameplay.ResitValue(owner, 0f);
                if (previousScale != 0f)
                {
                    Time.timeScale = 0f;
                    changedClock = true;
                }

                if (Time.timeScale != 0f || gameplay.Scale != 0f)
                    throw new InvalidOperationException("游戏未确认暂停");
                Held = true;
            }
            catch
            {
                Release();
                throw;
            }
        }

        internal void Maintain()
        {
            if (Held && Time.timeScale != 0f)
            {
                previousScale = Time.timeScale;
                changedClock = true;
                Time.timeScale = 0f;
            }
        }

        internal void Release()
        {
            var setting = gameplay;
            bool restore = changedClock;
            Held = false;
            changedClock = false;
            gameplay = null;
            try
            {
                if (setting != null && owner != null)
                    setting.ReleaseValue(owner);
            }
            finally
            {
                if (restore && Time.timeScale == 0f)
                    Time.timeScale = previousScale;
            }
        }
    }
}
