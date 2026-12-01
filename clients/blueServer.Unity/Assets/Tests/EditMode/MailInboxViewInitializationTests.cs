using System;
using System.Threading;
using BlueServer.Client.GameData;
using BlueServer.Client.Mail;
using BlueServer.Client.Network;
using NUnit.Framework;
using UnityEngine;

namespace BlueServer.Client.Tests
{
    public sealed class MailInboxViewInitializationTests
    {
        [Test]
        public void Initialize_RequiresDisplayCatalogAndRejectsReinitialization()
        {
            var host = new GameObject("catalog-view-test");
            try
            {
                using (var client = new GameTcpClient("127.0.0.1", 7777))
                {
                    var state = new MailInboxState(client);
                    var view = host.AddComponent<MailInboxView>();
                    var catalog = BundledItemDisplayCatalog.Load();
                    Assert.Throws<ArgumentNullException>(() => view.Initialize(null, catalog, CancellationToken.None));
                    Assert.Throws<ArgumentNullException>(() => view.Initialize(state, null, CancellationToken.None));
                    view.Initialize(state, catalog, CancellationToken.None);
                    Assert.Throws<InvalidOperationException>(() => view.Initialize(state, catalog, CancellationToken.None));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
