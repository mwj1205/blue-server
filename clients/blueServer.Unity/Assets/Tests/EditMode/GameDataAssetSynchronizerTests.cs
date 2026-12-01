using System;
using System.IO;
using BlueServer.Client.Editor;
using BlueServer.Client.GameData;
using NUnit.Framework;
using UnityEngine;

namespace BlueServer.Client.Tests
{
    public sealed class GameDataAssetSynchronizerTests
    {
        private string _root;
        private string _source;
        private string _target;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Application.temporaryCachePath, "catalog-sync-" + Guid.NewGuid().ToString("N"));
            _source = Path.Combine(_root, "source");
            _target = Path.Combine(_root, "target");
            Directory.CreateDirectory(Path.Combine(_source, "items"));
            Directory.CreateDirectory(Path.Combine(_source, "localization"));
            var canonical = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "game-data"));
            File.Copy(Path.Combine(canonical, "items", "item-templates.v1.json"), ItemSource);
            File.Copy(Path.Combine(canonical, "localization", "ko-KR.v1.json"), LocaleSource);
        }

        [TearDown]
        public void TearDown()
        {
            // 이 테스트가 생성한 파일만 제거한다. 재귀 삭제로 다른 경로를 지우지 않는다.
            File.Delete(ItemSource);
            File.Delete(LocaleSource);
            if (Directory.Exists(_target))
            {
                File.Delete(Path.Combine(_target, "item-templates.v1.json"));
                File.Delete(Path.Combine(_target, "ko-KR.v1.json"));
                Directory.Delete(_target);
            }
            Directory.Delete(Path.Combine(_source, "items"));
            Directory.Delete(Path.Combine(_source, "localization"));
            Directory.Delete(_source);
            Directory.Delete(_root);
        }

        [Test]
        public void Synchronize_GeneratesBothFilesAndDoesNotRewriteUnchangedData()
        {
            Assert.That(GameDataAssetSynchronizer.SynchronizeFiles(_source, _target), Is.True);
            GameDataAssetSynchronizer.ValidateSynchronized(_source, _target);
            var target = Path.Combine(_target, "item-templates.v1.json");
            var writtenAt = File.GetLastWriteTimeUtc(target);
            Assert.That(GameDataAssetSynchronizer.SynchronizeFiles(_source, _target), Is.False);
            Assert.That(File.GetLastWriteTimeUtc(target), Is.EqualTo(writtenAt));
        }

        [Test]
        public void Validate_DetectsEditedGeneratedFileAndSynchronizeRestoresSource()
        {
            GameDataAssetSynchronizer.SynchronizeFiles(_source, _target);
            File.WriteAllText(Path.Combine(_target, "ko-KR.v1.json"), "{}");
            Assert.Throws<InvalidDataException>(() => GameDataAssetSynchronizer.ValidateSynchronized(_source, _target));
            Assert.That(GameDataAssetSynchronizer.SynchronizeFiles(_source, _target), Is.True);
            GameDataAssetSynchronizer.ValidateSynchronized(_source, _target);

            File.WriteAllText(LocaleSource, File.ReadAllText(LocaleSource).Replace("골드 상자", "수정한 골드 상자"));
            Assert.Throws<InvalidDataException>(() => GameDataAssetSynchronizer.ValidateSynchronized(_source, _target));
            Assert.That(GameDataAssetSynchronizer.SynchronizeFiles(_source, _target), Is.True);
            Assert.That(File.ReadAllText(Path.Combine(_target, "ko-KR.v1.json")), Does.Contain("수정한 골드 상자"));
        }

        [Test]
        public void Synchronize_InvalidOrMissingSourceDoesNotReplaceExistingGeneratedData()
        {
            GameDataAssetSynchronizer.SynchronizeFiles(_source, _target);
            var original = File.ReadAllText(Path.Combine(_target, "item-templates.v1.json"));
            File.WriteAllText(ItemSource, original.Replace("growth_material_basic", "changed_code"));
            File.WriteAllText(LocaleSource, "{}");
            Assert.Throws<InvalidDataException>(() => GameDataAssetSynchronizer.SynchronizeFiles(_source, _target));
            Assert.That(File.ReadAllText(Path.Combine(_target, "item-templates.v1.json")), Is.EqualTo(original));
            File.Delete(LocaleSource);
            Assert.Throws<FileNotFoundException>(() => GameDataAssetSynchronizer.SynchronizeFiles(_source, _target));
        }

        [Test]
        public void BuildPreprocessor_ProducesLoadableRuntimeResources()
        {
            new ItemDisplayDataBuildPreprocessor().OnPreprocessBuild(null);
            var catalog = BundledItemDisplayCatalog.Load();
            Assert.That(catalog.ItemCount, Is.EqualTo(8));
            Assert.That(catalog.GetName(3101), Is.EqualTo("골드 상자"));
            Assert.That(catalog.GetDescription(3101), Is.EqualTo("사용하면 골드 100개를 획득합니다."));
        }

        private string ItemSource { get { return Path.Combine(_source, "items", "item-templates.v1.json"); } }
        private string LocaleSource { get { return Path.Combine(_source, "localization", "ko-KR.v1.json"); } }
    }
}
