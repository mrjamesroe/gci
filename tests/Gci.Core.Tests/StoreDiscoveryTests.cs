using System.Net;
using System.Text;
using Gci.Core.Providers;
using Gci.Core.Services;

namespace Gci.Core.Tests;

public sealed class StoreDiscoveryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gci-discovery-" + Guid.NewGuid().ToString("N"));

    // Trimmed from the live Georgia store list (2026-12-16).
    private const string StoreList = """
        <script id="__NEXT_DATA__" type="application/json">{"props":{"pageProps":{"stateStores":[
          {"code":"marietta","name":"Marietta","city":"Marietta","is_active":true,"map_pin_url":"/dispensaries/georgia/marietta"},
          {"code":"gainesville_rx_ga","name":"Riverside Pharmacy Partner","city":"Gainesville","is_active":true,
           "map_pin_url":"/dispensaries/georgia/riverside-pharmacy-partner"}]}}}</script>
        """;

    private sealed class SwitchableHandler : HttpMessageHandler
    {
        public bool Up = true;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(Up
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(StoreList, Encoding.UTF8, "text/html") }
                : new HttpResponseMessage(HttpStatusCode.InternalServerError));
    }

    private static ProviderConfig TrulieveOnly() => new()
    {
        Trulieve = { FallbackStores = { new SeedStore { Id = "marietta", Operator = "Trulieve", Name = "Marietta", City = "Marietta" } } },
        Mosaic = { Enabled = false }, Jane = { Enabled = false }, Dutchie = { Enabled = false }, Sweed = { Enabled = false },
    };

    [Fact]
    public async Task A_failed_store_list_keeps_the_stores_already_known()
    {
        var handler = new SwitchableHandler();
        var service = new InventoryService(new DataStore(_root), TrulieveOnly(), handler);
        await service.DiscoverStoresAsync(CancellationToken.None);

        handler.Up = false;
        var errors = await service.DiscoverStoresAsync(CancellationToken.None);

        // The built-in list has no Riverside, so falling back to it would drop the store and announce it again later.
        Assert.Equal(new[] { "trulieve:gainesville_rx_ga", "trulieve:marietta" }, service.Stores.Select(s => s.Key).Order());
        Assert.Empty(errors);
    }

    [Fact]
    public async Task A_first_run_without_the_store_list_uses_the_built_in_one()
    {
        var service = new InventoryService(new DataStore(_root), TrulieveOnly(), new SwitchableHandler { Up = false });
        await service.DiscoverStoresAsync(CancellationToken.None);

        Assert.Equal("trulieve:marietta", Assert.Single(service.Stores).Key);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }
}
