using System.IO;
using BlueServer.Client.GameData;
using BlueServer.Client.Models;
using NUnit.Framework;
using UnityEngine;

namespace BlueServer.Client.Tests
{
    public sealed class ItemDisplayCatalogTests
    {
        private const string Item = "{\"id\":3101,\"code\":\"gold_box_fixed\",\"nameKey\":\"item.gold.name\",\"descriptionKey\":\"item.gold.description\",\"type\":\"Consumable\"}";
        private const string Items = "{\"schemaVersion\":1,\"items\":[" + Item + "]}";
        private const string Texts = "{\"schemaVersion\":1,\"locale\":\"ko-KR\",\"entries\":[{\"key\":\"item.gold.name\",\"value\":\"골드 상자\"},{\"key\":\"item.gold.description\",\"value\":\"골드 100개 획득\"}]}";

        [Test]
        public void Load_ResolvesIdToDefinitionAndKoreanText()
        {
            var catalog = ItemDisplayCatalogJsonLoader.Load(Items, Texts);
            Assert.That(catalog.Locale, Is.EqualTo("ko-KR"));
            Assert.That(catalog.GetName(3101), Is.EqualTo("골드 상자"));
            Assert.That(catalog.GetDescription(3101), Is.EqualTo("골드 100개 획득"));
            ItemDisplayDefinition item;
            Assert.That(catalog.TryGetItem(3101, out item), Is.True);
            Assert.That(item.Code, Is.EqualTo("gold_box_fixed"));
            Assert.That(item.NameKey, Is.EqualTo("item.gold.name"));
            Assert.That(item.Type, Is.EqualTo(InventoryItemType.Consumable));
        }

        [Test]
        public void Load_ReadsExistingCanonicalGameDataWithoutAnotherCopy()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "game-data"));
            var catalog = ItemDisplayCatalogJsonLoader.Load(
                File.ReadAllText(Path.Combine(root, "items", "item-templates.v1.json")),
                File.ReadAllText(Path.Combine(root, "localization", "ko-KR.v1.json")));
            Assert.That(catalog.ItemCount, Is.EqualTo(8));
            Assert.That(catalog.GetName(3101), Is.EqualTo("골드 상자"));
            Assert.That(catalog.GetDescription(3101), Is.EqualTo("사용하면 골드 100개를 획득합니다."));
            foreach (var id in new[] { 1001, 2001, 3001, 3101, 3102, 3103, 3104, 4001 })
            {
                Assert.That(catalog.GetName(id), Does.Not.StartWith("["));
                Assert.That(catalog.GetDescription(id), Does.Not.StartWith("["));
            }
        }

        [Test]
        public void MissingTranslationAndUnknownIdHaveExplicitFallbacks()
        {
            var catalog = ItemDisplayCatalogJsonLoader.Load(Items, Texts.Replace("item.gold.name", "unused.name"));
            Assert.That(catalog.GetName(3101), Is.EqualTo("[item.gold.name]"));
            Assert.That(catalog.GetName(9999), Is.EqualTo("Item 9999"));
            Assert.That(catalog.GetDescription(9999), Is.EqualTo("Unknown item."));
            ItemDisplayDefinition item;
            Assert.That(catalog.TryGetItem(9999, out item), Is.False);
        }

        [Test]
        public void Load_RejectsDuplicateItemIdCodeAndTranslationKey()
        {
            Assert.Throws<InvalidDataException>(() => ItemDisplayCatalogJsonLoader.Load(
                "{\"schemaVersion\":1,\"items\":[" + Item + "," + Item + "]}", Texts));
            Assert.Throws<InvalidDataException>(() => ItemDisplayCatalogJsonLoader.Load(
                "{\"schemaVersion\":1,\"items\":[" + Item + "," + Item.Replace("3101", "3102") + "]}", Texts));
            Assert.Throws<InvalidDataException>(() => ItemDisplayCatalogJsonLoader.Load(
                Items, Texts.Replace("item.gold.description", "item.gold.name")));
        }

        [TestCase("0")]
        [TestCase("2")]
        public void Load_RejectsUnsupportedSchema(string version)
        {
            Assert.Throws<InvalidDataException>(() => ItemDisplayCatalogJsonLoader.Load(
                Items.Replace("schemaVersion\":1", "schemaVersion\":" + version), Texts));
            Assert.Throws<InvalidDataException>(() => ItemDisplayCatalogJsonLoader.Load(
                Items, Texts.Replace("schemaVersion\":1", "schemaVersion\":" + version)));
        }

        [TestCase("3")]
        [TestCase("Equipment")]
        [TestCase("consumable")]
        public void Load_RejectsInvalidItemType(string type)
        {
            Assert.Throws<InvalidDataException>(() => ItemDisplayCatalogJsonLoader.Load(Items.Replace("Consumable", type), Texts));
        }

        [Test]
        public void Load_RejectsMissingRequiredFieldsEmptyDataAndWrongLocale()
        {
            foreach (var invalid in new[] { "", "null", "{bad", "{}", "{\"schemaVersion\":1,\"items\":[]}",
                Items.Replace("3101", "0"), Items.Replace("gold_box_fixed", " "), Items.Replace("item.gold.name", " ") })
            {
                Assert.Throws<InvalidDataException>(() => ItemDisplayCatalogJsonLoader.Load(invalid, Texts));
            }
            Assert.Throws<InvalidDataException>(() => ItemDisplayCatalogJsonLoader.Load(Items, Texts.Replace("ko-KR", "en-US")));
            Assert.Throws<InvalidDataException>(() => ItemDisplayCatalogJsonLoader.Load(Items, Texts.Replace("골드 상자", " ")));
        }
    }
}
