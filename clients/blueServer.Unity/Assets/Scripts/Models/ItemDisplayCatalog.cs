using System;
using System.Collections.Generic;

namespace BlueServer.Client.Models
{
    public sealed class ItemDisplayDefinition
    {
        public int Id { get; private set; }
        public string Code { get; private set; }
        public string NameKey { get; private set; }
        public string DescriptionKey { get; private set; }
        public InventoryItemType Type { get; private set; }

        public ItemDisplayDefinition(int id, string code, string nameKey, string descriptionKey, InventoryItemType type)
        {
            Id = id;
            Code = code;
            NameKey = nameKey;
            DescriptionKey = descriptionKey;
            Type = type;
        }
    }

    public sealed class ItemDisplayCatalog
    {
        private readonly Dictionary<int, ItemDisplayDefinition> _items;
        private readonly Dictionary<string, string> _texts;

        public string Locale { get; private set; }
        public int ItemCount { get { return _items.Count; } }

        internal ItemDisplayCatalog(string locale, Dictionary<int, ItemDisplayDefinition> items,
            Dictionary<string, string> texts)
        {
            Locale = locale;
            _items = new Dictionary<int, ItemDisplayDefinition>(items);
            _texts = new Dictionary<string, string>(texts, StringComparer.Ordinal);
        }

        public bool TryGetItem(int itemId, out ItemDisplayDefinition item)
        {
            return _items.TryGetValue(itemId, out item);
        }

        public string GetName(int itemId)
        {
            ItemDisplayDefinition item;
            return _items.TryGetValue(itemId, out item) ? Resolve(item.NameKey) : "Item " + itemId;
        }

        public string GetDescription(int itemId)
        {
            ItemDisplayDefinition item;
            return _items.TryGetValue(itemId, out item) ? Resolve(item.DescriptionKey) : "Unknown item.";
        }

        private string Resolve(string key)
        {
            string text;
            return _texts.TryGetValue(key, out text) ? text : "[" + key + "]";
        }
    }
}
