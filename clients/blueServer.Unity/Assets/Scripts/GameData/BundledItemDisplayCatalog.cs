using System.IO;
using BlueServer.Client.Models;
using UnityEngine;

namespace BlueServer.Client.GameData
{
    public static class BundledItemDisplayCatalog
    {
        public static ItemDisplayCatalog Load()
        {
            var items = Resources.Load<TextAsset>("BlueServerGameData/item-templates.v1");
            var locale = Resources.Load<TextAsset>("BlueServerGameData/ko-KR.v1");
            if (items == null || locale == null)
            {
                throw new InvalidDataException("Bundled item display data is missing. Synchronize game-data in the Editor.");
            }
            return ItemDisplayCatalogJsonLoader.Load(items.text, locale.text);
        }
    }
}
