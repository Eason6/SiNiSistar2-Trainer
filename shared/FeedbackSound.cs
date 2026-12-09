using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Sanctum.Status
{
    internal static class FeedbackSound
    {
        // PlaySound reads SND_MEMORY asynchronously. Keep both small buffers pinned for
        // the lifetime of the process so rapid clicks can safely replace the previous cue.
        static readonly GCHandle on = ReadWave("feedback-on.wav"), off = ReadWave("feedback-off.wav");
        const uint Async = 1, NoDefault = 2, Memory = 4, Alias = 0x10000;

        internal static Action<bool> Play = enabled => TryPlay(enabled);

        static GCHandle ReadWave(string name)
        {
            using (var stream = typeof(FeedbackSound).Assembly.GetManifestResourceStream(name))
            {
                if (stream == null) return default(GCHandle);
                using (var reader = new BinaryReader(stream))
                    return GCHandle.Alloc(reader.ReadBytes(checked((int)stream.Length)), GCHandleType.Pinned);
            }
        }

        [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true)]
        static extern bool PlayWave(IntPtr data, IntPtr module, uint flags);

        [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern bool PlayAlias(string name, IntPtr module, uint flags);

        internal static bool TryPlay(bool enabled)
        {
            var sample = enabled ? on : off;
            return sample.IsAllocated
                ? PlayWave(sample.AddrOfPinnedObject(), IntPtr.Zero, Memory | Async | NoDefault)
                : PlayAlias(enabled ? "SystemAsterisk" : "SystemDefault", IntPtr.Zero, Alias | Async);
        }
    }
}
