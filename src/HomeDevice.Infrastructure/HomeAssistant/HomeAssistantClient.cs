using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace HomeDevice.Infrastructure.HomeAssistant
{
    /// <summary>
    /// 透過 HA REST API 讀取實體狀態的具型 HttpClient
    /// </summary>
    public class HomeAssistantClient : IHomeAssistantClient
    {
        private readonly HttpClient _httpClient;

        public HomeAssistantClient(HttpClient httpClient, IOptions<HomeAssistantOptions> options)
        {
            _httpClient = httpClient;
            var settings = options.Value;

            if (!string.IsNullOrWhiteSpace(settings.BaseUrl))
            {
                var baseUrl = settings.BaseUrl.EndsWith('/') ? settings.BaseUrl : settings.BaseUrl + "/";
                _httpClient.BaseAddress = new Uri(baseUrl);
            }

            if (!string.IsNullOrWhiteSpace(settings.AccessToken))
            {
                _httpClient.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", settings.AccessToken);
            }
        }

        public async Task<IReadOnlyList<HaEntityState>> GetStatesAsync(CancellationToken cancellationToken = default)
        {
            using var response = await SendAsync("api/states", cancellationToken);
            EnsureSuccess(response);

            var states = await response.Content.ReadFromJsonAsync<List<HaEntityState>>(cancellationToken);
            return states ?? new List<HaEntityState>();
        }

        public async Task<HaEntityState?> GetStateAsync(string entityId, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(entityId);

            using var response = await SendAsync($"api/states/{Uri.EscapeDataString(entityId)}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            EnsureSuccess(response);
            return await response.Content.ReadFromJsonAsync<HaEntityState>(cancellationToken);
        }

        private async Task<HttpResponseMessage> SendAsync(string relativeUrl, CancellationToken cancellationToken)
        {
            if (_httpClient.BaseAddress is null)
            {
                throw new HomeAssistantUnavailableException("尚未設定 HomeAssistant:BaseUrl。");
            }

            try
            {
                return await _httpClient.GetAsync(relativeUrl, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                throw new HomeAssistantUnavailableException("無法連線到 Home Assistant。", ex);
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new HomeAssistantUnavailableException("連線 Home Assistant 逾時。", ex);
            }
        }

        private static void EnsureSuccess(HttpResponseMessage response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new HomeAssistantUnavailableException(
                    $"Home Assistant 回傳 {(int)response.StatusCode} {response.ReasonPhrase}。");
            }
        }
    }
}
