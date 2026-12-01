using System;
using System.IO;
using System.Text;
using BlueServer.Client.GameData;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BlueServer.Client.Editor
{
    [InitializeOnLoad]
    public static class GameDataAssetSynchronizer
    {
        private const string ItemFile = "item-templates.v1.json";
        private const string LocaleFile = "ko-KR.v1.json";

        static GameDataAssetSynchronizer()
        {
            EditorApplication.delayCall += SynchronizeAtStartup;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("Blue Server/Synchronize Item Display Data")]
        public static void Synchronize()
        {
            var source = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "game-data"));
            var target = Path.Combine(Application.dataPath, "Resources", "BlueServerGameData");
            if (SynchronizeFiles(source, target))
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
            ValidateSynchronized(source, target);
        }

        public static bool SynchronizeFiles(string sourceDirectory, string targetDirectory)
        {
            var items = File.ReadAllText(Path.Combine(sourceDirectory, "items", ItemFile));
            var locale = File.ReadAllText(Path.Combine(sourceDirectory, "localization", LocaleFile));
            // 두 원본을 모두 검증한 뒤 생성해 잘못된 원본 일부만 반영하지 않는다.
            ItemDisplayCatalogJsonLoader.Load(items, locale);
            Directory.CreateDirectory(targetDirectory);
            var changed = WriteIfChanged(Path.Combine(targetDirectory, ItemFile), items);
            return WriteIfChanged(Path.Combine(targetDirectory, LocaleFile), locale) || changed;
        }

        public static void ValidateSynchronized(string sourceDirectory, string targetDirectory)
        {
            if (!SameText(Path.Combine(sourceDirectory, "items", ItemFile), Path.Combine(targetDirectory, ItemFile)) ||
                !SameText(Path.Combine(sourceDirectory, "localization", LocaleFile), Path.Combine(targetDirectory, LocaleFile)))
            {
                throw new InvalidDataException("Generated item display data does not match game-data. Synchronize again.");
            }
        }

        private static bool WriteIfChanged(string path, string text)
        {
            if (File.Exists(path) && string.Equals(File.ReadAllText(path), text, StringComparison.Ordinal)) return false;
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return true;
        }

        private static bool SameText(string source, string target)
        {
            return File.Exists(source) && File.Exists(target) &&
                string.Equals(File.ReadAllText(source), File.ReadAllText(target), StringComparison.Ordinal);
        }

        private static void SynchronizeAtStartup()
        {
            try { Synchronize(); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;
            try { Synchronize(); }
            catch (Exception exception)
            {
                EditorApplication.isPlaying = false;
                Debug.LogException(exception);
            }
        }
    }

    public sealed class ItemDisplayDataBuildPreprocessor : IPreprocessBuildWithReport
    {
        public int callbackOrder { get { return 0; } }

        public void OnPreprocessBuild(BuildReport report)
        {
            try { GameDataAssetSynchronizer.Synchronize(); }
            catch (Exception exception)
            {
                throw new BuildFailedException("Item display data synchronization failed: " + exception.Message);
            }
        }
    }
}
