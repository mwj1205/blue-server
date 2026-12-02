using System;
using System.Collections.Generic;
using System.IO;
using BlueServer.Client.Models;
using UnityEngine;

namespace BlueServer.Client.GameData
{
    public static class ItemDisplayCatalogJsonLoader
    {
        public static ItemDisplayCatalog Load(string itemsJson, string localizationJson)
        {
            var items = Parse<ItemDocument>(itemsJson);
            var localization = Parse<LocalizationDocument>(localizationJson);
            if (items.schemaVersion != 1 || localization.schemaVersion != 1)
                throw new InvalidDataException("Unsupported item display catalog schema version.");
            if (items.items == null || items.items.Length == 0 ||
                localization.entries == null || localization.entries.Length == 0)
                throw new InvalidDataException("Catalog items and localization entries are required.");
            // 이번 로딩 대상은 한국어다. 다른 언어 파일을 잘못 넣은 경우 거절한다.
            if (localization.locale != "ko-KR")
                throw new InvalidDataException("Expected ko-KR localization catalog.");

            var definitions = new Dictionary<int, ItemDisplayDefinition>();
            var codes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in items.items)
            {
                if (item == null || item.id <= 0 || definitions.ContainsKey(item.id))
                    throw new InvalidDataException("Invalid or duplicate catalog item id.");
                var code = Required(item.code);
                var nameKey = Required(item.nameKey);
                var descriptionKey = Required(item.descriptionKey);
                InventoryItemType type;
                if (!codes.Add(code) || !Enum.TryParse(item.type, out type) ||
                    !Enum.IsDefined(typeof(InventoryItemType), type) || item.type != type.ToString())
                    throw new InvalidDataException("Duplicate item code or invalid item type.");
                definitions.Add(item.id, new ItemDisplayDefinition(item.id, code, nameKey, descriptionKey, type));
            }

            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in localization.entries)
            {
                if (entry == null) throw new InvalidDataException("Localization entry must not be null.");
                var key = Required(entry.key);
                var value = Required(entry.value);
                if (texts.ContainsKey(key)) throw new InvalidDataException("Duplicate localization key: " + key);
                texts.Add(key, value);
            }
            return new ItemDisplayCatalog(localization.locale, definitions, texts);
        }

        private static T Parse<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("Catalog JSON is required.");
            try
            {
                var document = JsonUtility.FromJson<T>(json);
                if (document == null) throw new InvalidDataException("Catalog document is empty.");
                return document;
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException("Invalid catalog JSON.", exception);
            }
        }

        private static string Required(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidDataException("Catalog text field is required.");
            return value.Trim();
        }

        // 기존 game-data JSON과 같은 lowerCamelCase 필드를 사용한다.
        // 필드 값은 JsonUtility가 역직렬화 과정에서 채운다.
#pragma warning disable 0649
        [Serializable]
        private sealed class ItemDocument
        {
            public int schemaVersion;
            public ItemEntry[] items;
        }

        [Serializable]
        private sealed class ItemEntry
        {
            public int id;
            public string code;
            public string nameKey;
            public string descriptionKey;
            public string type;
        }

        [Serializable]
        private sealed class LocalizationDocument
        {
            public int schemaVersion;
            public string locale;
            public LocalizationEntry[] entries;
        }

        [Serializable]
        private sealed class LocalizationEntry
        {
            public string key;
            public string value;
        }
#pragma warning restore 0649
    }
}
