namespace HomeDeviceManageMVC_NET100.Services.HomeAssistant
{
    /// <summary>
    /// 無法連線到 Home Assistant，或 HA 回傳非預期的錯誤
    /// </summary>
    public class HomeAssistantUnavailableException : Exception
    {
        public HomeAssistantUnavailableException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }
}
