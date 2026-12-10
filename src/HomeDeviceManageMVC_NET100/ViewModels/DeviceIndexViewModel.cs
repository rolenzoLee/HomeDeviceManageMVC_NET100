using HomeDevice.Core.Dtos;
using HomeDevice.Core.Entities;
using HomeDevice.Core.Enums;
using HomeDevice.Core.HomeAssistant;
using HomeDevice.Core.Interfaces;
using HomeDevice.Core.Services;
namespace HomeDeviceManageMVC_NET100.ViewModels
{
    public class DeviceIndexViewModel
    {
        public DeviceSearchRequest Search { get; set; } = new();

        public IReadOnlyList<DeviceViewModel> Devices { get; set; } = Array.Empty<DeviceViewModel>();
    }
}
