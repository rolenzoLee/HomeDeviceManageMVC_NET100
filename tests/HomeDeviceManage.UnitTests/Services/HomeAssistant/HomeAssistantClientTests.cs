using HomeDevice.Infrastructure.HomeAssistant;
using HomeDevice.Infrastructure.Repositories;
using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
using System.Net;
using HomeDeviceManage.UnitTests.TestDoubles;
using Microsoft.Extensions.Options;

namespace HomeDeviceManage.UnitTests.Services.HomeAssistant;

public class HomeAssistantClientTests
{
    private const string StatesJson = """
        [
          {
            "entity_id": "sensor.living_temperature",
            "state": "24.6",
            "attributes": { "unit_of_measurement": "°C", "friendly_name": "客廳溫度" },
            "last_changed": "2026-12-10T08:00:00+00:00",
            "last_updated": "2026-12-10T08:00:00+00:00"
          },
          {
            "entity_id": "switch.bedroom_light",
            "state": "unavailable",
            "attributes": {}
          }
        ]
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HomeAssistantClient CreateClient(
        HttpMessageHandler handler,
        string baseUrl = "http://ha.local:8123",
        string token = "test-token") =>
        new(new HttpClient(handler), Options.Create(new HomeAssistantOptions { BaseUrl = baseUrl, AccessToken = token }));

    [Fact]
    public async Task GetStatesAsync_Success_ParsesEntities()
    {
        var client = CreateClient(StubHttpMessageHandler.Json(StatesJson));

        var states = await client.GetStatesAsync(Ct);

        states.Count.ShouldBe(2);
        states[0].EntityId.ShouldBe("sensor.living_temperature");
        states[0].State.ShouldBe("24.6");
        states[0].Attributes["unit_of_measurement"].GetString().ShouldBe("°C");
        states[0].LastChanged.ShouldBe(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
        states[1].State.ShouldBe("unavailable");
    }

    [Fact]
    public async Task GetStatesAsync_SendsBearerTokenToStatesEndpoint()
    {
        var handler = StubHttpMessageHandler.Json("[]");
        var client = CreateClient(handler, baseUrl: "http://ha.local:8123", token: "abc123");

        await client.GetStatesAsync(Ct);

        handler.LastRequest.ShouldNotBeNull();
        handler.LastRequest.RequestUri.ShouldBe(new Uri("http://ha.local:8123/api/states"));
        handler.LastRequest.Headers.Authorization.ShouldNotBeNull();
        handler.LastRequest.Headers.Authorization.Scheme.ShouldBe("Bearer");
        handler.LastRequest.Headers.Authorization.Parameter.ShouldBe("abc123");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task GetStatesAsync_ErrorStatus_ThrowsUnavailable(HttpStatusCode statusCode)
    {
        var client = CreateClient(StubHttpMessageHandler.Status(statusCode));

        await Should.ThrowAsync<HomeAssistantUnavailableException>(() => client.GetStatesAsync(Ct));
    }

    [Fact]
    public async Task GetStatesAsync_NetworkError_ThrowsUnavailable()
    {
        var client = CreateClient(StubHttpMessageHandler.Throws(new HttpRequestException("connection refused")));

        var ex = await Should.ThrowAsync<HomeAssistantUnavailableException>(() => client.GetStatesAsync(Ct));

        ex.InnerException.ShouldBeOfType<HttpRequestException>();
    }

    [Fact]
    public async Task GetStatesAsync_BaseUrlNotConfigured_ThrowsUnavailable()
    {
        var client = CreateClient(StubHttpMessageHandler.Json("[]"), baseUrl: "");

        await Should.ThrowAsync<HomeAssistantUnavailableException>(() => client.GetStatesAsync(Ct));
    }

    [Fact]
    public async Task GetStateAsync_Found_ReturnsEntity()
    {
        var handler = StubHttpMessageHandler.Json("""{ "entity_id": "sensor.pm25", "state": "12" }""");
        var client = CreateClient(handler);

        var state = await client.GetStateAsync("sensor.pm25", Ct);

        state.ShouldNotBeNull().State.ShouldBe("12");
        handler.LastRequest!.RequestUri!.AbsolutePath.ShouldBe("/api/states/sensor.pm25");
    }

    [Fact]
    public async Task GetStateAsync_NotFound_ReturnsNull()
    {
        var client = CreateClient(StubHttpMessageHandler.Status(HttpStatusCode.NotFound));

        var state = await client.GetStateAsync("sensor.not_exist", Ct);

        state.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task GetStateAsync_EmptyEntityId_ThrowsArgumentException(string entityId)
    {
        var client = CreateClient(StubHttpMessageHandler.Json("{}"));

        await Should.ThrowAsync<ArgumentException>(() => client.GetStateAsync(entityId, Ct));
    }
}
