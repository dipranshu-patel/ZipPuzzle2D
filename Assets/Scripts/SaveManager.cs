#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using UnityEngine;

namespace ZipPuzzle
{
    public static class SaveManager
    {
        private const string HighestUnlockedKey = "ZipPuzzle_HighestUnlocked";
        private const string CompletedPrefix = "ZipPuzzle_Completed_";

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int ZipLS_GetInt(string key, int defaultVal);

        [DllImport("__Internal")]
        private static extern void ZipLS_SetInt(string key, int val);

        [DllImport("__Internal")]
        private static extern void ZipLS_DeleteKey(string key);
#endif

        public static int GetHighestUnlockedLevel()
        {
            return Mathf.Max(1, ReadInt(HighestUnlockedKey, 1));
        }

        public static bool IsLevelUnlocked(int levelNumber)
        {
            return levelNumber <= GetHighestUnlockedLevel();
        }

        public static bool IsLevelCompleted(int levelNumber)
        {
            return ReadInt(CompletedPrefix + levelNumber, 0) == 1;
        }

        public static void MarkLevelCompleted(int levelNumber, int totalLevels)
        {
            WriteInt(CompletedPrefix + levelNumber, 1);

            int nextLevel = levelNumber + 1;
            if (nextLevel > GetHighestUnlockedLevel())
            {
                WriteInt(HighestUnlockedKey, nextLevel);
            }

#if !(UNITY_WEBGL && !UNITY_EDITOR)
            PlayerPrefs.Save();
#endif
        }

        public static void SyncProgressWithLevelCount(int totalLevels)
        {
            int highest = GetHighestUnlockedLevel();
            bool changed = false;

            for (int i = 1; i <= totalLevels; i++)
            {
                if (IsLevelCompleted(i) && i + 1 > highest)
                {
                    highest = i + 1;
                    changed = true;
                }
            }

            if (changed)
            {
                WriteInt(HighestUnlockedKey, highest);
#if !(UNITY_WEBGL && !UNITY_EDITOR)
                PlayerPrefs.Save();
#endif
            }
        }

        public static void ResetProgress(int totalLevels)
        {
            WriteInt(HighestUnlockedKey, 1);
            for (int i = 1; i <= totalLevels; i++)
            {
                RemoveKey(CompletedPrefix + i);
            }
#if !(UNITY_WEBGL && !UNITY_EDITOR)
            PlayerPrefs.Save();
#endif
        }

        private static int ReadInt(string key, int defaultValue)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return ZipLS_GetInt(key, defaultValue);
#else
            return PlayerPrefs.GetInt(key, defaultValue);
#endif
        }

        private static void WriteInt(string key, int value)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ZipLS_SetInt(key, value);
#else
            PlayerPrefs.SetInt(key, value);
#endif
        }

        private static void RemoveKey(string key)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ZipLS_DeleteKey(key);
#else
            PlayerPrefs.DeleteKey(key);
#endif
        }
    }
}