namespace HomeDeviceManageMVC_NET100.Models.Device
{
    /// <summary>
    /// 設備（領域模型）。之後導入 EF Core 時會成為資料表實體。
    /// </summary>
    public class Device
    {
        public int Id { get; set; }

        /// <summary>裝置名稱（同一房間內唯一）</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>裝置類型，例如 Sensor、Switch、Camera、Router</summary>
        public string Type { get; set; } = string.Empty;

        public string? Floor { get; set; }

        public string? Room { get; set; }

        /// <summary>對應的 Home Assistant entity_id（一台設備可有多個，例如 DHT 的溫度與濕度）</summary>
        public List<string> HaEntityIds { get; set; } = new();

        /// <summary>軟刪除旗標</summary>
        public bool IsDeleted { get; set; }
    }
}
