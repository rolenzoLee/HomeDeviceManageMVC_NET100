namespace HomeDeviceManageMVC_NET100.Services.Devices
{
    /// <summary>
    /// 同一房間內已有相同名稱的設備
    /// </summary>
    public class DeviceNameConflictException : Exception
    {
        public DeviceNameConflictException(string name, string? room)
            : base($"房間「{room ?? "(未指定)"}」已經有名為「{name}」的設備。")
        {
            Name = name;
            Room = room;
        }

        public string Name { get; }
        public string? Room { get; }
    }
}
