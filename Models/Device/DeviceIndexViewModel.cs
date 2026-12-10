namespace HomeDeviceManageMVC_NET100.Models.Device
{
    public class DeviceIndexViewModel
    {
        public DeviceSearchRequest Search { get; set; } = new();

        public IReadOnlyList<DeviceViewModel> Devices { get; set; } = Array.Empty<DeviceViewModel>();
    }
}
