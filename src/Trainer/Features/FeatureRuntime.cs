using System;

namespace ONITrainer.Features
{
    // 存档会话代次：PID/存档变化时递增，供持续型功能清理自身状态
    internal static class FeatureRuntime
    {
        static long _savePtr;

        public static int Epoch { get; private set; }

        public static event Action SaveChanged;

        public static void NotifySaveChanged(long gamePtr)
        {
            if (gamePtr == _savePtr) return;
            _savePtr = gamePtr;
            Epoch++;
            Raise();
        }

        public static void Reset()
        {
            _savePtr = 0;
            Epoch++;
            Raise();
        }

        static void Raise()
        {
            Action cb = SaveChanged;
            if (cb != null)
            {
                try { cb(); }
                catch { }
            }
        }
    }
}
