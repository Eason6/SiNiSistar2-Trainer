using System;
using Il2CppSiNiSistar2.Manager;
using MelonLoader;
using UnityEngine;

namespace Sanctum.Game
{
    // The load notification carries the selected slot. SaveData.Main is a separate working copy.
    internal sealed class SaveLoadObserver : IDisposable
    {
        readonly Action<string> onLoad;
        Il2CppSystem.IDisposable subscription;
        IntPtr subject;
        float nextCheck;
        string lastError;

        internal SaveLoadObserver(Action<string> onLoad) { this.onLoad = onLoad; }

        internal void Check()
        {
            if (Time.realtimeSinceStartup < nextCheck) return;
            nextCheck = Time.realtimeSinceStartup + (subscription == null ? 0.15f : 1f);
            try
            {
                if (ManagerList.IsForbiddenManagerAccessState || ManagerList.SaveData == null) return;
                var changed = ManagerList.SaveData.OnAfterLoadMainSaveData;
                if (changed == null || (subscription != null && subject == changed.Pointer)) return;
                Dispose();
                var stream = changed.Cast<Il2CppSystem.IObservable<MainSaveData>>();
                var callback = (Il2CppSystem.Action<MainSaveData>)(Action<MainSaveData>)
                    (loaded => onLoad(loaded == null ? null : loaded.LoadedFileName));
                subscription = Il2CppUniRx.ObservableExtensions.Subscribe<MainSaveData>(stream, callback);
                subject = changed.Pointer;
                lastError = null;
            }
            catch (Exception ex)
            {
                if (ex.Message != lastError) MelonLogger.Warning("读取存档事件暂不可用：" + ex.Message);
                lastError = ex.Message;
            }
        }

        public void Dispose()
        {
            if (subscription != null) subscription.Dispose();
            subscription = null;
            subject = IntPtr.Zero;
        }
    }
}
