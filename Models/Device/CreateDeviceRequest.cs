namespace HomeDeviceManageMVC_NET100.Models.Device
{
    public class CreateDeviceRequest
    {
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string? Floor { get; set; }
        public string? Room { get; set; }
        public List<string> HaEntityIds { get; set; } = new();
    }
}
