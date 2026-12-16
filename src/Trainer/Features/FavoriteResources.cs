using System;
using System.Collections.Generic;

namespace ONITrainer.Features
{
    // 首个可运行的工坊功能：元素收藏（完全 trainer 侧，不依赖游戏逻辑）
    internal static class FavoriteResources
    {
        public static event Action Changed;

        public static int Count
        {
            get { return FeatureSettings.GetFavorites().Length; }
        }

        public static int[] Snapshot()
        {
            return FeatureSettings.GetFavorites();
        }

        public static bool Contains(int hash)
        {
            return Array.IndexOf(FeatureSettings.GetFavorites(), hash) >= 0;
        }

        public static bool Toggle(int hash)
        {
            List<int> list = new List<int>(FeatureSettings.GetFavorites());
            bool nowFavorite;
            if (list.Contains(hash))
            {
                list.Remove(hash);
                nowFavorite = false;
            }
            else
            {
                list.Add(hash);
                nowFavorite = true;
            }
            FeatureSettings.SetFavorites(list);
            RaiseChanged();
            return nowFavorite;
        }

        public static void Clear()
        {
            FeatureSettings.SetFavorites(new int[0]);
            RaiseChanged();
        }

        static void RaiseChanged()
        {
            Action cb = Changed;
            if (cb != null)
            {
                try { cb(); }
                catch { }
            }
        }
    }
}
