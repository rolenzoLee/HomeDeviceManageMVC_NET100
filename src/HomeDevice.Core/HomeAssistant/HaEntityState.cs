using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HomeDevice.Core.HomeAssistant
{
    /// <summary>
    /// 對應 HA REST API GET /api/states 回傳的單一實體狀態
    /// </summary>
    public record HaEntityState
    {
        [JsonPropertyName("entity_id")]
        public string EntityId { get; init; } = string.Empty;

        [JsonPropertyName("state")]
        public string State { get; init; } = string.Empty;

        [JsonPropertyName("attributes")]
        public Dictionary<string, JsonElement> Attributes { get; init; } = new();

        [JsonPropertyName("last_changed")]
        public DateTimeOffset? LastChanged { get; init; }

        [JsonPropertyName("last_updated")]
        public DateTimeOffset? LastUpdated { get; init; }
    }
}
