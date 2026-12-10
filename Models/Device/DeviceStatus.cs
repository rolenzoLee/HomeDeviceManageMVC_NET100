namespace HomeDeviceManageMVC_NET100.Models.Device
{
    /// <summary>
    /// 設備連線狀態（由 Home Assistant 實體狀態推導）
    /// </summary>
    public enum DeviceStatus
    {
        Unknown = 0,
        Online = 1,
        Offline = 2
    }
}
