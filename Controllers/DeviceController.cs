using HomeDeviceManageMVC_NET100.Models.Device;
using HomeDeviceManageMVC_NET100.Services.Devices;
using Microsoft.AspNetCore.Mvc;

namespace HomeDeviceManageMVC_NET100.Controllers
{
    public class DeviceController : Controller
    {
        private readonly IDeviceService _deviceService;

        public DeviceController(IDeviceService deviceService)
        {
            _deviceService = deviceService;
        }

        [HttpGet]
        public async Task<IActionResult> Index([FromQuery] DeviceSearchRequest search, CancellationToken cancellationToken)
        {
            var devices = await _deviceService.SearchAsync(search, cancellationToken);
            return View(new DeviceIndexViewModel { Search = search, Devices = devices });
        }
    }
}
